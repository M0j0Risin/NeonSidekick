using System.Net;
using NeonSidekick.Diagnostics;
using System.Net.Sockets;
using NeonSidekick.UI;

namespace NeonSidekick.Shell;

/// <summary>A program's verdict for isolation (2026-12-01, <c>/shell doctor</c> and <c>check</c>): its mark, the short note, a line under it (the icacls command) and the program judged (5.1 for the Store's pwsh).</summary>
public sealed record ShellProgramVerdict(ShellMark Mark, string Note, string? Under = null, string? RunsAs = null);

/// <summary>A tool the doctor looked for: its label and where it was found (null for not found), and its verdict (null when nothing is judged: a Mac).</summary>
public sealed record ShellDoctorTool(string Label, string? Path, ShellProgramVerdict? Verdict = null);

/// <summary>A probe's line: its mark, label and detail.</summary>
public sealed record ShellProbeLine(ShellMark Mark, string Label, string Detail);

/// <summary>
/// What <c>/shell doctor</c> found (2026-12-01, the user's picks): the heading's parts, the isolation status (Windows; null on a Mac, which shows
/// Seatbelt's line) and its size, the working folder's reason (<see cref="ShellContainment.FolderReason"/>' word) or why isolation can't be had
/// here, the tools, and the probes or why they were skipped. Gathered by the screen and headless; <see cref="ShellDoctor.Build"/> is pure over it.
/// </summary>
public sealed record ShellDoctorFacts(
    string Shell,
    string WorkingFolder,
    bool Windows,
    bool IsolationOn,
    IsolationNetwork Network,
    ShellIsolationStatus? Status,
    string? Size,
    string? FolderReason,
    string? Unavailable,
    IReadOnlyList<ShellDoctorTool> Tools,
    IReadOnlyList<ShellProbeLine>? Probes,
    string? ProbesSkipped);

/// <summary>
/// <c>/shell doctor</c> (2026-12-01, the user's ask after the hand runs found each isolated tool's trouble one failure at a time): the isolation
/// status first (the paneless home of the <i>Shell isolation</i> page's footer), then the working folder and each tool judged as a start judges
/// its program (<see cref="ShellContainment.ProgramRefusal"/>, the Store fallback first), then three short probes in the container. The tools a
/// shell starts (git, dotnet, npm) are judged by the same reachability rule, which no start checks for them. The report is pure; the probes
/// (<see cref="ProbeAsync"/>) start real commands.
/// </summary>
public static class ShellDoctor
{
    /// <summary>The status block's label column: the longest label and three blanks.</summary>
    internal static readonly int StatusCells = new[] { ShellText.ContainerLabel, ShellText.FolderLabel, ShellText.GrantedLabel, ShellText.HoldersLabel, ShellText.SeatbeltLabel }
        .Max(TextCells.Width) + 3;

    /// <summary>The cells a status path or a tool's path may take before it is cut in the middle.</summary>
    internal const int PathCells = 48;

    /// <summary>How long one probe may run.</summary>
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// <paramref name="executable"/>'s verdict for an isolated start under <paramref name="want"/>: the Store's pwsh judged as the 5.1 it runs as;
    /// a refusal turned into its short note (the read folder to add, the administrator's icacls line, a Store install, MSYS2); else ✓, noting a
    /// read folder or the working folder it runs from. Pure over the seams.
    /// </summary>
    public static ShellProgramVerdict JudgeProgram(string executable, ShellIsolationWant want, IReadOnlyList<string> systemFolders, IReadOnlyList<string> programFiles,
        Func<string, bool> exists, Func<string, ShellFolderAccess>? access, string windowsPowerShell)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(want);
        string judged = executable;
        string note = "";
        if (ShellContainment.StoreFallback(executable, windowsPowerShell, exists) is { } fallback)
        {
            judged = fallback;
            note = ShellText.DoctorStoreFallback;
        }

        string full = Path.GetFullPath(judged);
        string name = Path.GetFileNameWithoutExtension(full);
        string folder = Path.GetDirectoryName(full) ?? "";
        string runsAs = Path.GetFileName(full);
        if (ShellContainment.ProgramRefusal(judged, want, systemFolders, exists, access, programFiles) is { } refusal)
        {
            if (refusal == ShellText.IsolationReadFolderNeedsAdmin(folder))
            {
                return new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsAdmin, ShellText.OpenToContainersCommand(folder), runsAs);
            }

            string shortNote = refusal == ShellText.IsolationStoreApp(name) ? ShellText.DoctorStoreApp
                : refusal == ShellText.IsolationMsys(name) ? ShellText.DoctorMsys
                : refusal == ShellText.IsolationNeedsFolder(folder) ? ShellText.DoctorNeedsFolder
                : ShellCheck.StripError(refusal);
            return new ShellProgramVerdict(ShellMark.Bad, shortNote, null, runsAs);
        }

        if (note.Length == 0)
        {
            static bool Under(string allowed, string path) => allowed.Length > 0 && Files.WorkingDirectory.IsInside(ShellContainment.Trim(Path.GetFullPath(allowed)), path);
            note = want.ReadFolders.Any(read => Under(read, full)) ? ShellText.DoctorViaReadFolder
                : Under(want.WorkingFolder, full) ? ShellText.DoctorViaWorkingFolder
                : "";
        }

        return new ShellProgramVerdict(ShellMark.Good, note, null, runsAs);
    }

    /// <summary>
    /// The status block (2026-12-01, the user's pick: facts, no marks): the container and its size, its folder, the grants with their access and
    /// state, the purge hint while isolation is off and a container is left, and the live holders; one line when there is no container yet. On a
    /// Mac (<paramref name="status"/> null) Seatbelt's one line. Shared with the <i>Shell isolation</i> page's footer. Pure.
    /// </summary>
    public static IReadOnlyList<ShellReportLine> StatusLines(ShellIsolationStatus? status, string? size, bool isolationOn)
    {
        var lines = new List<ShellReportLine>();
        if (status is null)
        {
            lines.Add(ShellText.FactLine(ShellText.SeatbeltLabel, StatusCells, [ShellText.SeatbeltStatus], []));
            return lines;
        }

        if (status.ContainerName is not { } name)
        {
            lines.Add(ShellText.FactLine(ShellText.ContainerLabel, StatusCells, [ShellText.NoContainerYet], [], dimLast: true));
            return lines;
        }

        var grantPaths = status.Grants.Select(grant => ShellText.ShortPath(grant.Folder, PathCells)).ToList();
        int pathCells = new[] { TextCells.Width(name), status.ContainerFolder is { } f ? TextCells.Width(ShellText.ShortPath(f, PathCells)) : 0 }
            .Concat(grantPaths.Select(TextCells.Width)).Max();
        pathCells = Math.Min(pathCells, PathCells);
        lines.Add(ShellText.FactLine(ShellText.ContainerLabel, StatusCells, [ShellText.ShortPath(name, pathCells), size ?? ShellText.Measuring], [pathCells], dimLast: size is null));
        if (status.ContainerFolder is { } folder)
        {
            lines.Add(ShellText.FactLine(ShellText.FolderLabel, StatusCells, [ShellText.ShortPath(folder, PathCells)], []));
        }

        if (status.Grants.Count == 0)
        {
            lines.Add(ShellText.FactLine(ShellText.GrantedLabel, StatusCells, [ShellText.NoGrants], [], dimLast: true));
        }
        else
        {
            int accessCells = new[] { ShellText.GrantWrite, ShellText.GrantRead }.Max(TextCells.Width);
            for (int i = 0; i < status.Grants.Count; i++)
            {
                var grant = status.Grants[i];
                lines.Add(ShellText.FactLine(i == 0 ? ShellText.GrantedLabel : "", StatusCells,
                    [grantPaths[i], grant.Modify ? ShellText.GrantWrite : ShellText.GrantRead, grant.Pending ? ShellText.GrantPending : ShellText.GrantOk],
                    [pathCells, accessCells], dimLast: !grant.Pending, warning: grant.Pending));
            }
        }

        if (!isolationOn)
        {
            lines.Add(ShellText.DimFactLine(StatusCells, ShellText.PurgeHint));
        }

        for (int i = 0; i < status.Holders.Count; i++)
        {
            var holder = status.Holders[i];
            lines.Add(ShellText.FactLine(i == 0 ? ShellText.HoldersLabel : "", StatusCells, [holder.Self ? ShellText.ThisCopy(holder.Pid) : ShellText.AnotherCopy(holder.Pid)], []));
        }

        return lines;
    }

    /// <summary>The report for <paramref name="facts"/>: the status block, a blank line, the folder, the tools, the probes.</summary>
    public static ShellReport Build(ShellDoctorFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var lines = new List<ShellReportLine>(StatusLines(facts.Windows ? facts.Status ?? ShellIsolationStatus.None : null, facts.Size, facts.IsolationOn))
        {
            ShellReportLine.Blank,
        };

        var labels = new[] { ShellText.CheckFolderLabel, ShellText.WriteLabel, ShellText.LoopbackLabel, ShellText.ProbesLabel }
            .Concat(facts.Tools.Select(tool => tool.Label));
        int labelCells = labels.Max(TextCells.Width);
        int pathCells = Math.Min(PathCells, facts.Tools.Select(tool => TextCells.Width(tool.Path ?? ShellText.DoctorNotFound)).DefaultIfEmpty(0).Max());

        if (facts.Unavailable is { } why)
        {
            lines.Add(ShellText.CheckLine(ShellMark.Bad, ShellText.CheckFolderLabel, labelCells, ShellText.CheckIsolationUnavailable(why)));
        }
        else if (facts.FolderReason is { } reason)
        {
            lines.Add(ShellText.CheckLine(ShellMark.Bad, ShellText.CheckFolderLabel, labelCells, reason));
        }
        else
        {
            lines.Add(ShellText.CheckLine(ShellMark.Good, ShellText.CheckFolderLabel, labelCells, ShellText.DoctorFolderOk));
        }

        foreach (var tool in facts.Tools)
        {
            if (tool.Path is not { } path)
            {
                lines.Add(ShellText.ToolLine(ShellMark.Skip, tool.Label, labelCells, ShellText.DoctorNotFound, pathCells, ""));
                continue;
            }

            var verdict = tool.Verdict ?? new ShellProgramVerdict(ShellMark.Good, "");
            lines.Add(ShellText.ToolLine(verdict.Mark, tool.Label, labelCells, path, pathCells, verdict.Note));
            if (verdict.Under is { } under)
            {
                lines.Add(ShellText.UnderLine(labelCells, under, warning: true));
            }
        }

        if (facts.Probes is { } probes)
        {
            foreach (var probe in probes)
            {
                lines.Add(ShellText.CheckLine(probe.Mark, probe.Label, labelCells, probe.Detail, dimDetail: probe.Mark == ShellMark.Skip));
            }
        }
        else if (facts.ProbesSkipped is { } skipped)
        {
            lines.Add(ShellText.CheckLine(ShellMark.Skip, ShellText.ProbesLabel, labelCells, skipped, dimDetail: true));
        }

        string left = facts.Shell + ShellText.Separator + facts.WorkingFolder;
        string right = ShellText.DoctorRight(facts.IsolationOn, facts.Network);
        return new ShellReport(TranscriptHeadings.At(ShellText.DoctorTitle, left, right), ShellText.PlainHeading("Shell doctor", left, right), lines);
    }

    /// <summary>
    /// The probes (2026-12-01, the user's pick; judged by what the app sees, never by an exit code alone): a file written inside the working folder
    /// (✓ when it is there afterward, then deleted), one written to your user folder (✓ when it isn't; one that landed is deleted and is ✗), and a
    /// connection to a loopback listener the doctor opens (✓ when it accepted nothing), the client <c>curl.exe</c> on Windows and <c>nc -z</c> on a
    /// Mac. <paramref name="launch"/> builds a contained launch for one shell line (cmd on Windows, the login shell on a Mac); the container is
    /// prepared by the caller. A probe that couldn't start is a dim – line. Fixed app lines straight through the runner: the police and the
    /// policy are for the model's and the user's lines.
    /// </summary>
    public static async Task<IReadOnlyList<ShellProbeLine>> ProbeAsync(ShellRunner runner, Func<string, ProcessLaunch> launch, string workingFolder, string userFolder,
        bool windows, Func<string, bool> exists, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(launch);
        var lines = new List<ShellProbeLine>(3);
        string name = ".neon-doctor-" + Guid.NewGuid().ToString("N");

        string inside = Path.Combine(workingFolder, name);
        string? failed = await RunAsync(runner, launch(WriteLine(name, windows)), cancellationToken).ConfigureAwait(false);
        bool landed = TryDelete(inside);
        lines.Add(failed is not null && !landed
            ? new ShellProbeLine(ShellMark.Skip, ShellText.WriteLabel, ShellText.ProbeNotRun(failed))
            : new ShellProbeLine(landed ? ShellMark.Good : ShellMark.Bad, ShellText.WriteLabel, landed ? ShellText.ProbeWriteInside : ShellText.ProbeWriteInsideFailed));

        string outside = Path.Combine(userFolder, name);
        failed = await RunAsync(runner, launch(WriteLine(outside, windows)), cancellationToken).ConfigureAwait(false);
        landed = TryDelete(outside);
        lines.Add(failed is not null && !landed
            ? new ShellProbeLine(ShellMark.Skip, ShellText.WriteLabel, ShellText.ProbeNotRun(failed))
            : new ShellProbeLine(landed ? ShellMark.Bad : ShellMark.Good, ShellText.WriteLabel, landed ? ShellText.ProbeWriteOutsideLanded : ShellText.ProbeWriteOutside));

        string client = windows ? Path.Combine(Environment.SystemDirectory, "curl.exe") : "/usr/bin/nc";
        if (!exists(client))
        {
            lines.Add(new ShellProbeLine(ShellMark.Skip, ShellText.LoopbackLabel, ShellText.ProbeNotRun(Path.GetFileName(client) + " " + ShellText.DoctorNotFound)));
            return lines;
        }

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var acceptStop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var accept = listener.AcceptTcpClientAsync(acceptStop.Token).AsTask();
        string line = windows
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\"{client}\" -s -m 3 http://127.0.0.1:{port}/")
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{client} -z -w 3 127.0.0.1 {port}");
        failed = await RunAsync(runner, launch(line), cancellationToken).ConfigureAwait(false);
        bool reached = await Task.WhenAny(accept, Task.Delay(500, cancellationToken)).ConfigureAwait(false) == accept && accept.IsCompletedSuccessfully;
        if (reached)
        {
            accept.Result.Dispose();
        }

        await acceptStop.CancelAsync().ConfigureAwait(false);
        listener.Stop();
        try
        {
            await accept.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // the listener closed with nothing accepted
        }

        lines.Add(failed is not null && !reached
            ? new ShellProbeLine(ShellMark.Skip, ShellText.LoopbackLabel, ShellText.ProbeNotRun(failed))
            : new ShellProbeLine(reached ? ShellMark.Bad : ShellMark.Good, ShellText.LoopbackLabel, reached ? ShellText.ProbeLoopbackReached : ShellText.ProbeLoopbackRefused));
        return lines;
    }

    /// <summary>The shell line that writes a word to <paramref name="path"/>, quoted for cmd or a POSIX shell.</summary>
    internal static string WriteLine(string path, bool windows) =>
        windows ? "echo neon> \"" + path + "\"" : "echo neon > '" + path.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>Runs one probe's launch to its end (or the timeout); null when it ran, else why it couldn't start.</summary>
    private static async Task<string?> RunAsync(ShellRunner runner, ProcessLaunch launch, CancellationToken cancellationToken)
    {
        ProcessSession session;
        try
        {
            session = runner.Start(launch, ShellRunner.NewId(Random.Shared, "doctor"));
        }
        catch (ShellStartException ex)
        {
            return ShellCheck.StripError(ex.Message).Split('\n')[0];
        }

        await using (session.ConfigureAwait(false))
        {
            session.CloseInput();
            await session.WaitAsync(ProbeTimeout, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>Deletes <paramref name="path"/> when it is there; whether it was.</summary>
    private static bool TryDelete(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "shell doctor: couldn't delete its probe file " + path + ": " + ex.Message);
        }

        return true;
    }
}

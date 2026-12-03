using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using NeonSidekick.Diagnostics;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Shell;

/// <summary>A program's verdict for isolation (2026-12-01, <c>/shell doctor</c> and <c>check</c>): its mark, the short note, a line under it (the icacls command) and the program judged (5.1 for the Store's pwsh).</summary>
public sealed record ShellProgramVerdict(ShellMark Mark, string Note, string? Under = null, string? RunsAs = null);

/// <summary>A tool the doctor looked for: its label and where it was found (null for not found), and its verdict (null when nothing is judged: a Mac).</summary>
public sealed record ShellDoctorTool(string Label, string? Path, ShellProgramVerdict? Verdict = null);

/// <summary>A probe's line: its mark, label and detail.</summary>
public sealed record ShellProbeLine(ShellMark Mark, string Label, string Detail);

/// <summary>
/// One network probe of <c>/shell doctor</c> (2026-12-02, the user's ask): its label, the host and port the container connects to (null with
/// <paramref name="Skip"/> set), how its line names the target, whether <i>Shell isolation network</i> allows it, or why it is skipped.
/// </summary>
public sealed record ShellNetTarget(string Label, string? Host, int Port, string Shown, bool Allowed, string? Skip = null);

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
    /// state, the purge hint while isolation is off and a container is left, and the other live copies holding it (2026-12-02, the user's call:
    /// this copy went, it said nothing; another copy's line explains a grant that isn't yours and a refused purge); one line when there is no
    /// container yet. On a
    /// Mac (<paramref name="status"/> null) Seatbelt's one line. Shared with the <i>Shell isolation</i> page's footer. Pure.
    /// Since 2026-12-01 (plan purrfect-sleeping-plum item #5) the container, its folder and each grant copy their full value
    /// (<see cref="ShellReportLine.Copy"/>), and their markup lays the paths out per width, the dim ⧉ with each when
    /// <paramref name="copyGlyphs"/> (the screen's pane, where a click can land); the plain form keeps its <see cref="PathCells"/> cut, which the
    /// page's footer and headless read. Since 2026-12-02 (the user's ask) the ⧉ comes before the value, right after the label, and the rows that
    /// copy nothing leave its blanks, so every value starts in one column. <paramref name="labelCells"/> (later on 2026-12-02, the user's ask)
    /// widens the label column: the doctor passes its checklist's, so the two blocks' ⧉ and values share one column; the footer keeps
    /// <see cref="StatusCells"/>.
    /// </summary>
    public static IReadOnlyList<ShellReportLine> StatusLines(ShellIsolationStatus? status, string? size, bool isolationOn, bool copyGlyphs = false, int labelCells = 0)
    {
        int cells = Math.Max(StatusCells, labelCells);
        var lines = new List<ShellReportLine>();
        if (status is null)
        {
            lines.Add(ShellText.FactLine(ShellText.SeatbeltLabel, cells, [ShellText.SeatbeltStatus], [], copyGlyphs: copyGlyphs));
            return lines;
        }

        if (status.ContainerName is not { } name)
        {
            lines.Add(ShellText.FactLine(ShellText.ContainerLabel, cells, [ShellText.NoContainerYet], [], dimLast: true, copyGlyphs: copyGlyphs));
            return lines;
        }

        var grantPaths = status.Grants.Select(grant => ShellText.ShortPath(grant.Folder, PathCells)).ToList();
        int pathCells = new[] { TextCells.Width(name), status.ContainerFolder is { } f ? TextCells.Width(ShellText.ShortPath(f, PathCells)) : 0 }
            .Concat(grantPaths.Select(TextCells.Width)).Max();
        pathCells = Math.Min(pathCells, PathCells);

        // The markup's path column (2026-12-01): the longest full value, as wide as the window leaves after the label, the ⧉ and the widest
        // value after it (the size, a grant's access and state).
        int accessCells = new[] { ShellText.GrantWrite, ShellText.GrantRead }.Max(TextCells.Width);
        int lead = TextCells.Width(ShellText.ReportMargin) + cells;
        int longest = new[] { TextCells.Width(name), status.ContainerFolder is { } full ? TextCells.Width(full) : 0 }
            .Concat(status.Grants.Select(grant => TextCells.Width(grant.Folder))).Max();
        int after = new[] { TextCells.Width(size ?? ShellText.Measuring) }
            .Concat(status.Grants.Select(grant => accessCells + 2 + TextCells.Width(grant.Pending ? ShellText.GrantPending : ShellText.GrantOk)))
            .Max() + 2;
        int trailing = ShellText.CopyLeadCells(copyGlyphs) + after;
        int CellsAt(int width) => ShellText.DoctorPathCells(width, lead, longest, trailing);
        string LeadOf(string label) => ShellText.ReportMargin + Markup.Escape(TextCells.Cell(label, cells));

        var container = ShellText.FactLine(ShellText.ContainerLabel, cells, [ShellText.ShortPath(name, pathCells), size ?? ShellText.Measuring], [pathCells], dimLast: size is null);
        lines.Add(container with
        {
            MarkupAt = ShellText.DoctorPathMarkup(LeadOf(ShellText.ContainerLabel), name, dimPath: false, copies: true, CellsAt, copyGlyphs,
                size is null ? Theme.StyleMarkup(Theme.DimText, ShellText.Measuring) : Markup.Escape(size)),
            Copy = name,
        });
        if (status.ContainerFolder is { } folder)
        {
            lines.Add(ShellText.FactLine(ShellText.FolderLabel, cells, [ShellText.ShortPath(folder, PathCells)], []) with
            {
                MarkupAt = ShellText.DoctorPathMarkup(LeadOf(ShellText.FolderLabel), folder, dimPath: false, copies: true, CellsAt, copyGlyphs),
                Copy = folder,
            });
        }

        // A blank before the grants (2026-12-02, the user's ask): the container's two rows apart from what it may reach. The isolation page's
        // footer drops it (ShellIsolationView.Lines), headless drops every blank.
        lines.Add(ShellReportLine.Blank);
        if (status.Grants.Count == 0)
        {
            lines.Add(ShellText.FactLine(ShellText.GrantedLabel, cells, [ShellText.NoGrants], [], dimLast: true, copyGlyphs: copyGlyphs));
        }
        else
        {
            for (int i = 0; i < status.Grants.Count; i++)
            {
                var grant = status.Grants[i];
                string access = grant.Modify ? ShellText.GrantWrite : ShellText.GrantRead;
                string state = grant.Pending ? ShellText.GrantPending : ShellText.GrantOk;
                string label = i == 0 ? ShellText.GrantedLabel : "";
                lines.Add(ShellText.FactLine(label, cells, [grantPaths[i], access, state], [pathCells, accessCells], dimLast: !grant.Pending, warning: grant.Pending) with
                {
                    MarkupAt = ShellText.DoctorPathMarkup(LeadOf(label), grant.Folder, dimPath: false, copies: true, CellsAt, copyGlyphs,
                        Markup.Escape(TextCells.Cell(access, accessCells)) + "  " + Theme.StyleMarkup(grant.Pending ? Theme.WarnText : Theme.GoodText, state)),   // ok green, the ✓ marks' (2026-12-02, the user's ask; dim until then)
                    Copy = grant.Folder,
                });
            }
        }

        if (!isolationOn)
        {
            lines.Add(ShellText.DimFactLine(cells, ShellText.PurgeHint, copyGlyphs));
        }

        var others = status.Holders.Where(holder => !holder.Self).ToList();
        for (int i = 0; i < others.Count; i++)
        {
            lines.Add(ShellText.FactLine(i == 0 ? ShellText.HoldersLabel : "", cells, [ShellText.AnotherCopy(others[i].Pid)], [], copyGlyphs: copyGlyphs));
        }

        return lines;
    }

    /// <summary>
    /// The report for <paramref name="facts"/>: the status block, a blank line, the folder, the tools, the probes. Since 2026-12-01 (plan
    /// purrfect-sleeping-plum item #5, the user's asks) the folder and each tool found show their full path in a column that follows the width,
    /// with a dim ⧉ when <paramref name="copyGlyphs"/> (the screen's pane; never headless or the page), and copy it
    /// (<see cref="ShellReportLine.Copy"/>); a row's note goes on its own line under it (<see cref="ShellText.DoctorNoteLine"/>), a fix's command
    /// under that (<see cref="ShellText.DoctorCommandLine"/>, which copies the command). The plain rows keep the <see cref="PathCells"/> cut.
    /// Since 2026-12-02 (the user's asks) a blank line goes between each checklist entry (the folder, each tool, each probe), never between an
    /// entry and its note or fix, and the ⧉ comes before each value (<see cref="ShellText.DoctorPathMarkup"/>), so the notes start past it.
    /// A tool's row copies its program's folder, not the program (later on 2026-12-02, the user's ask: the folder is what <i>Shell isolation read
    /// folders</i> takes, pasted); the row still shows the program's full path.
    /// </summary>
    public static ShellReport Build(ShellDoctorFacts facts, bool copyGlyphs = false)
    {
        ArgumentNullException.ThrowIfNull(facts);
        // The checklist's label column first (2026-12-02, the user's ask): the status block's labels are padded to it, so every ⧉ and value in
        // the report starts in one column.
        var labels = new[] { ShellText.CheckFolderLabel, ShellText.WriteLabel, ShellText.LoopbackLabel, ShellText.InternetLabel, ShellText.LanLabel, ShellText.ProbesLabel }
            .Concat(facts.Tools.Select(tool => tool.Label));
        int labelCells = labels.Max(TextCells.Width);
        int pathColumn = TextCells.Width(ShellText.ReportMargin) + 2 + labelCells + 2;
        var lines = new List<ShellReportLine>(StatusLines(facts.Windows ? facts.Status ?? ShellIsolationStatus.None : null, facts.Size, facts.IsolationOn, copyGlyphs,
            pathColumn - TextCells.Width(ShellText.ReportMargin)))
        {
            ShellReportLine.Blank,
        };

        // A blank before each checklist entry but the first (2026-12-02): the status block's blank already stands before the first.
        bool listed = false;
        void Gap()
        {
            if (listed)
            {
                lines.Add(ShellReportLine.Blank);
            }

            listed = true;
        }

        // The path column (2026-12-01): after the margin, the mark, the label and two blanks (worked out above); the longest full path, as wide as
        // the window leaves.
        int longest = facts.Tools.Select(tool => TextCells.Width(tool.Path ?? ShellText.DoctorNotFound)).Append(TextCells.Width(facts.WorkingFolder)).Max();
        int trailing = ShellText.CopyLeadCells(copyGlyphs);
        int CellsAt(int width) => ShellText.DoctorPathCells(width, pathColumn, longest, trailing);

        void PathRow(ShellMark mark, string label, string path, string? copy)
        {
            Gap();
            string glyph = ShellText.MarkGlyph(mark);
            string padded = TextCells.Cell(label, labelCells);
            string lead = ShellText.ReportMargin + Theme.StyleMarkup(ShellText.MarkStyle(mark), glyph) + " " + Markup.Escape(padded) + "  ";
            string plain = (ShellText.ReportMargin + glyph + " " + padded + "  " + ShellText.ShortPath(path, PathCells)).TrimEnd();
            lines.Add(new ShellReportLine(ShellText.DoctorPathMarkup(lead, path, dimPath: copy is null, copies: copy is not null, CellsAt, copyGlyphs),
                plain, mark == ShellMark.Bad, copy));
        }

        string? folderTrouble = facts.Unavailable is { } why ? ShellText.CheckIsolationUnavailable(why) : facts.FolderReason;
        PathRow(folderTrouble is null ? ShellMark.Good : ShellMark.Bad, ShellText.CheckFolderLabel, facts.WorkingFolder, facts.WorkingFolder);
        lines.Add(ShellText.DoctorNoteLine(pathColumn, folderTrouble ?? ShellText.DoctorFolderOk, warning: folderTrouble is not null, copyGlyphs));

        foreach (var tool in facts.Tools)
        {
            if (tool.Path is not { } path)
            {
                PathRow(ShellMark.Skip, tool.Label, ShellText.DoctorNotFound, copy: null);
                continue;
            }

            var verdict = tool.Verdict ?? new ShellProgramVerdict(ShellMark.Good, "");
            PathRow(verdict.Mark, tool.Label, path, Path.GetDirectoryName(path) is { Length: > 0 } folder ? folder : path);   // the folder to paste (2026-12-02)
            if (verdict.Note.Length > 0)
            {
                lines.Add(ShellText.DoctorNoteLine(pathColumn, verdict.Note, warning: verdict.Mark == ShellMark.Bad, copyGlyphs));
            }

            if (verdict.Under is { } under)
            {
                lines.Add(ShellText.DoctorCommandLine(pathColumn, under, copyGlyphs));
            }
        }

        if (facts.Probes is { } probes)
        {
            foreach (var probe in probes)
            {
                Gap();
                lines.Add(ShellText.CheckLine(probe.Mark, probe.Label, labelCells, probe.Detail, dimDetail: probe.Mark == ShellMark.Skip, copyGlyphs));
            }
        }
        else if (facts.ProbesSkipped is { } skipped)
        {
            Gap();
            lines.Add(ShellText.CheckLine(ShellMark.Skip, ShellText.ProbesLabel, labelCells, skipped, dimDetail: true, copyGlyphs));
        }

        string left = facts.Shell + ShellText.Separator + facts.WorkingFolder;
        string right = ShellText.DoctorRight(facts.IsolationOn, facts.Network);
        return new ShellReport(TranscriptHeadings.At(ShellText.DoctorTitle, left, right), ShellText.PlainHeading(ShellText.DoctorHeading, left, right), lines);
    }

    /// <summary>
    /// The probes (2026-12-01, the user's pick; judged by what the app sees, never by an exit code alone): a file written inside the working folder
    /// (✓ when it is there afterward, then deleted), one written to your user folder (✓ when it isn't; one that landed is deleted and is ✗), and a
    /// connection to a loopback listener the doctor opens (✓ when it accepted nothing), the client <c>curl.exe</c> on Windows and <c>nc -z</c> on a
    /// Mac. <paramref name="launch"/> builds a contained launch for one shell line (cmd on Windows, the login shell on a Mac); the container is
    /// prepared by the caller. A probe that couldn't start is a dim – line. Fixed app lines straight through the runner: the police and the
    /// policy are for the model's and the user's lines.
    /// </summary>
    /// <remarks>
    /// <paramref name="network"/> (2026-12-02, the user's ask; Windows): after the loopback probe, each target the container connects to with
    /// Windows PowerShell 5.1 (<see cref="NetProbeLine"/>), judged against the mode (<see cref="JudgeNetwork"/>). The caller has already checked
    /// from the app that each target answers, since a container's blocked connection is dropped, not refused (the 2026-12-01 hand run), so only
    /// a target known to answer tells "blocked" from "no one there".
    /// </remarks>
    public static async Task<IReadOnlyList<ShellProbeLine>> ProbeAsync(ShellRunner runner, Func<string, ProcessLaunch> launch, string workingFolder, string userFolder,
        bool windows, Func<string, bool> exists, CancellationToken cancellationToken, IReadOnlyList<ShellNetTarget>? network = null)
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
        }
        else
        {
            lines.Add(await LoopbackAsync(runner, launch, client, windows, cancellationToken).ConfigureAwait(false));
        }

        foreach (var target in network ?? [])
        {
            if (target.Skip is not null || target.Host is null)
            {
                lines.Add(JudgeNetwork(target, null, null));
                continue;
            }

            var (ranFailed, output) = await RunReadingAsync(runner, launch(NetProbeLine(ShellContainment.WindowsPowerShellPath(), target.Host, target.Port)), cancellationToken)
                .ConfigureAwait(false);
            lines.Add(JudgeNetwork(target, ranFailed is null ? ParseNetProbe(output) : null, ranFailed));
        }

        return lines;
    }

    /// <summary>The loopback probe: a listener the doctor opens, the client connecting from the container; ✓ when it accepted nothing.</summary>
    private static async Task<ShellProbeLine> LoopbackAsync(ShellRunner runner, Func<string, ProcessLaunch> launch, string client, bool windows, CancellationToken cancellationToken)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var acceptStop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var accept = listener.AcceptTcpClientAsync(acceptStop.Token).AsTask();
        string line = windows
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\"{client}\" -s -m 3 http://127.0.0.1:{port}/")
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{client} -z -w 3 127.0.0.1 {port}");
        string? failed = await RunAsync(runner, launch(line), cancellationToken).ConfigureAwait(false);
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

        return failed is not null && !reached
            ? new ShellProbeLine(ShellMark.Skip, ShellText.LoopbackLabel, ShellText.ProbeNotRun(failed))
            : new ShellProbeLine(reached ? ShellMark.Bad : ShellMark.Good, ShellText.LoopbackLabel, reached ? ShellText.ProbeLoopbackReached : ShellText.ProbeLoopbackRefused);
    }

    // ── The network probes (2026-12-02, the user's ask and picks) ───────────────────────────────────────────────────────────────────────

    /// <summary>The internet probe's host: Windows' own connectivity check (NCSI), which Windows contacts routinely, so no new party (the user's pick).</summary>
    public const string InternetProbeHost = "www.msftconnecttest.com";

    /// <summary>The internet probe's port: a TCP connect only, nothing sent.</summary>
    public const int InternetProbePort = 80;

    /// <summary>The router's ports the app tries for the local network probe, in order; the first that answers is the container's.</summary>
    public static readonly IReadOnlyList<int> RouterPorts = [53, 80, 443];

    /// <summary>How long the app waits for a target to answer (the control).</summary>
    internal static readonly TimeSpan ControlTimeout = TimeSpan.FromSeconds(2);

    /// <summary>How long the container's connect waits before it reads "no answer", in milliseconds.</summary>
    internal const int ContainerWaitMs = 3000;

    /// <summary>
    /// The Windows PowerShell 5.1 script the container runs for one target, on one line: a TCP connect, <c>neon-net:reached</c> when it connected or
    /// the target refused it (an answer either way), else <c>neon-net:no-answer</c> (a timeout, or any other failure: a dropped connection is how a
    /// container's blocked one ends). No double quote and nothing cmd reads (<c>&amp; | &lt; &gt; ^ %</c>), so it rides <c>-Command "…"</c> as
    /// written. Pure; the host is the app's own, never typed.
    /// </summary>
    public static string NetProbeScript(string host, int port) =>
        "$c = New-Object Net.Sockets.TcpClient; try { "
        + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"$t = $c.ConnectAsync('{host}', {port}); ")
        + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"if ($t.Wait({ContainerWaitMs})) {{ 'neon-net:reached' }} else {{ 'neon-net:no-answer' }} ")
        + "} catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "
        + "if ($e -is [Net.Sockets.SocketException] -and $e.SocketErrorCode -eq 'ConnectionRefused') { 'neon-net:reached' } else { 'neon-net:no-answer' } "
        + "} finally { $c.Close() }";

    /// <summary>
    /// The cmd line that runs <see cref="NetProbeScript"/> in <paramref name="powershell"/> as plain <c>-Command</c> text (2026-12-02: encoded at
    /// first, which the police's watch stopped under <i>strict</i>, <c>-EncodedCommand</c> being a forbidden string; plain text is also what the
    /// watch can read).
    /// </summary>
    public static string NetProbeLine(string powershell, string host, int port) =>
        "\"" + powershell + "\" -NoProfile -NonInteractive -Command \"" + NetProbeScript(host, port) + "\"";

    /// <summary>
    /// The script's verdict in <paramref name="output"/>: true reached, false no answer, null when it said neither (it didn't run). A whole line
    /// must be the marker (2026-12-03, the review's #2): an error that echoes the script back names both.
    /// </summary>
    public static bool? ParseNetProbe(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var lines = output.Split('\n').Select(line => line.Trim()).ToList();
        return lines.Contains("neon-net:reached", StringComparer.Ordinal) ? true
            : lines.Contains("neon-net:no-answer", StringComparer.Ordinal) ? false
            : null;
    }

    /// <summary>
    /// A network probe's line: a skip as its reason; reached is ✓ where the mode allows it and ✗ where it should block it (isolation leaked); no
    /// answer is ✓ where the mode blocks it and ✗ where it allows it (the app reached the same target). No verdict is a probe that couldn't run. Pure.
    /// </summary>
    public static ShellProbeLine JudgeNetwork(ShellNetTarget target, bool? reached, string? failed)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Skip is { } skip)
        {
            return new ShellProbeLine(ShellMark.Skip, target.Label, skip);
        }

        if (reached is not { } got)
        {
            return new ShellProbeLine(ShellMark.Skip, target.Label, ShellText.ProbeNotRun(failed ?? ShellText.ProbeNetNoVerdict));
        }

        return got
            ? new ShellProbeLine(target.Allowed ? ShellMark.Good : ShellMark.Bad, target.Label,
                target.Allowed ? ShellText.ProbeNetReached(target.Shown) : ShellText.ProbeNetReachedBlocked(target.Shown))
            : new ShellProbeLine(target.Allowed ? ShellMark.Bad : ShellMark.Good, target.Label,
                target.Allowed ? ShellText.ProbeNetBlockedAllowed(target.Shown) : ShellText.ProbeNetBlocked);
    }

    /// <summary>
    /// The network probes' targets for <paramref name="mode"/>, each checked from the app first (the control): the internet's
    /// <see cref="InternetProbeHost"/>, and the router's first port of <see cref="RouterPorts"/> that answers. A target the app can't reach is a skip
    /// with why. The connects run at once, each up to <see cref="ControlTimeout"/>.
    /// </summary>
    public static async Task<IReadOnlyList<ShellNetTarget>> NetTargetsAsync(IsolationNetwork mode, CancellationToken cancellationToken)
    {
        bool internet = mode is IsolationNetwork.Internet or IsolationNetwork.Both;
        bool lan = mode is IsolationNetwork.Lan or IsolationNetwork.Both;
        var internetAnswers = AnswersAsync(InternetProbeHost, InternetProbePort, cancellationToken);
        string? router = PickGateway(Gateways());
        var routerAnswers = router is null ? [] : RouterPorts.Select(port => AnswersAsync(router, port, cancellationToken)).ToList();
        // One wait over every connect (2026-12-03, the review's #94): none left unobserved, and a cancel is the caller's stop, never a "no answer".
        bool[] all = await Task.WhenAll(routerAnswers.Prepend(internetAnswers)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        bool web = all[0];
        bool[] ports = all[1..];
        int at = Array.IndexOf(ports, true);
        return
        [
            web ? new ShellNetTarget(ShellText.InternetLabel, InternetProbeHost, InternetProbePort, InternetProbeHost, internet)
                : new ShellNetTarget(ShellText.InternetLabel, null, 0, InternetProbeHost, internet, ShellText.ProbeNetAppNoAnswer),
            router is null ? new ShellNetTarget(ShellText.LanLabel, null, 0, "", lan, ShellText.ProbeNetNoRouter)
                : at < 0 ? new ShellNetTarget(ShellText.LanLabel, null, 0, "", lan, ShellText.ProbeNetRouterSilent)
                : new ShellNetTarget(ShellText.LanLabel, router, RouterPorts[at], ShellText.RouterTarget(router, RouterPorts[at]), lan),
        ];
    }

    /// <summary>The first default gateway that is an IPv4 address and not 0.0.0.0, as text; null for none. Pure.</summary>
    public static string? PickGateway(IEnumerable<IPAddress> gateways)
    {
        ArgumentNullException.ThrowIfNull(gateways);
        return gateways.FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !address.Equals(IPAddress.Any))?.ToString();
    }

    /// <summary>The default gateways of the interfaces that are up (not loopback), the app's own view.</summary>
    private static IEnumerable<IPAddress> Gateways()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(nic => nic.GetIPProperties().GatewayAddresses.Select(gateway => gateway.Address))
                .ToList();
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException)
        {
            DiagnosticLog.Debug(ShellKinds.Category, "shell doctor: the gateways couldn't be read: " + ex.Message);
            return [];
        }
    }

    /// <summary>Whether <paramref name="host"/>:<paramref name="port"/> answers the app (connected, or refused: an answer either way) within <see cref="ControlTimeout"/>.</summary>
    private static async Task<bool> AnswersAsync(string host, int port, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ControlTimeout);
        try
        {
            await client.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (SocketException ex)
        {
            return ex.SocketErrorCode == SocketError.ConnectionRefused;   // any other socket failure is no answer, cancelled or not (2026-12-03, the review's #94)
        }
        catch (OperationCanceledException)
        {
            return false;   // the timeout, or the caller's cancel: NetTargetsAsync rethrows that one after its single wait
        }
    }

    /// <summary>The shell line that writes a word to <paramref name="path"/>, quoted for cmd or a POSIX shell.</summary>
    internal static string WriteLine(string path, bool windows) =>
        windows ? "echo neon> \"" + path + "\"" : "echo neon > '" + path.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>Runs one probe's launch to its end (or the timeout): why it couldn't start (null when it ran), and what it printed on stdout (2026-12-03, the review's #2: an error's echo of the script is never read as its verdict).</summary>
    private static async Task<(string? Failed, string Output)> RunReadingAsync(ShellRunner runner, ProcessLaunch launch, CancellationToken cancellationToken)
    {
        ProcessSession session;
        try
        {
            session = runner.Start(launch, ShellRunner.NewId(Random.Shared, "doctor"));
        }
        catch (ShellStartException ex)
        {
            return (ShellCheck.StripError(ex.Message).Split('\n')[0], "");
        }

        await using (session.ConfigureAwait(false))
        {
            session.CloseInput();
            await session.WaitAsync(ProbeTimeout, cancellationToken).ConfigureAwait(false);
            return (null, string.Join("\n", session.Output.Lines().Concat(session.Output.Unfinished()).Where(line => !line.IsError).Select(line => line.Text)));
        }
    }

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

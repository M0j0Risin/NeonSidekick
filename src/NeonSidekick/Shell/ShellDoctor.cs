using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using NeonSidekick.Diagnostics;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Shell;

/// <summary>
/// A program's verdict for isolation (2026-12-01, <c>/shell doctor</c> and <c>check</c>): its mark, the short note, a line under it (the icacls
/// command) and the program judged (5.1 for the Store's pwsh). Since 2026-12-03 (plan reactive-taco items #1/#2) the judged program's full path
/// (<paramref name="Judged"/>, what the doctor starts) and, for a folder isolated commands can't read, that folder (<paramref name="AddFolder"/>,
/// what the note's <c>+</c> adds).
/// </summary>
public sealed record ShellProgramVerdict(ShellMark Mark, string Note, string? Under = null, string? RunsAs = null, string? Judged = null, string? AddFolder = null);

/// <summary>
/// A tool the doctor looked for: its label and where it was found (null for not found), and its verdict (null when nothing is judged: a Mac).
/// Since 2026-12-03 (plan reactive-taco item #1) whether it was started in the container (<paramref name="Ran"/>: true it exited 0, false it
/// failed or didn't answer, null not started) and why it failed (<paramref name="RunNote"/>).
/// </summary>
public sealed record ShellDoctorTool(string Label, string? Path, ShellProgramVerdict? Verdict = null, bool? Ran = null, string? RunNote = null);

/// <summary>
/// A probe's line: its mark, label and detail. Since 2026-12-03 (plan reactive-taco items #3/#4) a probe with a target is a path row: the folder
/// or <c>host:port</c> shown (<paramref name="Path"/>), what its ⧉ copies (<paramref name="Copy"/>, the path when null), and its access column
/// (<paramref name="Access"/> and <paramref name="State"/>, none for a skip); the detail is the note under it. Since later on 2026-12-03 (the
/// user's ask) the file a write probe tried goes under its folder before the detail (<paramref name="Tried"/>: <c>tried .neon-doctor-…</c>).
/// </summary>
public sealed record ShellProbeLine(ShellMark Mark, string Label, string Detail, string? Path = null, string? Access = null, string? State = null, string? Copy = null,
    string? Tried = null, bool? Deleted = null);

/// <summary>
/// <see cref="ShellDoctor.ProbeAsync"/>'s result (2026-12-03, plan reactive-taco item #7): the inside write apart from the lines, since it folds
/// into the folder row (true the file landed, false it didn't, null it couldn't run, <paramref name="InsideNotRun"/> saying why), then the rest.
/// Since later on 2026-12-03 (the user's asks) the file both writes tried (<paramref name="InsideFile"/>) and the outside write's row in a slot of
/// its own (<paramref name="Outside"/>, drawn right under the inside row), so <paramref name="Lines"/> holds the network probes alone.
/// </summary>
public sealed record ShellDoctorProbes(bool? InsideWrote, string? InsideNotRun, IReadOnlyList<ShellProbeLine> Lines, string? InsideFile = null,
    ShellProbeLine? Outside = null, bool? InsideDeleted = null);

/// <summary>
/// The inside write's outcome (2026-12-03, the user's asks): the file tried, whether it landed (true), didn't (false) or couldn't run (null, with
/// <paramref name="NotRun"/> saying why). <see cref="ShellDoctor.WriteInsideAsync"/>'s, in the container or, with isolation off, as you. Since
/// 2026-12-04 (the user's ask: the write and the delete each a line) whether the doctor then deleted the file that landed (<paramref name="Deleted"/>,
/// null when nothing landed).
/// </summary>
public sealed record ShellInsideWrite(string File, bool? Wrote, string? NotRun, bool? Deleted = null);

/// <summary>
/// The doctor's shared columns (2026-12-03, plan reactive-taco item #1: one access column down the whole report): the markup's path cells per
/// width, the access word's cells and the plain rows' path cells, worked out by <see cref="ShellDoctor.Build"/> over both blocks and handed to
/// <see cref="ShellDoctor.StatusLines"/>.
/// </summary>
public sealed record ShellDoctorColumns(Func<int, int> CellsAt, int AccessCells, int PlainPathCells);

/// <summary>
/// One network probe of <c>/shell doctor</c> (2026-12-02, the user's ask): its label, the host and port the container connects to (null with
/// <paramref name="Skip"/> set), how its line names the target, whether <i>Shell › Isolation network</i> allows it, or why it is skipped.
/// <paramref name="WhyReached"/> (2026-12-26) is what its line says instead of a plain leak when it is reached though not allowed.
/// </summary>
public sealed record ShellNetTarget(string Label, string? Host, int Port, string Shown, bool Allowed, string? Skip = null, string? WhyReached = null, string? WhyBlocked = null);

/// <summary>
/// What <c>/shell doctor</c> found (2026-12-01, the user's picks): the heading's parts, the isolation status (Windows; null on a Mac, which shows
/// Seatbelt's line) and its size, the working folder's reason (<see cref="ShellContainment.FolderReason"/>' word) or why isolation can't be had
/// here, the tools, and the probes or why they were skipped. Gathered by the screen and headless; <see cref="ShellDoctor.Build"/> is pure over it.
/// Since 2026-12-03 (the user's asks) the file the inside write tried (<paramref name="InsideFile"/>) and the outside write's row
/// (<paramref name="Outside"/>, null when it didn't run: isolation off, the probes skipped). Since 2026-12-04 (the user's ask) whether
/// <i>Shell policy</i> lets commands run (<paramref name="CommandsRun"/>), which the no-container line's <see cref="ShellText.ContainerTryHint"/>
/// follows. <paramref name="Hosts"/> (2026-12-24) is <c>hosts</c>'s row: its hosts and the firewall's state.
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
    string? ProbesSkipped,
    bool? InsideWrote = null,
    string? InsideNotRun = null,
    string? InsideFile = null,
    ShellProbeLine? Outside = null,
    bool CommandsRun = true,
    string? Police = null,
    bool? InsideDeleted = null,
    string? Hosts = null);

/// <summary>
/// <c>/shell doctor</c> (2026-12-01, the user's ask after the hand runs found each isolated tool's trouble one failure at a time): the isolation
/// status first (the paneless home of the <i>Shell › Isolation</i> page's footer), then the working folder and each tool judged as a start judges
/// its program (<see cref="ShellContainment.ProgramRefusal"/>, the Store fallback first), then three short probes in the container. The tools a
/// shell starts (git, dotnet, npm) are judged by the same reachability rule, which no start checks for them. The report is pure; the probes
/// (<see cref="ProbeAsync"/>) start real commands.
/// </summary>
public static class ShellDoctor
{
    /// <summary>The status block's label column: the longest label of a copying row and three blanks. The doctor's <c>🦋 Unisolated</c> is a cell longer and
    /// has two after it (2026-12-24), so no column moves with isolation.</summary>
    internal static readonly int StatusCells = new[] { ShellText.ContainerLabel, ShellText.GrantedLabel, ShellText.HoldersLabel, ShellText.SeatbeltLabel,
            ShellText.IsolationLabel(true), ShellText.NetworkLabel }
        .Max(TextCells.Width) + 3;

    /// <summary>The cells a status path or a tool's path may take before it is cut in the middle.</summary>
    internal const int PathCells = 48;

    /// <summary>How long one probe may run.</summary>
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(15);

    /// <summary>How long one tool started in the container may run (2026-12-03, plan reactive-taco item #1): a hung tool can't stall the report.</summary>
    internal static readonly TimeSpan ToolProbeTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// <paramref name="executable"/>'s verdict for an isolated start under <paramref name="want"/>: the Store's pwsh judged as the 5.1 it runs as;
    /// a refusal turned into its short note (the read folder to add, the administrator's icacls line, a Store install, MSYS2); else ✓, noting a
    /// read folder or the working folder it runs from, and since 2026-12-03 (the user's ask: every allowed tool says how) Program Files or a
    /// system folder. Pure over the seams.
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
                return new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsAdmin, ShellText.OpenToContainersCommand(folder), runsAs, full);
            }

            bool needsFolder = refusal == ShellText.IsolationNeedsFolder(folder);
            string shortNote = refusal == ShellText.IsolationStoreApp(name) ? ShellText.DoctorStoreApp
                : refusal == ShellText.IsolationMsys(name) ? ShellText.DoctorMsys
                : needsFolder ? ShellText.DoctorNeedsFolder
                : ShellCheck.StripError(refusal);
            return new ShellProgramVerdict(ShellMark.Bad, shortNote, null, runsAs, full, needsFolder ? folder : null);
        }

        if (note.Length == 0)
        {
            static bool Under(string allowed, string path) => allowed.Length > 0 && Files.WorkingDirectory.IsInside(ShellContainment.Trim(Path.GetFullPath(allowed)), path);
            note = want.ReadFolders.Any(read => Under(read, full)) ? ShellText.DoctorViaReadFolder
                : Under(want.WorkingFolder, full) ? ShellText.DoctorViaWorkingFolder
                : programFiles.Any(folder => Under(folder, full)) ? ShellText.DoctorInProgramFiles   // before the system folders, which hold it too
                : systemFolders.Any(folder => Under(folder, full)) ? ShellText.DoctorInSystemFolder
                : "";
        }

        return new ShellProgramVerdict(ShellMark.Good, note, null, runsAs, full);
    }

    /// <summary>
    /// The status block (2026-12-01, the user's pick: facts, no marks): the container and its size, its folder, the other live copies holding it
    /// (2026-12-02, the user's call: this copy went, it said nothing; another copy's line explains a grant that isn't yours and a refused purge;
    /// right under the folder since 2026-12-04, the user's ask, after the grants until then), the purge line while isolation is off, a container
    /// is left and no other copy holds it (under the folder since 2026-12-03, <see cref="ShellText.PurgeLine"/>; since 2026-12-04, the user's
    /// pick: a purge another copy blocks isn't offered), then the grants with their access and state. With no container, one line: <c>none</c>
    /// with isolation off, <see cref="ShellText.NoContainerYet"/> with it on, and under that <see cref="ShellText.ContainerTryHint"/> while
    /// <paramref name="commandsRun"/> (2026-12-04, the user's asks: <i>Shell policy</i> isn't off), a click running
    /// <see cref="ShellText.ContainerTryCommand"/> with <paramref name="copyGlyphs"/>. On a
    /// Mac (<paramref name="status"/> null) Seatbelt's one line. Shared with the <i>Shell › Isolation</i> page's footer. Pure.
    /// Since 2026-12-01 (plan purrfect-sleeping-plum item #5) the container, its folder and each grant copy their full value
    /// (<see cref="ShellReportLine.Copy"/>), and their markup lays the paths out per width, the dim ⧉ with each when
    /// <paramref name="copyGlyphs"/> (the screen's pane, where a click can land); the plain form keeps its <see cref="PathCells"/> cut, which the
    /// page's footer and headless read. Since 2026-12-02 (the user's ask) the ⧉ comes before the value, right after the label, and the rows that
    /// copy nothing leave its blanks, so every value starts in one column. <paramref name="labelCells"/> (later on 2026-12-02, the user's ask)
    /// widens the label column: the doctor passes its checklist's, so the two blocks' ⧉ and values share one column; the footer keeps
    /// <see cref="StatusCells"/>. <paramref name="columns"/> (2026-12-03, plan reactive-taco item #1) is the doctor's: its path cells, access
    /// column and plain cut, worked out over both blocks, so the grants' access and the checklist's start in one column; without it (the footer)
    /// the block sizes its own.
    /// </summary>
    public static IReadOnlyList<ShellReportLine> StatusLines(ShellIsolationStatus? status, string? size, bool isolationOn, bool copyGlyphs = false, int labelCells = 0,
        ShellDoctorColumns? columns = null, bool commandsRun = true)
    {
        int cells = Math.Max(StatusCells, labelCells);
        var lines = new List<ShellReportLine>();
        if (status is null)
        {
            lines.Add(ShellText.FactLine(ShellText.SeatbeltLabel, cells, [ShellText.SeatbeltStatus], [], copyGlyphs: copyGlyphs));
            return lines;
        }

        // The container of the modes not in use, a line of its own (2026-12-24: the hosts mode has its own), its name copied as the first's is.
        void AddOther()
        {
            if (status.Other?.ContainerName is { } other)
            {
                lines.Add(ShellText.FactLine(ShellText.OtherContainerLabel, cells, [ShellText.ShortPath(other, PathCells)], []) with
                {
                    MarkupAt = ShellText.DoctorPathMarkup(ShellText.ReportMargin + Markup.Escape(TextCells.Cell(ShellText.OtherContainerLabel, cells)), other, dimPath: false, copies: true,
                        columns?.CellsAt ?? (width => Math.Max(1, width - TextCells.Width(ShellText.ReportMargin) - cells - ShellText.CopyLeadCells(copyGlyphs))), copyGlyphs),
                    Copy = other,
                });
            }
        }

        if (status.ContainerName is not { } name)
        {
            lines.Add(ShellText.FactLine(ShellText.ContainerLabel, cells, [isolationOn ? ShellText.NoContainerYet : ShellText.NoContainer], [], dimLast: true,
                copyGlyphs: copyGlyphs));
            if (isolationOn && commandsRun)
            {
                lines.Add(ShellText.DimFactLine(cells, Bench.BenchText.TreeLast + ShellText.ContainerTryHint, copyGlyphs, ShellText.ContainerTryCommand));
            }

            AddOther();
            if (status.AnyContainer && !isolationOn && !status.HeldElsewhere)
            {
                lines.Add(ShellText.PurgeLine(cells, copyGlyphs));
            }

            return lines;
        }

        var grantPaths = status.Grants.Select(grant => ShellText.ShortPath(grant.Folder, PathCells)).ToList();
        int pathCells = columns?.PlainPathCells ?? PlainPathCells(StatusValues(status));

        // The markup's path column (2026-12-01): the longest full value, as wide as the window leaves after the label, the ⧉ and the widest
        // value after it (the size, a grant's access and state). The doctor's own when it passes its columns (2026-12-03).
        int accessCells = columns?.AccessCells ?? new[] { ShellText.GrantWrite, ShellText.GrantRead }.Max(TextCells.Width);
        int lead = TextCells.Width(ShellText.ReportMargin) + cells;
        int longest = StatusValues(status).Max(TextCells.Width);
        int after = StatusRightCells(status, size, accessCells) + 2;
        int trailing = ShellText.CopyLeadCells(copyGlyphs) + after;
        Func<int, int> cellsAt = columns?.CellsAt ?? (width => ShellText.DoctorPathCells(width, lead, longest, trailing));
        string LeadOf(string label) => ShellText.ReportMargin + Markup.Escape(TextCells.Cell(label, cells));

        var container = ShellText.FactLine(ShellText.ContainerLabel, cells, [ShellText.ShortPath(name, pathCells), size ?? ShellText.Measuring], [pathCells], dimLast: size is null);
        lines.Add(container with
        {
            MarkupAt = ShellText.DoctorPathMarkup(LeadOf(ShellText.ContainerLabel), name, dimPath: false, copies: true, cellsAt, copyGlyphs,
                size is null ? Theme.StyleMarkup(Theme.DimText, ShellText.Measuring) : Markup.Escape(size)),
            Copy = name,
        });
        if (status.ContainerFolder is { } folder)
        {
            // The container's folder its child, no label of its own (2026-12-04, the user's ask: a 📁 Folder row until then): a dim └ under
            // the container's value, past its ⧉ column as a note's, then its own ⧉ and the path, which still copies.
            int child = ShellText.CopyLeadCells(copyGlyphs) + TextCells.Width(Bench.BenchText.TreeLast);
            string childLead = LeadOf("") + ShellText.CopyLeadPad(copyGlyphs) + Theme.StyleMarkup(Theme.DimText, Bench.BenchText.TreeLast);
            lines.Add(ShellText.FactLine("", cells, [Bench.BenchText.TreeLast + ShellText.ShortPath(folder, PathCells)], []) with
            {
                MarkupAt = ShellText.DoctorPathMarkup(childLead, folder, dimPath: false, copies: true, width => Math.Max(1, cellsAt(width) - child), copyGlyphs),
                Copy = folder,
            });
        }

        // The other copies right under the container's folder (2026-12-04, the user's ask; after the grants until then), in its group: no blank.
        AddOther();
        var others = status.Holders.Concat(status.Other?.Holders ?? []).Where(holder => !holder.Self).DistinctBy(holder => holder.Pid).ToList();
        for (int i = 0; i < others.Count; i++)
        {
            lines.Add(ShellText.FactLine(i == 0 ? ShellText.HoldersLabel : "", cells, [ShellText.HolderPid(others[i].Pid)], [], copyGlyphs: copyGlyphs));
        }

        // The purge line right under the container's rows while isolation is off (2026-12-03, the user's ask and the mockups they approved: the
        // dim hint after the grants until then); a button in the screen's doctor. Not while another copy holds the container (2026-12-04, the
        // user's pick): the purge refuses then (IsolationProfileInUse), so the offer only led to a refusal.
        if (!isolationOn && others.Count == 0)
        {
            lines.Add(ShellText.PurgeLine(cells, copyGlyphs));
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
                    MarkupAt = ShellText.DoctorPathMarkup(LeadOf(label), grant.Folder, dimPath: false, copies: true, cellsAt, copyGlyphs,
                        Markup.Escape(TextCells.Cell(access, accessCells)) + "  " + Theme.StyleMarkup(grant.Pending ? Theme.WarnText : Theme.GoodText, state)),   // ok green, the ✓ marks' (2026-12-02, the user's ask; dim until then)
                    Copy = grant.Folder,
                });
            }
        }

        return lines;
    }

    /// <summary>
    /// The report for <paramref name="facts"/>: the isolation row, the status block (the container, its folder, the other copies holding it, the
    /// purge line, a blank, the grants), a blank line, the folder, the tools, the probes. Since 2026-12-01 (plan
    /// purrfect-sleeping-plum item #5, the user's asks) the folder and each tool found show their full path in a column that follows the width,
    /// with a dim ⧉ when <paramref name="copyGlyphs"/> (the screen's pane; never headless or the page), and copy it
    /// (<see cref="ShellReportLine.Copy"/>); a row's note goes on its own line under it (<see cref="ShellText.DoctorNoteLine"/>), a fix's command
    /// under that (<see cref="ShellText.DoctorCommandLine"/>, which copies the command). The plain rows keep the <see cref="PathCells"/> cut.
    /// Since 2026-12-02 (the user's asks) a blank line went between each checklist entry (the folder, each tool, each probe), never between an
    /// entry and its note or fix; since 2026-12-04 (the user's ask) the entries run together, the only blanks the one after the Folder row and the
    /// one after the grants. Since 2026-12-02 the ⧉ comes before each value (<see cref="ShellText.DoctorPathMarkup"/>), so the notes start past it.
    /// A tool's row copies its program's folder, not the program (later on 2026-12-02, the user's ask: the folder is what <i>Shell isolation read
    /// folders</i> takes, pasted); the row still shows the program's full path. Since 2026-12-04 (the user's ask) the body starts with an
    /// <c>Isolation</c> row, its network joined to it while on (its own <c>Network</c> row earlier that day); the heading holds the shell and the
    /// working folder alone.
    /// </summary>
    /// <remarks>
    /// Since 2026-12-03 (plan reactive-taco, the user's asks and picks): every checklist row ends with an access and a state in one column down the
    /// whole report, the grants' too (<see cref="ShellDoctorColumns"/>): the folder <c>write ok</c> (the inside write folded in, item #7; no note
    /// on a ✓, item #6), each tool <c>read ok</c> judged, <c>read ran</c> started in the container or <c>read failed</c> (item #1), <c>read no</c>
    /// refused; the outside write a path row of its own (item #3) and the network probes <c>connect</c> rows on their target (item #4). The state's
    /// color follows the row's mark, never the word: an outside <c>no</c> is the right answer, green. A skipped probe dims its target and has no
    /// column. The folder note's <c>+</c> (item #2) runs <see cref="ShellText.ReadFoldersLine"/> on a click, with the glyphs only.
    /// <para>Later on 2026-12-03 (the user's asks): a tool row's access is <c>exec</c> when it was started and <c>read</c> when it was only judged
    /// (<see cref="ToolAccess"/>); each started tool has its <c>ran …</c>/<c>tried …</c> line, and every allowed one says how it's allowed. The
    /// folder row is <c>inside</c> and shows the file it wrote; the outside write's row, <c>outside</c>, sits right under it on your user folder
    /// with the file it tried under it. With isolation off on Windows the inside write and the tools run as you, an <c>isolated:</c> note says
    /// what isolation would do, and the outside write is skipped with the network probes.</para>
    /// </remarks>
    public static ShellReport Build(ShellDoctorFacts facts, bool copyGlyphs = false)
    {
        ArgumentNullException.ThrowIfNull(facts);
        // The checklist's label column first (2026-12-02, the user's ask): the status block's labels are padded to it, so every ⧉ and value in
        // the report starts in one column.
        var labels = new[] { ShellText.InsideLabel, ShellText.OutsideLabel, ShellText.LoopbackLabel, ShellText.InternetLabel, ShellText.LanLabel, ShellText.MacNetLabel,
                ShellText.ProbesLabel }
            .Concat(facts.Tools.Select(tool => tool.Label));
        int labelCells = labels.Max(TextCells.Width);
        // At least the status block's label column (2026-12-04: its glyph labels made it 15 cells, one past the checklist's with powershell): 4 is
        // the mark, its blank and the two blanks after the label, so the path column below is the status block's value column, and every row's
        // lead, note and ⧉ follow it.
        labelCells = Math.Max(labelCells, StatusCells - 4);
        int pathColumn = TextCells.Width(ShellText.ReportMargin) + 2 + labelCells + 2;
        var rows = new List<DoctorRow>();
        ShellReportLine Note(string text, bool warning, string? action = null) => ShellText.DoctorNoteLine(pathColumn, text, warning, copyGlyphs, action);

        // With isolation off on Windows (2026-12-03, the user's picks) the inside write and the tools ran as you: their marks and states say what
        // happened now, and an "isolated:" note says what isolation would do. A Mac runs everything in Seatbelt whether isolation is on or off.
        bool unisolated = facts.Windows && !facts.IsolationOn;
        rows.Add(InsideRow(facts, unisolated, Note));

        // The outside write right under it (2026-12-03, the user's ask: the two writes read as a pair, ahead of the tools).
        if (facts.Outside is { } outside)
        {
            rows.Add(ProbeRow(outside, labelCells, copyGlyphs, Note));
        }

        foreach (var tool in facts.Tools)
        {
            if (tool.Path is not { } path)
            {
                rows.Add(new DoctorRow(ShellMark.Skip, tool.Label, ShellText.DoctorNotFound, null, null, null, []));
                continue;
            }

            var (mark, access, state) = ToolAccess(tool);
            var under = new List<ShellReportLine>();
            var verdict = tool.Verdict;
            string? action = verdict?.AddFolder is { } add ? ShellText.ReadFoldersLine(add) : null;
            if (!unisolated && verdict is { Note.Length: > 0 })
            {
                under.Add(Note(verdict.Note, warning: verdict.Mark == ShellMark.Bad, action));
            }

            // What it ran (2026-12-03, the user's ask): the program named only when it isn't the row's (the Store's pwsh runs as powershell.exe).
            if (tool.Ran is { } ran)
            {
                string? program = !unisolated && verdict?.Judged is { } judged
                    && !string.Equals(Path.GetFullPath(judged), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) ? verdict.RunsAs : null;
                under.Add(ShellText.DoctorRanLine(pathColumn, ShellText.DoctorRan(program, ToolProbeArguments(tool.Label, facts.Windows), ran), copyGlyphs));
            }

            if (tool.Ran == false && tool.RunNote is { } runNote)
            {
                under.Add(Note(runNote, warning: true));
            }

            if (unisolated && verdict is not null)
            {
                if (verdict.Mark == ShellMark.Good)
                {
                    under.Add(Note(ShellText.DoctorIsolatedWouldRun(verdict.Note), warning: false));
                }
                else
                {
                    under.Add(Note(ShellText.DoctorIsolatedWouldNotRun, warning: true));
                    if (verdict.Note.Length > 0)
                    {
                        under.Add(Note(verdict.Note, warning: true, action));
                    }
                }
            }

            if (verdict?.Under is { } command)
            {
                under.Add(ShellText.DoctorCommandLine(pathColumn, command, copyGlyphs));
            }

            rows.Add(new DoctorRow(mark, tool.Label, path, Path.GetDirectoryName(path) is { Length: > 0 } folder ? folder : path,   // the folder to paste (2026-12-02)
                access, state, under));
        }

        if (facts.Probes is { } probes)
        {
            foreach (var probe in probes)
            {
                rows.Add(ProbeRow(probe, labelCells, copyGlyphs, Note));
            }
        }
        else if (facts.ProbesSkipped is { } skipped)
        {
            rows.Add(DoctorRow.Whole(ShellText.CheckLine(ShellMark.Skip, ShellText.ProbesLabel, labelCells, skipped, dimDetail: true, copyGlyphs)));
        }

        // One set of columns for both blocks (2026-12-03, item #1): the longest value, the widest access word and right part, the plain cut.
        var status = facts.Windows ? facts.Status ?? ShellIsolationStatus.None : null;
        var paths = rows.Where(row => row.Line is null).ToList();
        var values = StatusValues(status).Concat(paths.Select(row => row.Path)).ToList();
        int accessCells = new[] { ShellText.GrantWrite, ShellText.GrantRead, ShellText.ExecAccess }.Concat(paths.Select(row => row.Access ?? "")).Max(TextCells.Width);
        int right = Math.Max(StatusRightCells(status, facts.Size, accessCells),
            paths.Where(row => row.Access is not null).Select(row => accessCells + 2 + TextCells.Width(row.State ?? "")).DefaultIfEmpty(0).Max());
        int longest = values.Max(TextCells.Width);
        int trailing = ShellText.CopyLeadCells(copyGlyphs) + (right > 0 ? right + 2 : 0);
        int CellsAt(int width) => ShellText.DoctorPathCells(width, pathColumn, longest, trailing);
        int plainCells = PlainPathCells(values);

        // Isolation first (2026-12-04, the user's ask: a long working folder pushed it out of the heading's right edge), a fact row at the status
        // block's label column; its network joined to it while on (later that day, the user's ask; a Network row of its own until then), and the police
        // after it (2026-12-24, the user's ask; a row of its own until then): the glyphs of ShellText.DoctorIsolation, or the label alone with nothing to say.
        int factCells = Math.Max(StatusCells, pathColumn - TextCells.Width(ShellText.ReportMargin));
        string first = ShellText.DoctorIsolation(facts.IsolationOn, facts.Network, facts.Police);
        var lines = new List<ShellReportLine>
        {
            ShellText.FactLine(ShellText.IsolationLabel(facts.IsolationOn), factCells, first.Length > 0 ? [first] : [], [], copyGlyphs: copyGlyphs),
        };
        if (facts.Hosts is { } hosts)
        {
            lines.Add(ShellText.FactLine(ShellText.HostsLabel, factCells, [hosts], [], copyGlyphs: copyGlyphs));   // the hosts mode's (2026-12-24)
        }

        lines.AddRange(StatusLines(status, facts.Size, facts.IsolationOn, copyGlyphs, pathColumn - TextCells.Width(ShellText.ReportMargin),
            new ShellDoctorColumns(CellsAt, accessCells, plainCells), facts.CommandsRun));
        lines.Add(ShellReportLine.Blank);

        // The checklist's entries run together (2026-12-04, the user's ask; a blank between each from 2026-12-02 until then): the status
        // block's blank stands before the first, and the only other blank is the one before the grants.
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.Line is { } whole)
            {
                lines.Add(whole);
                continue;
            }

            string glyph = ShellText.MarkGlyph(row.Mark);
            string padded = TextCells.Cell(row.Label, labelCells);
            string lead = ShellText.ReportMargin + Theme.StyleMarkup(ShellText.MarkStyle(row.Mark), glyph) + " " + Markup.Escape(padded) + "  ";
            string start = ShellText.ReportMargin + glyph + " " + padded + "  ";
            string plain = row.Access is { } access
                ? start + TextCells.Cell(ShellText.ShortPath(row.Path, PathCells), plainCells) + "  " + TextCells.Cell(access, accessCells) + "  " + row.State
                : (start + ShellText.ShortPath(row.Path, PathCells)).TrimEnd();
            string extra = row.Access is { } shown
                ? Markup.Escape(TextCells.Cell(shown, accessCells)) + "  " + Theme.StyleMarkup(ShellText.MarkStyle(row.Mark), row.State ?? "")   // the mark's color (2026-12-03, item #3)
                : "";
            lines.Add(new ShellReportLine(ShellText.DoctorPathMarkup(lead, row.Path, dimPath: row.Copy is null, copies: row.Copy is not null, CellsAt, copyGlyphs, extra),
                plain, row.Mark == ShellMark.Bad, row.Copy));
            lines.AddRange(row.Under);
        }

        string left = facts.Shell + ShellText.Separator + facts.WorkingFolder;
        return new ShellReport(TranscriptHeadings.At(ShellText.DoctorTitle, left, ""), ShellText.PlainHeading(ShellText.DoctorHeading, left), lines);
    }

    /// <summary>
    /// A checklist row (2026-12-03, plan reactive-taco item #1): its mark, label, value and what it copies (null: dim, no ⧉), its access and state
    /// (null: no column) and the lines under it; or a whole line drawn as it is (a probe with no target, the probes' skip).
    /// </summary>
    private sealed record DoctorRow(ShellMark Mark, string Label, string Path, string? Copy, string? Access, string? State, IReadOnlyList<ShellReportLine> Under,
        ShellReportLine? Line = null)
    {
        public static DoctorRow Whole(ShellReportLine line) => new(ShellMark.Skip, "", "", null, null, null, [], line);
    }

    /// <summary>
    /// The inside row (2026-12-03, the user's asks; "folder" until then): the working folder, <c>write ok</c> or <c>write no</c>, the file the
    /// write tried under it (<c>wrote …</c>/<c>tried …</c>). With isolation on (or a Mac) ✗ with the reason when the folder can't be isolated
    /// or the write failed. With isolation off on Windows (<paramref name="unisolated"/>) the mark follows the write made as you, then
    /// <c>isolated: would write</c>, or <c>isolated: wouldn't write</c> and the reason; not written (the policy off, no cmd), the reason judges it.
    /// </summary>
    private static DoctorRow InsideRow(ShellDoctorFacts facts, bool unisolated, Func<string, bool, string?, ShellReportLine> note)
    {
        string? refusal = facts.Unavailable is { } why ? ShellText.CheckIsolationUnavailable(why) : facts.FolderReason;
        var under = new List<ShellReportLine>();
        if (facts.InsideFile is { } file && facts.InsideWrote is { } wrote)
        {
            under.Add(note(ShellText.DoctorWrote(file, wrote), false, null));
            if (wrote && facts.InsideDeleted is { } deleted)
            {
                under.Add(note(ShellText.DoctorDeleted(deleted), !deleted, null));   // the delete its own line (2026-12-04, the user's ask)
            }
        }

        ShellMark mark;
        if (unisolated)
        {
            mark = facts.InsideWrote is { } now ? (now ? ShellMark.Good : ShellMark.Bad) : refusal is null ? ShellMark.Good : ShellMark.Bad;
            if (facts.InsideWrote == false)
            {
                under.Add(note(ShellText.ProbeWriteInsideFailed, true, null));
            }
            else if (facts.InsideNotRun is { } notRun)
            {
                under.Add(note(ShellText.ProbeNotRun(notRun), false, null));
            }

            if (refusal is null)
            {
                under.Add(note(ShellText.DoctorIsolatedWouldWrite, false, null));
            }
            else
            {
                under.Add(note(ShellText.DoctorIsolatedWouldNotWrite, true, null));
                under.Add(note(refusal, true, null));
            }
        }
        else
        {
            string? trouble = refusal ?? (facts.InsideWrote == false ? ShellText.ProbeWriteInsideFailed : null);
            mark = trouble is null ? ShellMark.Good : ShellMark.Bad;
            if (trouble is not null)
            {
                under.Add(note(trouble, true, null));
            }
            else if (facts.InsideNotRun is { } notRun)
            {
                under.Add(note(ShellText.ProbeNotRun(notRun), false, null));
            }
        }

        return new DoctorRow(mark, ShellText.InsideLabel, facts.WorkingFolder, facts.WorkingFolder, ShellText.GrantWrite,
            mark == ShellMark.Good ? ShellText.GrantOk : ShellText.StateNo, under);
    }

    /// <summary>
    /// A probe's row (the outside write, loopback, internet, lan): a path row on its target with the file it tried (<see cref="ShellProbeLine.Tried"/>,
    /// 2026-12-03) and its detail under it; a skipped one dims its target and has no column; one with no target a whole line.
    /// </summary>
    private static DoctorRow ProbeRow(ShellProbeLine probe, int labelCells, bool copyGlyphs, Func<string, bool, string?, ShellReportLine> note)
    {
        if (probe.Path is not { } target)
        {
            return DoctorRow.Whole(ShellText.CheckLine(probe.Mark, probe.Label, labelCells, probe.Detail, dimDetail: probe.Mark == ShellMark.Skip, copyGlyphs));
        }

        bool skip = probe.Mark == ShellMark.Skip;
        var under = new List<ShellReportLine>();
        if (probe.Tried is { } tried)
        {
            under.Add(note(tried, false, null));
        }

        if (probe.Deleted is { } deleted)
        {
            under.Add(note(ShellText.DoctorDeleted(deleted), !deleted, null));   // a write that landed: the delete its own line (2026-12-04, the user's ask)
        }

        under.Add(note(probe.Detail, probe.Mark == ShellMark.Bad, null));
        return new DoctorRow(probe.Mark, probe.Label, target, skip ? null : probe.Copy ?? target, skip ? null : probe.Access, skip ? null : probe.State, under);
    }

    /// <summary>
    /// A tool row's mark and column (2026-12-03, plan reactive-taco item #1, the user's picks): one started <c>exec ran</c> (✓) or <c>exec failed</c>
    /// (✗); one only judged, not started, <c>read ok</c>, or <c>read no</c> (✗) when refused: what the rules checked, whether the container may
    /// read it. A Mac's not started (nothing judged) no column; not found none. Since later on 2026-12-03 (the user's ask: a row that runs
    /// something says <c>exec</c>) the word follows the start; until then <c>write</c> or <c>read</c> by where the program was. With isolation off a
    /// refused tool is started as you, so the start decides first. Pure.
    /// </summary>
    public static (ShellMark Mark, string? Access, string? State) ToolAccess(ShellDoctorTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        if (tool.Path is null)
        {
            return (ShellMark.Skip, null, null);
        }

        return tool.Ran switch
        {
            true => (ShellMark.Good, ShellText.ExecAccess, ShellText.StateRan),
            false => (ShellMark.Bad, ShellText.ExecAccess, ShellText.StateFailed),
            null => tool.Verdict switch
            {
                null => (ShellMark.Good, null, null),
                { Mark: ShellMark.Good } => (ShellMark.Good, ShellText.GrantRead, ShellText.GrantOk),
                var refused => (refused.Mark, ShellText.GrantRead, ShellText.StateNo),
            },
        };
    }

    /// <summary>The status block's values: the container, its folder and each grant's folder; none without a container (or on a Mac).</summary>
    private static IReadOnlyList<string> StatusValues(ShellIsolationStatus? status) =>
        status?.ContainerName is not { } name ? status?.Other?.ContainerName is { } alone ? [alone] : []
            : [name, .. status.Other?.ContainerName is { } other ? new[] { other } : [], .. status.ContainerFolder is { } folder ? new[] { folder } : [], .. status.Grants.Select(grant => grant.Folder)];

    /// <summary>The status block's widest right part: the size, or a grant's access and state; 0 without a container.</summary>
    private static int StatusRightCells(ShellIsolationStatus? status, string? size, int accessCells) =>
        status?.ContainerName is null ? 0
            : status.Grants.Select(grant => accessCells + 2 + TextCells.Width(grant.Pending ? ShellText.GrantPending : ShellText.GrantOk))
                .Append(TextCells.Width(size ?? ShellText.Measuring)).Max();

    /// <summary>The plain rows' path cells: the longest value at its <see cref="PathCells"/> cut.</summary>
    private static int PlainPathCells(IEnumerable<string> values) =>
        Math.Min(values.Select(value => TextCells.Width(ShellText.ShortPath(value, PathCells))).DefaultIfEmpty(0).Max(), PathCells);

    /// <summary>
    /// The probes (2026-12-01, the user's pick; judged by what the app sees, never by an exit code alone): a file written inside the working folder
    /// (✓ when it is there afterward, then deleted), one written to your user folder (✓ when it isn't; one that landed is deleted and is ✗), and a
    /// connection to a loopback listener the doctor opens (✓ when it accepted nothing), the client <c>curl.exe</c> on Windows and <c>nc -z</c> on a
    /// Mac. <paramref name="launch"/> builds a contained launch for one shell line (cmd on Windows, the login shell on a Mac); the container is
    /// prepared by the caller. A probe that couldn't start is a dim – line. Fixed app lines straight through the runner: the police and the
    /// policy are for the model's and the user's lines.
    /// </summary>
    /// <remarks>
    /// <paramref name="network"/> (2026-12-02, the user's ask; Windows, a Mac too since 2026-12-18): after the loopback probe, each target the container connects to with
    /// Windows PowerShell 5.1 (<see cref="NetProbeLine"/>), judged against the mode (<see cref="JudgeNetwork"/>). The caller has already checked
    /// from the app that each target answers, since a container's blocked connection is dropped, not refused (the 2026-12-01 hand run), so only
    /// a target known to answer tells "blocked" from "no one there". On a Mac (2026-12-18, the Mac pass's 17.1) one target, run through
    /// <see cref="MacNetProbeLine"/> and read by <see cref="ParseMacNetProbe"/>; Seatbelt's block is an immediate EPERM, not a drop.
    /// <para>Since 2026-12-03 (plan reactive-taco items #3/#4/#7) the inside write comes back apart (the folder row holds it), the outside write
    /// is a row on your user folder, and loopback, internet and lan are rows on their <c>host:port</c>, each with its access column.</para>
    /// <para>Later on 2026-12-03 (the user's asks) both writes use one file name, which comes back with the inside write
    /// (<see cref="ShellDoctorProbes.InsideFile"/>); the outside row (<see cref="OutsideWriteLine"/>) shows the file tried under the folder and
    /// comes back in its own slot (<see cref="ShellDoctorProbes.Outside"/>), drawn under the inside row.</para>
    /// </remarks>
    public static async Task<ShellDoctorProbes> ProbeAsync(ShellRunner runner, Func<string, ProcessLaunch> launch, string workingFolder, string userFolder,
        bool windows, Func<string, bool> exists, CancellationToken cancellationToken, IReadOnlyList<ShellNetTarget>? network = null)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(launch);
        var lines = new List<ShellProbeLine>(3);
        string name = ProbeFileName();
        var inside = await WriteInsideAsync(runner, launch, workingFolder, name, windows, cancellationToken).ConfigureAwait(false);

        string outsideFile = Path.Combine(userFolder, name);
        string? failed = await RunAsync(runner, launch(WriteLine(outsideFile, windows)), cancellationToken).ConfigureAwait(false);
        bool? outsideDeleted = ProbeDelete(outsideFile);
        var outside = OutsideWriteLine(name, userFolder, failed, outsideDeleted is not null, outsideDeleted ?? true);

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

            if (windows)
            {
                var (ranFailed, output) = await RunReadingAsync(runner, launch(NetProbeLine(ShellContainment.WindowsPowerShellPath(), target.Host, target.Port)), cancellationToken)
                    .ConfigureAwait(false);
                lines.Add(JudgeNetwork(target, ranFailed is null ? ParseNetProbe(output) : null, ranFailed));
            }
            else if (!exists(client))
            {
                lines.Add(JudgeNetwork(target with { Skip = ShellText.ProbeNotRun(Path.GetFileName(client) + " " + ShellText.DoctorNotFound) }, null, null));
            }
            else
            {
                // A Mac (2026-12-18): nc's own lines, both streams, so no shell syntax rides the line (zsh and bash alike); the log keeps what it said.
                var (ranFailed, output) = await RunReadingAsync(runner, launch(MacNetProbeLine(client, target.Host, target.Port)), cancellationToken, errors: true)
                    .ConfigureAwait(false);
                DiagnosticLog.Debug(ShellKinds.Category, "shell doctor: the network probe said: " + (output.Length > 0 ? output.Replace('\n', ' ') : "(nothing)"));
                lines.Add(JudgeNetwork(target, ranFailed is null ? ParseMacNetProbe(output) : null, ranFailed));
            }
        }

        return new ShellDoctorProbes(inside.Wrote, inside.NotRun, lines, inside.File, outside, inside.Deleted);
    }

    /// <summary>The probe file's name, the same for the inside and the outside write: <c>.neon-doctor-&lt;guid&gt;</c>.</summary>
    internal static string ProbeFileName() => ".neon-doctor-" + Guid.NewGuid().ToString("N");

    /// <summary>
    /// The inside write (2026-12-03, factored out of <see cref="ProbeAsync"/> for the user's ask that it also run as you while isolation is off):
    /// <paramref name="name"/> written in <paramref name="workingFolder"/> through <paramref name="launch"/> (contained or not, the caller's), then
    /// deleted. Wrote true when it was there, false when it ran and wasn't, null with why when it couldn't run.
    /// </summary>
    internal static async Task<ShellInsideWrite> WriteInsideAsync(ShellRunner runner, Func<string, ProcessLaunch> launch, string workingFolder, string name, bool windows,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(launch);
        string? failed = await RunAsync(runner, launch(WriteLine(name, windows)), cancellationToken).ConfigureAwait(false);
        bool? deleted = ProbeDelete(Path.Combine(workingFolder, name));
        bool landed = deleted is not null;
        bool? wrote = failed is not null && !landed ? null : landed;
        return new ShellInsideWrite(name, wrote, wrote is null ? failed : null, deleted);
    }

    /// <summary>
    /// The outside write's row (2026-12-03, the user's asks: labeled outside, the file tried under the folder): ✓ <c>write no</c>, refused; ✗
    /// <c>write ok</c>, landed, then whether the doctor deleted it (<paramref name="deleted"/>, its own line since 2026-12-04, the user's ask); a dim
    /// row with why when it couldn't run. Its value is <paramref name="folder"/>, which it copies. Pure.
    /// </summary>
    internal static ShellProbeLine OutsideWriteLine(string name, string folder, string? failed, bool landed, bool deleted = true) =>
        failed is not null && !landed
            ? new ShellProbeLine(ShellMark.Skip, ShellText.OutsideLabel, ShellText.ProbeNotRun(failed), folder)
            : landed ? new ShellProbeLine(ShellMark.Bad, ShellText.OutsideLabel, ShellText.ProbeWriteOutsideLanded, folder, ShellText.GrantWrite, ShellText.GrantOk,
                Tried: ShellText.DoctorWrote(name, true), Deleted: deleted)
            : new ShellProbeLine(ShellMark.Good, ShellText.OutsideLabel, ShellText.ProbeWriteOutside, folder, ShellText.GrantWrite, ShellText.StateNo,
                Tried: ShellText.DoctorWrote(name, false));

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

        string target = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"127.0.0.1:{port}");
        return failed is not null && !reached
            ? new ShellProbeLine(ShellMark.Skip, ShellText.LoopbackLabel, ShellText.ProbeNotRun(failed), target)
            : reached ? new ShellProbeLine(ShellMark.Bad, ShellText.LoopbackLabel, ShellText.ProbeLoopbackReached, target, ShellText.ConnectAccess, ShellText.GrantOk)
            : new ShellProbeLine(ShellMark.Good, ShellText.LoopbackLabel, ShellText.ProbeLoopbackRefused, target, ShellText.ConnectAccess, ShellText.StateNo);
    }

    // ── The network probes (2026-12-02, the user's ask and picks) ───────────────────────────────────────────────────────────────────────

    /// <summary>The internet probe's host: Windows' own connectivity check (NCSI), which Windows contacts routinely, so no new party (the user's pick).</summary>
    public const string InternetProbeHost = "www.msftconnecttest.com";

    /// <summary>The internet probe's port: a TCP connect only, nothing sent.</summary>
    public const int InternetProbePort = 80;

    /// <summary>The router's ports the app tries for the local network probe, in order; the first that answers is the container's.</summary>
    public static readonly IReadOnlyList<int> RouterPorts = [53, 80, 443];

    /// <summary>How many listed hosts the doctor tries under <c>hosts</c> (2026-12-24): each starts a PowerShell in the container, so a long list isn't tried whole.</summary>
    internal const int HostProbes = 8;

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
    /// answer is ✓ where the mode blocks it and ✗ where it allows it (the app reached the same target). No verdict is a probe that couldn't run.
    /// Since 2026-12-03 (plan reactive-taco item #4) a row on its target (<see cref="ShellNetTarget.Shown"/>, copying <c>host:port</c>):
    /// <c>connect ok</c> reached, <c>connect no</c> not; a skip or no verdict the target dim (when one is known) with no column. Pure.
    /// </summary>
    public static ShellProbeLine JudgeNetwork(ShellNetTarget target, bool? reached, string? failed)
    {
        ArgumentNullException.ThrowIfNull(target);
        string? shown = target.Shown.Length > 0 ? target.Shown : null;
        if (target.Skip is { } skip)
        {
            return new ShellProbeLine(ShellMark.Skip, target.Label, skip, shown);
        }

        if (reached is not { } got)
        {
            return new ShellProbeLine(ShellMark.Skip, target.Label, ShellText.ProbeNotRun(failed ?? ShellText.ProbeNetNoVerdict), shown);
        }

        string? copy = target.Host is { } host ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{host}:{target.Port}") : null;
        return got
            ? new ShellProbeLine(target.Allowed ? ShellMark.Good : ShellMark.Bad, target.Label,
                target.Allowed ? ShellText.ProbeNetReached : target.WhyReached ?? ShellText.ProbeNetReachedBlocked, shown, ShellText.ConnectAccess, ShellText.GrantOk, copy)
            : new ShellProbeLine(target.Allowed ? ShellMark.Bad : ShellMark.Good, target.Label,
                target.Allowed ? target.WhyBlocked ?? (target.Label == ShellText.HostLabel ? ShellText.ProbeHostBlocked : ShellText.ProbeNetBlockedAllowed) : ShellText.ProbeNetBlocked, shown, ShellText.ConnectAccess, ShellText.StateNo, copy);
    }

    /// <summary>
    /// The network probes' targets for <paramref name="mode"/>, each checked from the app first (the control): the internet's
    /// <see cref="InternetProbeHost"/>, and the router's first port of <see cref="RouterPorts"/> that answers. A target the app can't reach is a skip
    /// with why. The connects run at once, each up to <see cref="ControlTimeout"/>. Under <c>hosts</c> (2026-12-24, <paramref name="hosts"/>) the internet
    /// must be blocked and the router's port is one the list doesn't open, which must be blocked too: the proof that the firewall applies the rules.
    /// Then the listed hosts (later on 2026-12-24, the user's ask), which must be reached: <see cref="HostTargets"/>. With the internet open beyond them
    /// (2026-12-25, <paramref name="hostsInternet"/>) it must be reached, at the name's IPv4 address the app looked up and tried itself: every IPv6 address is
    /// blocked there, and by name the app could be answered over IPv6 while the container's one wait went on an address it can't reach.
    /// </summary>
    public static async Task<IReadOnlyList<ShellNetTarget>> NetTargetsAsync(IsolationNetwork mode, CancellationToken cancellationToken, IReadOnlyList<IsolationHost>? hosts = null,
        bool hostsInternet = false)
    {
        bool byAddress = mode == IsolationNetwork.Hosts && hostsInternet;
        string? internetHost = byAddress ? await IPv4Async(InternetProbeHost, cancellationToken).ConfigureAwait(false) : InternetProbeHost;
        cancellationToken.ThrowIfCancellationRequested();
        var internetAnswers = internetHost is null ? Task.FromResult(false) : AnswersAsync(internetHost, InternetProbePort, cancellationToken);
        string? router = PickGateway(Gateways());
        var routerAnswers = router is null ? [] : RouterPorts.Select(port => AnswersAsync(router, port, cancellationToken)).ToList();
        var listed = mode == IsolationNetwork.Hosts ? hosts ?? [] : [];
        var hostTargets = listed.Take(HostProbes).SelectMany(host => HostPorts(host).Select(port => (Address: host.First, Port: port))).Distinct().ToList();
        var hostAnswers = hostTargets.Select(at => AnswersAsync(IsolationHosts.Text(at.Address), at.Port, cancellationToken)).ToList();
        // One wait over every connect (2026-12-03, the review's #94): none left unobserved, and a cancel is the caller's stop, never a "no answer".
        bool[] all = await Task.WhenAll([internetAnswers, .. routerAnswers, .. hostAnswers]).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        bool[] ports = all[1..(1 + routerAnswers.Count)];
        var answering = hostTargets.Where((_, i) => all[1 + routerAnswers.Count + i]).ToHashSet();
        return
        [
            InternetNetTarget(mode, hostsInternet, all[0] ? internetHost : null),
            RouterNetTarget(mode, router, ports, hosts, hostsInternet),
            .. HostTargets(listed, (address, port) => answering.Contains((address, port))),
        ];
    }

    /// <summary>
    /// The internet's target, tried at <paramref name="host"/> (its name, or the IPv4 address looked up for it), the row still naming it; null is a skip, the
    /// app got no answer. Open under <c>internet</c>, <c>both</c>, and <c>hosts</c> with <paramref name="hostsInternet"/> (2026-12-25). Pure.
    /// </summary>
    internal static ShellNetTarget InternetNetTarget(IsolationNetwork mode, bool hostsInternet, string? host)
    {
        bool allowed = mode is IsolationNetwork.Internet or IsolationNetwork.Both || (mode == IsolationNetwork.Hosts && hostsInternet);
        string shown = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{InternetProbeHost}:{InternetProbePort}");   // the row's value (2026-12-03, item #4)
        return host is not null
            ? new ShellNetTarget(ShellText.InternetLabel, host, InternetProbePort, shown, allowed)
            : new ShellNetTarget(ShellText.InternetLabel, null, 0, shown, allowed, ShellText.ProbeNetAppNoAnswer);
    }

    /// <summary>The first IPv4 address the app finds for <paramref name="name"/> within <see cref="ControlTimeout"/>; null for none.</summary>
    private static async Task<string?> IPv4Async(string name, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ControlTimeout);
        try
        {
            var found = await Dns.GetHostAddressesAsync(name, AddressFamily.InterNetwork, timeout.Token).ConfigureAwait(false);
            return found.FirstOrDefault()?.ToString();
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            return null;   // no name, or the timeout; the caller's own cancel is rethrown by NetTargetsAsync
        }
    }

    /// <summary>The ports a listed host is tried on: its own, <see cref="RouterPorts"/> with none, and none at all for a range.</summary>
    private static IReadOnlyList<int> HostPorts(IsolationHost host) => host.Prefix < 32 ? [] : host.Port is { } port ? [port] : RouterPorts;

    /// <summary>
    /// The listed hosts' targets under <c>hosts</c> (2026-12-24, the user's ask), each allowed: the router's row proves the rules block, these that they
    /// open. <paramref name="answers"/> is the control, whether the app got an answer. A silent host (a machine that is off) and a range are skips with
    /// why, and the hosts past <see cref="HostProbes"/> one line. Pure.
    /// </summary>
    internal static IReadOnlyList<ShellNetTarget> HostTargets(IReadOnlyList<IsolationHost> hosts, Func<uint, int, bool> answers)
    {
        var targets = new List<ShellNetTarget>();
        foreach (var host in hosts.Take(HostProbes))
        {
            var ports = HostPorts(host).Where(port => answers(host.First, port)).ToList();
            string address = IsolationHosts.Text(host.First);
            targets.Add(ports.Count > 0
                ? new ShellNetTarget(ShellText.HostLabel, address, ports[0],
                    ShellText.HostTarget(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{address}:{ports[0]}"), host.Note), true)
                : new ShellNetTarget(ShellText.HostLabel, null, 0, ShellText.HostTarget(host.Target, host.Note), true,
                    host.Prefix < 32 ? ShellText.ProbeHostRange : host.Port is null ? ShellText.ProbeHostSilent : ShellText.ProbeNetAppNoAnswer));
        }

        if (hosts.Count > HostProbes)
        {
            targets.Add(new ShellNetTarget(ShellText.HostLabel, null, 0, "", true, ShellText.ProbeHostsMore(hosts.Count - HostProbes)));
        }

        return targets;
    }

    /// <summary>
    /// The router's target given which of <see cref="RouterPorts"/> answered the app: the first that did, or under <c>hosts</c> the first that did and
    /// isn't in <paramref name="hosts"/>, a skip when they all are. With the internet open and no rules to close the private addresses (<c>internet</c>, or
    /// <c>hosts</c> with an empty list and <paramref name="hostsInternet"/>) a router reached is on a network Windows doesn't mark Private, and its line
    /// says so (2026-12-26, the review's #15). Pure.
    /// </summary>
    internal static ShellNetTarget RouterNetTarget(IsolationNetwork mode, string? router, IReadOnlyList<bool> answers, IReadOnlyList<IsolationHost>? hosts, bool hostsInternet = false)
    {
        bool lan = mode is IsolationNetwork.Lan or IsolationNetwork.Both;
        string? why = mode == IsolationNetwork.Internet || (mode == IsolationNetwork.Hosts && hostsInternet && hosts is not { Count: > 0 }) ? ShellText.ProbeNetNotPrivate : null;
        if (router is null)
        {
            return new ShellNetTarget(ShellText.LanLabel, null, 0, "", lan, ShellText.ProbeNetNoRouter);
        }

        var answering = RouterPorts.Where((_, i) => answers[i]).ToList();
        if (answering.Count == 0)
        {
            return new ShellNetTarget(ShellText.LanLabel, null, 0, ShellText.RouterAddress(router), lan, ShellText.ProbeNetRouterSilent);
        }

        uint address = System.Net.IPAddress.TryParse(router, out var parsed) && parsed.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? IsolationHosts.Number(parsed) : 0;
        var closed = mode == IsolationNetwork.Hosts ? answering.Where(port => !(hosts ?? []).Any(host => host.Opens(address, port))).ToList() : answering;
        return closed.Count == 0
            ? new ShellNetTarget(ShellText.LanLabel, null, 0, ShellText.RouterAddress(router), lan, ShellText.ProbeNetAllListed)
            : new ShellNetTarget(ShellText.LanLabel, router, closed[0], ShellText.RouterTarget(router, closed[0]), lan, WhyReached: why,
                WhyBlocked: mode == IsolationNetwork.Lan ? ShellText.ProbeNetBlockedNotPrivate : null);
    }

    /// <summary>
    /// A Mac's network target for <paramref name="mode"/> (2026-12-18, the Mac pass's 17.1, the user's pick): one row, <see cref="ShellText.MacNetLabel"/>,
    /// on <see cref="InternetProbeHost"/>, checked from the app first as Windows' are. Seatbelt can't tell the internet from the local network, so
    /// every mode but <c>none</c> allows it (MAC.md), and a router probe would say nothing the internet's doesn't.
    /// </summary>
    public static async Task<IReadOnlyList<ShellNetTarget>> MacNetTargetsAsync(IsolationNetwork mode, CancellationToken cancellationToken)
    {
        bool answers = await AnswersAsync(InternetProbeHost, InternetProbePort, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return [MacNetTarget(mode, answers)];
    }

    /// <summary>The Mac's one target, given whether the app reached <see cref="InternetProbeHost"/> (the control). Pure.</summary>
    public static ShellNetTarget MacNetTarget(IsolationNetwork mode, bool answers)
    {
        string shown = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{InternetProbeHost}:{InternetProbePort}");
        bool allowed = mode != IsolationNetwork.None;
        return answers
            ? new ShellNetTarget(ShellText.MacNetLabel, InternetProbeHost, InternetProbePort, shown, allowed)
            : new ShellNetTarget(ShellText.MacNetLabel, null, 0, shown, allowed, ShellText.ProbeNetAppNoAnswer);
    }

    /// <summary>
    /// A Mac's network probe line (2026-12-18): Apple's <c>nc</c>, a connect only (<c>-z</c>), verbose so it says how it went, with a 3 s connect limit
    /// (<c>-G</c>; <c>-w</c> alone leaves a silent host to the system's 75 s). No shell syntax, so it reads alike in zsh and bash. Pure; the host is
    /// the app's own, never typed.
    /// </summary>
    public static string MacNetProbeLine(string nc, string host, int port)
    {
        int seconds = ContainerWaitMs / 1000;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{nc} -z -v -G {seconds} -w {seconds} {host} {port}");
    }

    /// <summary>
    /// <c>nc -z -v</c>'s verdict in <paramref name="output"/> (2026-12-18, read on this Mac): true for "Connection to … succeeded!" or a refusal (an
    /// answer either way, as Windows' script reads one), false for any other failed connect — Seatbelt's block is "Operation not permitted"
    /// (EPERM, one line per address), a silent host "Operation timed out", a name that won't resolve <c>getaddrinfo</c>'s — and null when it said
    /// neither (it didn't run). Whole lines only, as <see cref="ParseNetProbe"/>. Pure.
    /// </summary>
    public static bool? ParseMacNetProbe(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var lines = output.Split('\n').Select(line => line.Trim()).ToList();
        if (lines.Any(line => line.StartsWith("Connection to ", StringComparison.Ordinal) && line.EndsWith(" succeeded!", StringComparison.Ordinal))
            || lines.Any(line => line.StartsWith("nc: ", StringComparison.Ordinal) && line.EndsWith("failed: Connection refused", StringComparison.Ordinal)))
        {
            return true;
        }

        return lines.Any(line => line.StartsWith("nc: ", StringComparison.Ordinal)
            && (line.Contains(" failed: ", StringComparison.Ordinal) || line.StartsWith("nc: getaddrinfo", StringComparison.Ordinal)))
            ? false : null;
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

    // ── The tools started in the container (2026-12-03, plan reactive-taco item #1) ────────────────────────────────────────────────────────

    /// <summary>
    /// The arguments that start the tool <paramref name="label"/> harmlessly (split out of <see cref="ToolProbeLine"/> on 2026-12-03, so the
    /// doctor's <c>ran …</c> line shows exactly what ran): a shell that exits at once, <c>dotnet --list-runtimes</c> (its <c>--version</c> fails
    /// on a runtime-only install), node resolving its own program as a module (later on 2026-12-03, the user's hand run: <c>node --version</c> ran
    /// while every isolated script failed in the module loader, which this goes through), else <c>--version</c>. Quoted for cmd on Windows and a
    /// POSIX shell elsewhere. Pure.
    /// </summary>
    public static string ToolProbeArguments(string label, bool windows)
    {
        ArgumentNullException.ThrowIfNull(label);
        return label switch
        {
            "powershell" => "-NoProfile -NonInteractive -Command exit",
            "cmd" => "/d /c exit 0",
            "bash" or "zsh" => windows ? "-c \"exit 0\"" : "-c 'exit 0'",
            "dotnet" => "--list-runtimes",
            "node" => windows ? "-e \"require.resolve(process.execPath)\"" : "-e 'require.resolve(process.execPath)'",
            _ => "--version",
        };
    }

    /// <summary>
    /// The shell line that starts the tool <paramref name="label"/> at <paramref name="path"/> harmlessly: the path, then
    /// <see cref="ToolProbeArguments"/>. The path quoted as <see cref="NetProbeLine"/> and <see cref="WriteLine"/> quote theirs, so nothing the
    /// police's watch forbids rides along (the e2159a5a lesson). Pure.
    /// </summary>
    public static string ToolProbeLine(string label, string path, bool windows)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(path);
        return (windows ? "\"" + path + "\"" : "'" + path.Replace("'", "'\\''", StringComparison.Ordinal) + "'") + " " + ToolProbeArguments(label, windows);
    }

    /// <summary>
    /// Starts each ✓ tool found in the container (2026-12-03, plan reactive-taco item #1, the user's go-ahead: a real start catches what the rules
    /// can't), all at once, each up to <paramref name="timeout"/>, through <paramref name="launch"/> (the probes' own). The program started is the
    /// one judged (<see cref="ShellProgramVerdict.Judged"/>: 5.1 for the Store's pwsh). A tool refused, or not found, is never started. Each comes
    /// back with <see cref="ShellDoctorTool.Ran"/>: true it exited 0; false with the first line of its error, "no answer in 5 s", or why it
    /// couldn't start.
    /// <para>With <paramref name="isolated"/> false (2026-12-03, the user's pick while isolation is off: prove the tool runs now) every tool found
    /// is started as you, a refused one too, at its own path: unisolated, the Store's pwsh runs itself.</para>
    /// </summary>
    public static async Task<IReadOnlyList<ShellDoctorTool>> ProbeToolsAsync(ShellRunner runner, Func<string, ProcessLaunch> launch, IReadOnlyList<ShellDoctorTool> tools,
        bool windows, TimeSpan timeout, CancellationToken cancellationToken, bool isolated = true)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(tools);
        return await Task.WhenAll(tools.Select(async tool =>
        {
            if (tool.Path is not { } path || (isolated && tool.Verdict is { Mark: not ShellMark.Good }))
            {
                return tool;
            }

            string program = isolated ? tool.Verdict?.Judged ?? path : path;
            var run = await RunToolAsync(runner, launch(ToolProbeLine(tool.Label, program, windows)), timeout, cancellationToken).ConfigureAwait(false);
            return run.Failed is { } failed ? tool with { Ran = false, RunNote = ShellText.ProbeNotRun(failed) }
                : !run.Ended ? tool with { Ran = false, RunNote = ShellText.DoctorToolNoAnswer }
                : run.ExitCode == 0 ? tool with { Ran = true }
                : tool with { Ran = false, RunNote = run.FirstLine ?? ShellText.DoctorToolExited(run.ExitCode ?? -1) };
        })).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs one tool's launch to its end or <paramref name="timeout"/>: why it couldn't start (null when it did), whether it ended, its exit code,
    /// and its error's telling line (<see cref="ErrorLine"/>) for a failure's note.
    /// </summary>
    private static async Task<(string? Failed, bool Ended, int? ExitCode, string? FirstLine)> RunToolAsync(ShellRunner runner, ProcessLaunch launch, TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ProcessSession session;
        try
        {
            session = runner.Start(launch, ShellRunner.NewId(Random.Shared, "doctor"));
        }
        catch (ShellStartException ex)
        {
            return (ShellCheck.StripError(ex.Message).Split('\n')[0], false, null, null);
        }

        await using (session.ConfigureAwait(false))
        {
            session.CloseInput();
            bool ended = await session.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
            var output = session.Output.Lines().Concat(session.Output.Unfinished()).ToList();
            var errors = output.Where(line => line.IsError).Select(line => line.Text).ToList();
            return (null, ended, ended ? session.ExitCode : null, ErrorLine(errors.Count > 0 ? errors : [.. output.Select(line => line.Text)]));
        }
    }

    /// <summary>
    /// The line of a failure's output that says what went wrong (later on 2026-12-03, the user's hand run: npm's note read <c>node:fs:2745</c>, the
    /// first line of Node's crash, whose <c>Error: EPERM: operation not permitted, lstat 'C:\'</c> came four lines on): the first that starts with
    /// an error's name (<c>Error:</c>, <c>TypeError:</c>, <c>error:</c>, <c>fatal:</c>, <c>ERROR</c>), else the first non-empty line, trimmed; null
    /// for none. Pure.
    /// </summary>
    public static string? ErrorLine(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var shown = lines.Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        static bool Names(string line)
        {
            int colon = line.IndexOf(':', StringComparison.Ordinal);
            string head = colon > 0 ? line[..colon] : line.Split(' ')[0];
            return head.Length > 0 && head.All(char.IsLetter)
                && (head.EndsWith("Error", StringComparison.Ordinal) || head.EndsWith("Exception", StringComparison.Ordinal)
                    || head.Equals("error", StringComparison.OrdinalIgnoreCase) || head.Equals("fatal", StringComparison.OrdinalIgnoreCase));
        }

        return shown.FirstOrDefault(Names) ?? shown.FirstOrDefault();
    }

    /// <summary>The shell line that writes a word to <paramref name="path"/>, quoted for cmd or a POSIX shell.</summary>
    internal static string WriteLine(string path, bool windows) =>
        windows ? "echo neon> \"" + path + "\"" : "echo neon > '" + path.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>Runs one probe's launch to its end (or the timeout): why it couldn't start (null when it ran), and what it printed on stdout (2026-12-03, the review's #2: an error's echo of the script is never read as its verdict).</summary>
    private static async Task<(string? Failed, string Output)> RunReadingAsync(ShellRunner runner, ProcessLaunch launch, CancellationToken cancellationToken, bool errors = false)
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
            return (null, string.Join("\n", session.Output.Lines().Concat(session.Output.Unfinished()).Where(line => errors || !line.IsError).Select(line => line.Text)));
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

    /// <summary>
    /// Deletes a probe's <paramref name="path"/> when it is there: null when it isn't (nothing landed), true when deleted, false when it landed and
    /// couldn't be deleted (2026-12-04, the user's ask: the delete its own line; whether it was there alone until then).
    /// </summary>
    private static bool? ProbeDelete(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "shell doctor: couldn't delete its probe file " + path + ": " + ex.Message);
            return false;
        }

        return true;
    }
}

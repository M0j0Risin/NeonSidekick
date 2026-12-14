using System.Globalization;
using System.Text.Json;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Shell;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Comfy;

/// <summary>ComfyUI's <c>/system_stats</c> read into parts (2026-12-13, <c>/comfy doctor</c>): the versions and each device's memory, the names raw.</summary>
public sealed record ComfyServerStats(string? Version, string? Python, IReadOnlyList<ComfyDevice> Devices);

/// <summary>One device of <see cref="ComfyServerStats"/>: its raw name (<c>cuda:0 NVIDIA … : cudaMallocAsync</c>) and its VRAM in bytes.</summary>
public sealed record ComfyDevice(string Name, double Free, double Total);

/// <summary>ComfyUI's <c>/queue</c> counted: the jobs running and waiting.</summary>
public sealed record ComfyQueue(int Running, int Pending);

/// <summary>
/// <c>/comfy doctor --try</c>'s run (2026-12-13): the workflow, its small size and steps, then how it went: the seconds and the kept picture,
/// the error, or <see cref="NotRun"/>'s reason.
/// </summary>
public sealed record ComfyDoctorTry(string Workflow, int Width, int Height, int Steps, double Seconds = 0, string? Path = null, string? Error = null, string? NotRun = null);

/// <summary>
/// What <see cref="ComfyDoctor.Build"/> reports, gathered by the screen (2026-12-13): the server and its queue (or why not), the tools' switch,
/// the workflows and the skipped files, the offered names (and the ones no workflow answers), the folders, the output folder's pictures, and
/// the server check's findings per workflow (null when it wasn't run).
/// </summary>
public sealed record ComfyDoctorFacts(
    string? Url,
    ComfyServerStats? Stats,
    string? ServerError,
    ComfyQueue? Queue,
    string? QueueError,
    bool ToolsOn,
    IReadOnlyList<ComfyWorkflow> Workflows,
    IReadOnlyList<ComfyWorkflowProblem> Problems,
    IReadOnlyList<string> Offered,
    IReadOnlyList<string> Stale,
    IReadOnlyList<string> Roots,
    string OutputFolder,
    int? Pictures,
    long PictureBytes,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Findings,
    IReadOnlySet<string> Unchecked,
    ComfyDoctorTry? Try = null);

/// <summary>
/// <c>/comfy doctor</c>'s report (2026-12-13, the user's ask: <c>/comfy status</c>'s place, looking and working like <c>/shell doctor</c>): the
/// facts (Server, GPU, Queue, Tools, Folders, Output), then a checklist (each offered workflow a row, the hidden ones folded into one unless
/// one has a finding, stale offered names, skipped files, and <c>--try</c>'s run). Pure; the screen gathers the facts.
/// </summary>
public static class ComfyDoctor
{
    /// <summary>The longest a workflow's name may take in the label column before it is cut in the middle.</summary>
    public const int MaxLabelCells = 32;

    /// <summary>The report, its rows drawn for any width.</summary>
    public static ShellReport Build(ComfyDoctorFacts facts, bool copyGlyphs)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var offered = ComfyWorkflowCatalog.Offered(facts.Workflows, facts.Offered);
        var hidden = facts.Workflows.Where(w => !offered.Contains(w)).ToList();
        var hiddenBroken = hidden.Where(w => FindingsOf(facts, w) is { Count: > 0 }).ToList();
        int hiddenFolded = hidden.Count - hiddenBroken.Count;
        var offeredSet = new HashSet<string>(facts.Offered.Select(n => n.Trim()), StringComparer.OrdinalIgnoreCase);

        // The label column: the longest label shown, a long name capped.
        var labels = new List<string> { ComfyText.DoctorServerLabel, ComfyText.DoctorGpuLabel, ComfyText.DoctorQueueLabel, ComfyText.DoctorToolsLabel, ComfyText.DoctorFoldersLabel, ComfyText.DoctorOutputLabel };
        labels.AddRange(offered.Select(w => w.Name));
        labels.AddRange(hiddenBroken.Select(w => w.Name));
        labels.AddRange(facts.Stale);
        labels.AddRange(facts.Problems.Select(p => Path.GetFileName(p.FilePath)));
        if (hiddenFolded > 0)
        {
            labels.Add(ComfyText.DoctorHiddenRow(hiddenFolded));
        }

        if (facts.Try is not null)
        {
            labels.Add(ComfyText.DoctorTryLabel);
        }

        if (facts.Workflows.Count == 0 && facts.Problems.Count == 0 && facts.Stale.Count == 0)
        {
            labels.Add(ComfyText.DoctorWorkflowsLabel);
        }

        int cells = Math.Min(MaxLabelCells, labels.Max(l => TextCells.Width(UntrustedText.OneLine(l)))) + 2;
        var lines = new List<ShellReportLine>();
        Facts(facts, offered, cells, copyGlyphs, lines);
        lines.Add(ShellReportLine.Blank);

        // The checklist rows: mark, label, detail, state; the details padded to one column.
        var rows = new List<(ShellMark Mark, string Label, string Detail, string State, bool DimState, List<ShellReportLine> Notes)>();
        bool server = facts.Url is not null && facts.Stats is not null;
        if (facts.Workflows.Count == 0 && facts.Problems.Count == 0 && facts.Stale.Count == 0)
        {
            rows.Add((ShellMark.Skip, ComfyText.DoctorWorkflowsLabel, ComfyText.DoctorNoneYet, "", true,
                [ShellText.DimFactLine(2, Bench.BenchText.TreeLast + ComfyText.DoctorAddWorkflowNote, copyGlyphs, ComfyText.DoctorOfferedAction)]));
        }

        foreach (var workflow in offered)
        {
            rows.Add(WorkflowRow(facts, workflow, hidden: false, server));
        }

        if (hiddenFolded > 0)
        {
            bool allChecked = server && facts.Findings is not null && hidden.Except(hiddenBroken).All(w => !facts.Unchecked.Contains(w.Name));
            rows.Add((allChecked ? ShellMark.Good : ShellMark.Skip, ComfyText.DoctorHiddenRow(hiddenFolded),
                allChecked ? ComfyText.DoctorCheckedAgainst : NotCheckedWhy(facts), allChecked ? ComfyText.DoctorOk : "", !allChecked, []));
        }

        foreach (var workflow in hiddenBroken)
        {
            rows.Add(WorkflowRow(facts, workflow, hidden: true, server));
        }

        foreach (string name in facts.Stale)
        {
            rows.Add((ShellMark.Skip, name, ComfyText.DoctorStaleDetail, "", true,
                [ShellText.DimFactLine(2, Bench.BenchText.TreeLast + ComfyText.DoctorStaleNote, copyGlyphs, ComfyText.DoctorOfferedAction)]));
        }

        foreach (var problem in facts.Problems)
        {
            string file = Path.GetFileName(problem.FilePath);
            bool wasOffered = offeredSet.Contains(Path.GetFileNameWithoutExtension(problem.FilePath));
            rows.Add((ShellMark.Bad, file, ComfyText.DoctorSkipped + (wasOffered ? " · offered" : ""), ComfyText.DoctorNo, false,
                [Note(ComfyText.DoctorSkippedNote(UntrustedText.OneLine(problem.Problem)), warning: false)]));
        }

        if (facts.Try is { } run)
        {
            rows.Add(TryRow(run, copyGlyphs));
        }

        int detailCells = rows.Count == 0 ? 0 : rows.Max(r => TextCells.Width(r.Detail));
        foreach (var row in rows)
        {
            lines.Add(Row(row.Mark, row.Label, cells, row.Detail, detailCells, row.State, row.DimState));
            lines.AddRange(row.Notes);
        }

        string left = facts.Url ?? ComfyText.DoctorNoUrl;
        return new ShellReport(TranscriptHeadings.At(ComfyText.DoctorTitle, left, ""), ComfyText.PlainHeading(left), lines);
    }

    private static void Facts(ComfyDoctorFacts facts, IReadOnlyList<ComfyWorkflow> offered, int cells, bool copyGlyphs, List<ShellReportLine> lines)
    {
        string LeadOf(string label) => ShellText.ReportMargin + Markup.Escape(TextCells.Cell(label, cells));

        if (facts.Url is null)
        {
            lines.Add(ShellText.FactLine(ComfyText.DoctorServerLabel, cells, [ComfyText.DoctorNoUrl], [], warning: true));
            lines.Add(ShellText.DimFactLine(cells, Bench.BenchText.TreeLast + ComfyText.DoctorNoUrlHint, copyGlyphs, ComfyText.DoctorToolsAction));
        }
        else if (facts.Stats is { } stats)
        {
            string versions = string.Join(" · ", new[] { stats.Version is { } v ? "ComfyUI " + v : null, stats.Python is { } p ? "Python " + p : null }.OfType<string>());
            lines.Add(ShellText.FactLine(ComfyText.DoctorServerLabel, cells, [versions.Length > 0 ? versions : ComfyText.DoctorAnswered], []));
            for (int i = 0; i < stats.Devices.Count; i++)
            {
                var device = stats.Devices[i];
                string gpu = GpuName(device.Name) + (device.Total > 0 ? " · " + Gb(device.Free) + " of " + Gb(device.Total) + " GB VRAM free" : "");
                lines.Add(ShellText.FactLine(i == 0 ? ComfyText.DoctorGpuLabel : "", cells, [UntrustedText.OneLine(gpu)], []));
            }

            if (facts.Queue is { } queue)
            {
                lines.Add(ShellText.FactLine(ComfyText.DoctorQueueLabel, cells, [ComfyText.DoctorQueue(queue.Running, queue.Pending)], []));
            }
            else if (facts.QueueError is { } queueError)
            {
                lines.Add(ShellText.FactLine(ComfyText.DoctorQueueLabel, cells, [Reason(queueError)], [], warning: true));
            }
        }
        else
        {
            lines.Add(ShellText.FactLine(ComfyText.DoctorServerLabel, cells, [Reason(facts.ServerError ?? ComfyText.DoctorAnswered)], [], warning: true));
        }

        int offeredCount = offered.Count;
        if (!facts.ToolsOn)
        {
            lines.Add(ShellText.FactLine(ComfyText.DoctorToolsLabel, cells, [ComfyText.DoctorToolsOff], []));
        }
        else
        {
            string tools = ComfyText.DoctorToolsOn(offeredCount, facts.Workflows.Count);
            bool noUrl = facts.Url is null && offeredCount > 0;
            lines.Add(ShellText.FactLine(ComfyText.DoctorToolsLabel, cells, [noUrl ? tools + ComfyText.DoctorToolsNoUrl : tools], [], warning: noUrl));
        }

        for (int i = 0; i < facts.Roots.Count; i++)
        {
            string label = i == 0 ? ComfyText.DoctorFoldersLabel : "";
            string root = facts.Roots[i];
            lines.Add(ShellText.FactLine(label, cells, [root], []) with
            {
                MarkupAt = ShellText.DoctorPathMarkup(LeadOf(label), root, dimPath: false, copies: true, width => Math.Max(8, width - 1 - 2 - cells - ShellText.CopyLeadCells(copyGlyphs)), copyGlyphs),
                Copy = root,
            });
        }

        string count = facts.Pictures is { } pictures ? ComfyText.DoctorPictures(pictures, facts.PictureBytes) : ComfyText.DoctorNoPicturesYet;
        int countCells = TextCells.Width(count);
        lines.Add(ShellText.FactLine(ComfyText.DoctorOutputLabel, cells, [facts.OutputFolder, count], [TextCells.Width(facts.OutputFolder)], dimLast: facts.Pictures is null) with
        {
            MarkupAt = ShellText.DoctorPathMarkup(LeadOf(ComfyText.DoctorOutputLabel), facts.OutputFolder, dimPath: false, copies: true,
                width => Math.Max(8, Math.Min(TextCells.Width(facts.OutputFolder), width - 1 - 2 - cells - ShellText.CopyLeadCells(copyGlyphs) - 2 - countCells)), copyGlyphs,
                facts.Pictures is null ? Theme.StyleMarkup(Theme.DimText, count) : Markup.Escape(count)),
            Copy = facts.OutputFolder,
        });
    }

    private static (ShellMark, string, string, string, bool, List<ShellReportLine>) WorkflowRow(ComfyDoctorFacts facts, ComfyWorkflow workflow, bool hidden, bool server)
    {
        var d = workflow.Defaults;
        string detail = ComfyFamilies.Name(workflow.Family) + " · " + ComfyText.InputShape(workflow) + " · "
            + d.Width.ToString(CultureInfo.InvariantCulture) + "×" + d.Height.ToString(CultureInfo.InvariantCulture) + (hidden ? " · hidden" : "");
        var notes = new List<ShellReportLine>();
        ShellMark mark;
        string state;
        bool dim = false;
        if (FindingsOf(facts, workflow) is { Count: > 0 } found)
        {
            mark = ShellMark.Bad;
            state = found.Count == 1 ? ComfyText.DoctorOneFinding : found.Count.ToString(CultureInfo.InvariantCulture) + " findings";
            notes.AddRange(found.Select(f => Note(UntrustedText.OneLine(f), warning: true)));
        }
        else if (!server || facts.Findings is null)
        {
            mark = ShellMark.Skip;
            state = NotCheckedWhy(facts);
            dim = true;
        }
        else if (facts.Unchecked.Contains(workflow.Name))
        {
            mark = ShellMark.Skip;
            state = ComfyText.DoctorNotFullyChecked;
            dim = true;
        }
        else
        {
            mark = ShellMark.Good;
            state = ComfyText.DoctorOk;
        }

        if ((workflow.LorasOff?.Count ?? 0) > 0)
        {
            notes.Add(Note(ComfyText.LorasOffPart(workflow)[3..], warning: false));
        }

        if (ComfyText.TriggerWordsFact(workflow, ComfyText.TriggerWordsLabel) is { Length: > 0 } words)
        {
            notes.Add(Note(UntrustedText.OneLine(words), warning: false));
        }

        if (!workflow.Placeholders.Contains(ComfyWorkflow.SeedKey))
        {
            notes.Add(Note(ComfyText.DoctorNoSeed, warning: false));
        }

        return (mark, workflow.Name, detail, state, dim, notes);
    }

    private static (ShellMark, string, string, string, bool, List<ShellReportLine>) TryRow(ComfyDoctorTry run, bool copyGlyphs)
    {
        string detail = ShellText.ShortPath(UntrustedText.OneLine(run.Workflow), MaxLabelCells) + " · " + run.Width.ToString(CultureInfo.InvariantCulture) + "×" + run.Height.ToString(CultureInfo.InvariantCulture)
            + " · " + run.Steps.ToString(CultureInfo.InvariantCulture) + " steps";
        if (run.NotRun is { } why)
        {
            return (ShellMark.Skip, ComfyText.DoctorTryLabel, ComfyText.DoctorNotRun(why), "", true, []);
        }

        if (run.Error is { } error)
        {
            return (ShellMark.Bad, ComfyText.DoctorTryLabel, detail, ComfyText.DoctorFailed, false, [Note(Reason(error), warning: true)]);
        }

        var notes = new List<ShellReportLine>();
        if (run.Path is { } path)
        {
            notes.Add(ShellText.DoctorCopyNoteLine(4, path, copyGlyphs));
        }

        return (ShellMark.Good, ComfyText.DoctorTryLabel, detail, ComfyText.DoctorRan(run.Seconds), false, notes);
    }

    private static IReadOnlyList<string>? FindingsOf(ComfyDoctorFacts facts, ComfyWorkflow workflow) =>
        facts.Findings is { } all && all.TryGetValue(workflow.Name, out var found) ? found : null;

    private static string NotCheckedWhy(ComfyDoctorFacts facts) =>
        facts.Url is null ? ComfyText.DoctorNotChecked
        : facts.Stats is null ? ComfyText.DoctorNotCheckedNoAnswer
        : ComfyText.DoctorNotChecked;

    /// <summary>
    /// A checklist row: <c>  ✓ name   detail   state</c>, the name cut in the middle past <see cref="MaxLabelCells"/>, the detail padded to the
    /// rows' column and, at a width too narrow for it, cut in the middle so the state stays on the line. The plain text keeps the whole detail.
    /// </summary>
    private static ShellReportLine Row(ShellMark mark, string label, int labelCells, string detail, int detailCells, string state, bool dimState)
    {
        string glyph = ShellText.MarkGlyph(mark);
        string name = ShellText.ShortPath(UntrustedText.OneLine(label), labelCells - 2);
        string padded = TextCells.Cell(name, labelCells - 2);
        string lead = ShellText.ReportMargin + Theme.StyleMarkup(ShellText.MarkStyle(mark), glyph) + " " + Markup.Escape(padded) + "  ";
        int leadCells = TextCells.Width(ShellText.ReportMargin + glyph + " " + padded + "  ");
        int stateCells = state.Length > 0 ? 2 + TextCells.Width(state) : 0;
        string stateMarkup = state.Length == 0 ? ""
            : "  " + (dimState ? Theme.StyleMarkup(Theme.DimText, state) : mark == ShellMark.Bad ? Theme.StyleMarkup(Theme.WarnText, state) : Markup.Escape(state));
        string plain = (ShellText.ReportMargin + glyph + " " + padded + "  " + (state.Length > 0 ? TextCells.Cell(detail, detailCells) : detail) + (state.Length > 0 ? "  " + state : "")).TrimEnd();
        return new ShellReportLine(width =>
        {
            int room = Math.Max(8, width - 1 - leadCells - stateCells);
            string shown = ShellText.ShortPath(detail, room);
            if (state.Length > 0)
            {
                shown = TextCells.Cell(shown, Math.Min(detailCells, room));
            }

            return lead + (state.Length == 0 && dimState ? Theme.StyleMarkup(Theme.DimText, shown) : Markup.Escape(shown)) + stateMarkup;
        }, plain, mark == ShellMark.Bad);
    }

    /// <summary>A note under a row at column 4, dim or in the warning color, cut in the middle to the width.</summary>
    private static ShellReportLine Note(string text, bool warning)
    {
        const string Indent = "    ";
        string note = Bench.BenchText.TreeLast + text;
        return new ShellReportLine(
            width => Indent + Theme.StyleMarkup(warning ? Theme.WarnText : Theme.DimText, ShellText.ShortPath(note, Math.Max(8, width - 1 - Indent.Length))),
            Indent + note, warning);
    }

    /// <summary>A client's error sentence without its <c>Error: </c> lead, for a fact row.</summary>
    public static string Reason(string error) =>
        error.StartsWith("Error: ", StringComparison.Ordinal) ? error["Error: ".Length..] : error;

    /// <summary>
    /// A device's name as the GPU row shows it (2026-12-13, the mockup): ComfyUI's trailing <c> : cudaMallocAsync</c>, then its leading
    /// <c>cuda:0 </c> dropped, the raw name kept when nothing would be left. Pure.
    /// </summary>
    public static string GpuName(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        string name = raw.Trim();
        int colon = name.LastIndexOf(" : ", StringComparison.Ordinal);
        if (colon > 0)
        {
            name = name[..colon].TrimEnd();
        }

        if (System.Text.RegularExpressions.Regex.Match(name, @"^[a-z]+:\d+\s+", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) is { Success: true } lead)
        {
            name = name[lead.Length..];
        }

        name = name.Trim();
        return name.Length > 0 ? name : raw.Trim();
    }

    private static string Gb(double bytes) => (bytes / (1024.0 * 1024 * 1024)).ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>
    /// The pictures under <paramref name="full"/> and their bytes (2026-12-13): a walk that skips hidden files, follows no link, skips an
    /// unreadable folder and counts only picture names. Null when the folder isn't there, or (2026-12-14, review #22) when the walk fails part-way
    /// (the folder or a file in it gone or locked mid-walk): it threw past every catch and ended the app. <paramref name="walk"/> is the walk's
    /// seam for tests; null, the real one.
    /// </summary>
    public static (int Count, long Bytes)? CountPictures(string full, CancellationToken cancellationToken, Func<string, IEnumerable<FileInfo>>? walk = null)
    {
        if (!Directory.Exists(full))
        {
            return null;
        }

        walk ??= static folder => new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        });
        int count = 0;
        long bytes = 0;
        try
        {
            foreach (var file in walk(full))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Files.ImageFile.IsImagePath(file.Name))
                {
                    count++;
                    bytes += file.Length;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return (count, bytes);
    }

    /// <summary><c>/queue</c>'s answer counted: <c>queue_running</c> and <c>queue_pending</c>'s lengths, or null when it holds neither. Pure.</summary>
    public static ComfyQueue? ParseQueue(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            int Count(string key) => root.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : -1;
            int running = Count("queue_running"), pending = Count("queue_pending");
            return running < 0 && pending < 0 ? null : new ComfyQueue(Math.Max(0, running), Math.Max(0, pending));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

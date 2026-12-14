using System.Diagnostics;
using System.Text.Json.Nodes;
using NeonSidekick.Comfy;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// <c>/comfy doctor [--try]</c> (2026-12-13, the user's ask: <c>/comfy status</c>'s place, working and looking like <c>/shell doctor</c>): the
/// server, its GPU and queue, the tools' switch, the folders, the output folder's pictures, then every workflow checked against the server
/// (<see cref="ComfyServerCheck"/>), and with <c>--try</c> one small run first (<see cref="ComfyTestRun"/>), its picture shown above the
/// report. Everything waits under one spinner, Esc and Ctrl+C watched; a cancel writes nothing. The report is <see cref="ComfyDoctor.Build"/>'s.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary><c>/comfy doctor</c>'s word, its completion note, and <c>--try</c>. Pinned.</summary>
    public const string ComfyDoctorWord = "doctor";
    public const string ComfyDoctorNote = "check the ComfyUI server and every workflow";
    public const string ComfyTryFlag = "--try";

    /// <summary>The doctor's line, as the Tools › Apps › ComfyUI <c>d</c> key runs it.</summary>
    public const string ComfyDoctorLine = "/comfy " + ComfyDoctorWord;

    /// <summary>The tests' folder for the manager's and the doctor's test pictures, never the user's temp (2026-12-13).</summary>
    internal string ComfyTestFolderForTests
    {
        set => _menu.ComfyTestFolder = value;
    }

    /// <summary>Why <c>--try</c> didn't run when the server didn't answer. Pinned.</summary>
    public const string ComfyTryNoAnswer = "the server didn't answer";

    /// <summary>
    /// Whether <paramref name="args"/> is <c>doctor</c> (false) or <c>doctor --try</c> (true), in any case and spacing; null for anything else,
    /// which falls to the verbs' usage error. Pure.
    /// </summary>
    public static bool? ComfyDoctorArgs(string args)
    {
        var words = (args ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length switch
        {
            1 when string.Equals(words[0], ComfyDoctorWord, StringComparison.OrdinalIgnoreCase) => false,
            2 when string.Equals(words[0], ComfyDoctorWord, StringComparison.OrdinalIgnoreCase) && string.Equals(words[1], ComfyTryFlag, StringComparison.OrdinalIgnoreCase) => true,
            _ => null,
        };
    }

    /// <summary>The doctor: the facts gathered under the watch, then the report written; a cancel says <see cref="CancelledNotice"/>.</summary>
    private async Task ComfyDoctorAsync(bool tryRun, CancellationToken cancellationToken)
    {
        ComfyDoctorFacts? facts = null;
        string? picture = null;
        bool stopped = await WaitUnderWatchAsync(async token =>
        {
            (facts, picture) = await GatherComfyDoctorAsync(tryRun, token).ConfigureAwait(false);
        }, KeySource.IsTurnCancel, cancellationToken).ConfigureAwait(false);
        if (stopped || facts is null)
        {
            _transcript.Notice(CancelledNotice);
            return;
        }

        if (picture is not null)
        {
            ShowComfyTryPicture(picture);
        }

        WriteReport(ComfyDoctor.Build(facts, copyGlyphs: _pane.Enabled));
    }

    /// <summary>The facts, off the screen's thread: the server's answers, the try (before the checks), the checks, and the output's count.</summary>
    private async Task<(ComfyDoctorFacts Facts, string? Picture)> GatherComfyDoctorAsync(bool tryRun, CancellationToken cancellationToken)
    {
        var effective = _effective();
        Uri? url = ComfyStudio.ServerOf(effective);
        var client = url is null ? null : _comfy.Client();
        var (workflows, problems) = _comfy.Catalog.Scan();
        var offeredNames = effective.ComfyWorkflowsOffered ?? [];
        var broken = problems.Select(p => Path.GetFileNameWithoutExtension(p.FilePath)).ToList();
        var stale = OfferedNames.Stale(offeredNames, workflows.Select(w => w.Name), broken, StringComparer.OrdinalIgnoreCase);

        ComfyServerStats? stats = null;
        string? serverError = null;
        ComfyQueue? queue = null;
        string? queueError = null;
        if (client is not null)
        {
            await _transcript.WithSpinnerAsync(ComfyText.DoctorChecking, async () =>
            {
                var (body, error) = await client.SystemStatsAsync(cancellationToken).ConfigureAwait(false);
                stats = body is null ? null : ComfyText.ServerStats(body);
                serverError = error;
                if (stats is not null)
                {
                    (queue, queueError) = await client.QueueAsync(cancellationToken).ConfigureAwait(false);
                }

                return true;
            }).ConfigureAwait(false);
        }

        ComfyDoctorTry? tried = null;
        string? picture = null;
        if (tryRun)
        {
            (tried, picture) = await ComfyDoctorTryAsync(effective, client, stats is not null, workflows, offeredNames, cancellationToken).ConfigureAwait(false);
        }

        Dictionary<string, IReadOnlyList<string>>? findings = null;
        var partial = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (client is not null && stats is not null)
        {
            findings = new(StringComparer.OrdinalIgnoreCase);
            var info = new Dictionary<string, ComfyNodeInfo?>(StringComparer.Ordinal);
            var graphs = workflows.Select(w => (Workflow: w, Graph: GraphOf(w))).ToList();
            var classes = graphs.Where(p => p.Graph is not null).SelectMany(p => ComfyCheck.Classes(p.Graph!)).Distinct(StringComparer.Ordinal).ToList();
            await _transcript.WithSpinnerAsync(ComfyText.DoctorChecking, () => ComfyServerCheck.ReadClassesAsync(client, classes, info, cancellationToken)).ConfigureAwait(false);
            foreach (var (workflow, graph) in graphs)
            {
                // A workflow only part of whose classes were read isn't marked ✓: its findings would read clean for what went unread.
                if (graph is null || !ComfyCheck.Classes(graph).All(info.ContainsKey))
                {
                    partial.Add(workflow.Name);
                    continue;
                }

                findings[workflow.Name] = ComfyCheck.Findings(graph, info);
            }
        }

        string outputFolder = Path.Combine(_images.Root, AppSettingsData.ComfyFolderName);
        (int Count, long Bytes)? pictures = null;
        if (_images.Resolve(AppSettingsData.ComfyFolderName, forWrite: false, out string full) == FileOutcome.Ok)
        {
            outputFolder = full;
            pictures = await Task.Run(() => ComfyDoctor.CountPictures(full, cancellationToken), cancellationToken).ConfigureAwait(false);
        }

        var facts = new ComfyDoctorFacts(url?.ToString().TrimEnd('/'), stats, serverError, queue, queueError, effective.ComfyTools, workflows, problems, offeredNames, stale,
            _comfy.Catalog.Roots, outputFolder, pictures?.Count, pictures?.Bytes ?? 0, findings, partial, tried);
        return (facts, picture);
    }

    /// <summary>
    /// <c>--try</c>'s run: the first offered text → image workflow (a blank gray input makes a poor test), else the first offered, else the
    /// first installed; small, seed 1. Its picture kept in the manager's test folder (<see cref="SettingsMenu.ComfyTestFolder"/>), told to
    /// <see cref="SettingsMenu.PictureMade"/> so a private conversation asks about it. Not run without a URL, an answer, or a workflow.
    /// </summary>
    private async Task<(ComfyDoctorTry Tried, string? Picture)> ComfyDoctorTryAsync(AppSettingsData effective, ComfyClient? client, bool answered,
        IReadOnlyList<ComfyWorkflow> workflows, IReadOnlyList<string> offeredNames, CancellationToken cancellationToken)
    {
        var offered = ComfyWorkflowCatalog.Offered(workflows, offeredNames);
        var workflow = offered.FirstOrDefault(w => w.TakesPrompt && !w.TakesImage) ?? offered.FirstOrDefault() ?? workflows.FirstOrDefault();
        if (workflow is null)
        {
            return (new ComfyDoctorTry("", 0, 0, 0, NotRun: ComfyText.DoctorNoWorkflowToTry), null);
        }

        var (width, height, steps) = ComfyTestRun.Small(workflow);
        if (client is null)
        {
            return (new ComfyDoctorTry(workflow.Name, width, height, steps, NotRun: ComfyText.DoctorNoUrl), null);
        }

        if (!answered)
        {
            return (new ComfyDoctorTry(workflow.Name, width, height, steps, NotRun: ComfyTryNoAnswer), null);
        }

        var timeout = TimeSpan.FromSeconds(Math.Clamp(effective.ComfyTimeoutSeconds, AppSettingsData.MinComfyTimeoutSeconds, AppSettingsData.MaxComfyTimeoutSeconds));
        var clock = Stopwatch.StartNew();
        var run = await _transcript.WithSpinnerAsync(SettingsMenu.ComfyTestingLabel(workflow.Name), () =>
            ComfyTestRun.RunAsync(client, workflow, ComfyTestRun.Prompt, small: true, _ => { var (bytes, extension) = ComfyTestRun.BlankPicture(); return (bytes, extension, null); },
                timeout, cancellationToken)).ConfigureAwait(false);
        double seconds = clock.Elapsed.TotalSeconds;
        DiagnosticLog.Info(ComfyWorkflowFile.Category, ComfyText.LogTested(workflow.Name, run.Error ?? "ok"));
        if (!run.Ok)
        {
            return (new ComfyDoctorTry(workflow.Name, width, height, steps, seconds, Error: run.Error), null);
        }

        foreach (var image in run.Images)
        {
            if (ComfyTestRun.PictureExtension(image.Bytes) is not { } extension)
            {
                continue;
            }

            try
            {
                string path = ComfyTestRun.Keep(_menu.ComfyTestFolder, workflow.Name, image.Bytes, extension, _menu.PictureMade);
                return (new ComfyDoctorTry(workflow.Name, width, height, steps, seconds, Path: path), path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (new ComfyDoctorTry(workflow.Name, width, height, steps, seconds, Error: SettingsMenu.ComfyTestPictureError(_menu.ComfyTestFolder, ex.Message)), null);
            }
        }

        return (new ComfyDoctorTry(workflow.Name, width, height, steps, seconds,
            Error: SettingsMenu.ComfyTestNoPictureNotice(workflow.Name, seconds, run.Images.Select(i => i.FileName).ToList())), null);
    }

    /// <summary>
    /// The try's picture above the report, as <c>ShowPictures</c>' single picture (the window box; the page alone when the terminal can't draw
    /// it), registered outside the sandbox: the kept file is in the temp test folder, so a double-click finds it by its full path.
    /// </summary>
    private void ShowComfyTryPicture(string path)
    {
        if (ImageFile.Load(path, out _) is not { } image)
        {
            return;
        }

        var box = WindowBox();
        if (ImageThumbnail.Read(image, box.Columns, box.MaxRows) is { } drawn)
        {
            _transcript.Picture(drawn, RegisterPicture(image, sandbox: false));
        }
        else
        {
            WebOnlyPictures([image], sandbox: false);
        }
    }

    /// <summary>A workflow's graph as an object (comments and trailing commas allowed, as the catalog reads it), or null.</summary>
    private static JsonObject? GraphOf(ComfyWorkflow workflow)
    {
        try
        {
            return JsonNode.Parse(workflow.GraphJson, documentOptions: ComfyWorkflow.Tolerant) as JsonObject;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or ArgumentException)
        {
            return null;
        }
    }
}

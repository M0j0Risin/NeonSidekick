using NeonSidekick.Files;

namespace NeonSidekick.Shell;

/// <summary>
/// The <i>Shell › Isolation</i> page's status (2026-12-01, the user's pick: the status under on/off, a <b>p purge</b> button on the title row): the
/// status read once when the page opens (off the screen's thread, by the caller), the container's size walked in the background, the footer's
/// lines read at each draw, so "measuring…" turns into the size when the walk lands. On a Mac (<see cref="Status"/> null) Seatbelt's line.
/// </summary>
public sealed class ShellIsolationView
{
    private readonly bool _isolationOn;
    private readonly IsolationNetwork _network;
    private readonly bool _commandsRun;
    private string? _size;

    /// <param name="status">The status read (null on a Mac).</param>
    /// <param name="isolationOn">Whether isolation is on (the purge button shows while it is off).</param>
    /// <param name="network">The network mode in force.</param>
    /// <param name="measure">The container folder's bytes (<see cref="ShellContainer.FolderBytes"/>), run in the background; null measures nothing.</param>
    /// <param name="commandsRun">Whether <i>Shell policy</i> lets commands run (2026-12-04): the no-container line's try hint shows only then.</param>
    public ShellIsolationView(ShellIsolationStatus? status, bool isolationOn, IsolationNetwork network, Func<string?, long>? measure = null, bool commandsRun = true)
    {
        Status = status;
        _isolationOn = isolationOn;
        _network = network;
        _commandsRun = commandsRun;
        if (status?.ContainerFolder is { } folder && measure is not null)
        {
            Measured = Task.Run(() => Volatile.Write(ref _size, FileText.Size(measure(folder))));   // the mode in use's alone; the purge's question sums both (2026-12-24)
        }
        else if (status?.ContainerName is not null)
        {
            _size = "";
        }
    }

    /// <summary>The status read; null on a Mac.</summary>
    public ShellIsolationStatus? Status { get; }

    /// <summary>The size walk; completed at once when nothing is walked.</summary>
    public Task Measured { get; } = Task.CompletedTask;

    /// <summary>The size once walked (<c>238 KB</c>), else null.</summary>
    public string? Size => Volatile.Read(ref _size) is { Length: > 0 } size ? size : null;

    /// <summary>
    /// Whether the page offers its purge (the button, <c>p</c>): a container to purge, and since 2026-12-03 (the user's pick) only while isolation
    /// is off, the doctor's 🗑️ line's rule; since 2026-12-04 (the user's pick: a purge another copy blocks isn't offered) only while no other copy
    /// holds it, so the button and its hint are hidden then. <c>/shell isolation purge</c> typed still works either way, or says why it can't.
    /// </summary>
    public bool CanPurge => Status is { AnyContainer: true, HeldElsewhere: false } && !_isolationOn;   // either container (2026-12-24)

    /// <summary>
    /// The footer's lines now: the status block, then the network mode. The doctor's 🗑️ purge line is left out (2026-12-03): the page has its own
    /// purge button, and a second one that can't be clicked would mislead.
    /// </summary>
    public IReadOnlyList<string> Lines()
    {
        var lines = ShellDoctor.StatusLines(Status, Size, _isolationOn, commandsRun: _commandsRun).Where(line => !line.IsBlank)
            .Select(line => line.Plain.StartsWith(ShellText.ReportMargin, StringComparison.Ordinal) ? line.Plain[ShellText.ReportMargin.Length..] : line.Plain)
            .Where(line => !line.EndsWith(ShellText.PurgeLineText, StringComparison.Ordinal))
            .ToList();
        lines.Add(TextCellsPad(ShellText.NetworkLabel) + IsolationNetworks.Shown(_network));   // its glyph first (2026-12-04)
        return lines;
    }

    private static string TextCellsPad(string label) => UI.TextCells.Cell(label, ShellDoctor.StatusCells);
}

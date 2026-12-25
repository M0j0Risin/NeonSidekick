using NeonSidekick.UI;

namespace NeonSidekick.Shell;

/// <summary>
/// What <c>/shell check</c> was handed (2026-12-01, the user's pick: a dry run through the police, the policy and isolation): the line and the
/// <c>--shell</c> given, the police's verdict (null for none; <see cref="PoliceOn"/> false when they are off), the policy's preview, and
/// isolation's: on or off, the folder's reason (<see cref="ShellContainment.FolderReason"/>' word), why it can't be had here, and the shell
/// program's verdict. Gathered by the screen and headless; <see cref="ShellCheck.Build"/> is pure over it. Since 2026-12-04
/// <paramref name="PoliceOff"/>: the switchable jurisdictions not in force while the police is on (null: none), so a pass names them. Since
/// 2026-12-24 <paramref name="Unpassable"/>: why the line can't be passed to its shell at all (<see cref="ShellCommandLine.Refusal"/>), null when it can. Since
/// 2026-12-25 (the review's #4) <paramref name="NetworkRefusal"/>: why <c>hosts</c> would refuse the start, its list unreadable or its firewall rules not in force.
/// </summary>
public sealed record ShellCheckFacts(
    string Line,
    string? ShellGiven,
    bool PoliceOn,
    ShellPoliceRefusal? Policed,
    CommandPreview Policy,
    bool IsolationOn,
    string? FolderReason = null,
    string? Unavailable = null,
    string? Program = null,
    ShellProgramVerdict? ProgramVerdict = null,
    string? LineRefusal = null,
    IReadOnlyList<PoliceJurisdiction>? PoliceOff = null,
    string? Unpassable = null,
    string? NetworkRefusal = null);

/// <summary>
/// <c>/shell check [--shell &lt;s&gt;] &lt;line&gt;</c> (2026-12-01, the user's pick): the checks in the order a real command meets them, the line
/// itself when its shell can't take it whole (2026-12-24, the review's #7: the check said such a line would run), the police, the policy (<see cref="CommandGate.Preview"/>), then isolation at the start, each
/// line only when reached; the outcome at the heading's right edge. Nothing runs, is saved, recorded or counted here. Pure.
/// </summary>
public static class ShellCheck
{
    /// <summary>The labels' column.</summary>
    internal static readonly int LabelCells = new[] { ShellText.CheckLineLabel, ShellText.CheckPoliceLabel, ShellText.CheckPolicyLabel, ShellText.CheckIsolationLabel }.Max(TextCells.Width);

    /// <summary>The outcome word of a check's lines: refused when any is ✗, else would ask when any is ?, else would run.</summary>
    public static string Outcome(IReadOnlyList<ShellMark> marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        return marks.Contains(ShellMark.Bad) ? ShellText.OutcomeRefused : marks.Contains(ShellMark.Ask) ? ShellText.OutcomeAsks : ShellText.OutcomeRuns;
    }

    /// <summary>The report for <paramref name="facts"/>.</summary>
    public static ShellReport Build(ShellCheckFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var lines = new List<ShellReportLine>();
        var marks = new List<ShellMark>();
        void Add(ShellMark mark, string label, string detail, bool dim = false)
        {
            marks.Add(mark);
            var parts = detail.Split('\n');
            lines.Add(ShellText.CheckLine(mark, label, LabelCells, parts[0], dim));
            foreach (string under in parts.Skip(1))
            {
                lines.Add(ShellText.UnderLine(LabelCells, under, mark == ShellMark.Bad));
            }
        }

        // A line its shell can't take whole is refused before anything judges it, and nothing after it is reached. Then the police. With the police off nothing of theirs refuses (the database and trusted files
        // tripwires are theirs too); with it on, a pass names the jurisdictions switched off (2026-12-04).
        if (facts.Unpassable is { } unpassable)
        {
            Add(ShellMark.Bad, ShellText.CheckLineLabel, StripError(unpassable));
        }
        else if (facts.Policed is { } policed)
        {
            Add(ShellMark.Bad, ShellText.CheckPoliceLabel, policed.Shown ?? StripError(policed.ModelText));
        }
        else if (!facts.PoliceOn)
        {
            Add(ShellMark.Skip, ShellText.CheckPoliceLabel, ShellText.CheckPoliceOff, dim: true);
        }
        else
        {
            var off = facts.PoliceOff ?? [];
            Add(ShellMark.Good, ShellText.CheckPoliceLabel, ShellText.CheckPoliceOkFor(!off.Contains(PoliceJurisdiction.Strings), off));
        }

        if (!marks.Contains(ShellMark.Bad))
        {
            switch (facts.Policy.Kind)
            {
                case CommandPreviewKind.Off:
                    Add(ShellMark.Bad, ShellText.CheckPolicyLabel, ShellText.CheckPolicyOff);
                    break;
                case CommandPreviewKind.Yolo:
                    Add(ShellMark.Good, ShellText.CheckPolicyLabel, ShellText.CheckPolicyYolo);
                    break;
                case CommandPreviewKind.Allowed:
                    Add(ShellMark.Good, ShellText.CheckPolicyLabel, ShellText.CheckPolicyAllowed);
                    break;
                case CommandPreviewKind.Asks:
                    Add(ShellMark.Ask, ShellText.CheckPolicyLabel, ShellText.CheckPolicyAsks(facts.Policy.FirstRefused ?? facts.Line));
                    break;
                default:
                    Add(ShellMark.Bad, ShellText.CheckPolicyLabel, ShellText.CheckPolicyHeadless(facts.Policy.FirstRefused ?? facts.Line));
                    break;
            }
        }

        // Isolation at the start, reached only when the policy lets the line through (an ask counts: a yes starts it).
        if (!marks.Contains(ShellMark.Bad) && facts.IsolationOn)
        {
            if (facts.Unavailable is { } why)
            {
                Add(ShellMark.Bad, ShellText.CheckIsolationLabel, ShellText.CheckIsolationUnavailable(why));
            }
            else if (facts.FolderReason is { } reason)
            {
                Add(ShellMark.Bad, ShellText.CheckIsolationLabel, ShellText.CheckFolderRefused(reason));
            }
            else if (facts.NetworkRefusal is { } network)
            {
                Add(ShellMark.Bad, ShellText.CheckIsolationLabel, network);   // ahead of the program, as a start meets them
            }
            else if (facts.ProgramVerdict is { Mark: ShellMark.Bad } refused)
            {
                Add(ShellMark.Bad, ShellText.CheckIsolationLabel, ShellText.CheckProgramRefused(facts.Program ?? "", refused.Note)
                    + (refused.Under is { } under ? "\n" + under : ""));
            }
            else if (facts.LineRefusal is { } line)
            {
                // The line itself, after the program (2026-12-02): a URL or file handed to the Windows shell.
                Add(ShellMark.Bad, ShellText.CheckIsolationLabel, line == ShellText.IsolationShellOpen ? ShellText.CheckShellOpen : StripError(line));
            }
            else
            {
                Add(ShellMark.Good, ShellText.CheckIsolationLabel, ShellText.CheckIsolationOk(facts.Program ?? ""));
            }
        }

        string outcome = Outcome(marks);
        string tail = facts.ShellGiven is { Length: > 0 } shell ? "  --shell " + shell : "";
        return new ShellReport(
            TranscriptHeadings.At(ShellText.CheckTitle, facts.Line, outcome, tail, keepRight: true),
            ShellText.PlainHeading(ShellText.CheckHeading, facts.Line + tail, outcome),
            lines);
    }

    /// <summary>A model-facing refusal's leading <c>Error: </c> dropped, for a line the user reads.</summary>
    internal static string StripError(string text) => text.StartsWith("Error: ", StringComparison.Ordinal) ? text["Error: ".Length..] : text;
}

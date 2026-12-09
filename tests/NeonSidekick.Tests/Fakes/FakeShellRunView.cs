using NeonSidekick.Llm.Tools;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// A view that records what it was shown (2026-12-06, Item #9; shared since 2026-12-07, when <c>process wait</c> streamed too): the lines in
/// order, how often it ended, and whether a line came after the end.
/// </summary>
public sealed class FakeShellRunView : IShellRunView
{
    public List<string> Lines { get; } = [];

    public int Ended { get; private set; }

    public bool LinesAfterEnd { get; private set; }

    void IShellRunView.Lines(IReadOnlyList<OutputLine> lines)
    {
        LinesAfterEnd |= Ended > 0 && lines.Count > 0;
        Lines.AddRange(lines.Select(l => l.Text));
    }

    void IShellRunView.Ended(int unfinished)
    {
        Ended++;
        Unfinished += unfinished;
    }

    /// <summary>The unfinished lines the last draws showed, as each end reported them (2026-12-08, review #13), summed.</summary>
    public int Unfinished { get; private set; }

    /// <summary>The lines the views were told were dropped before they were shown (2026-12-08, review fix #32), summed.</summary>
    public long Gaps { get; private set; }

    void IShellRunView.Gap(long lines) => Gaps += lines;
}

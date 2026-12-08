using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.Tests;

/// <summary>A command's output block in the slot (2026-12-06, Item #9): the tail it draws, the summary it folds to, its lines as /cmd draws them.</summary>
public sealed class ShellOutputBlockTests
{
    private static List<string> Rows(IRenderable renderable, int width = 80) =>
        [.. ScreenPane.RenderLines(renderable, AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(TextWriter.Null) }), width)
            .Select(line => string.Concat(line.Select(s => s.Text)).TrimEnd())];

    [Fact]
    public void Streaming_DrawsTheHeaderAndTheTail_EndedFoldsToTheGivenSummary()
    {
        var lines = Enumerable.Range(1, 12).Select(i => ("line " + i, i == 12)).ToList();
        var block = new ShellOutputBlock("  ▾ ⌸ cmd · 3 s: x", lines, null, expanded => expanded ? "open" : "folded", ended: false);
        Assert.True(block.Streaming);
        var tail = Rows(block.LiveView());
        Assert.Equal(1 + ThinkingBlock.LiveTailRows, tail.Count);
        Assert.Equal("  ▾ ⌸ cmd · 3 s: x", tail[0]);
        Assert.EndsWith("line 12", tail[^1]);
        Assert.Equal(13, Rows(block).Count);   // the whole body when it commits

        var ended = new ShellOutputBlock("h", lines, "(cut)", expanded => expanded ? "open" : "folded", ended: true);
        Assert.False(ended.Streaming);
        Assert.Equal("folded", ended.Summary(false));
        Assert.Equal("open", ended.Summary(true));
        Assert.EndsWith("(cut)", Rows(ended)[^1]);
    }

    /// <summary>
    /// The cut row and the gap row are among the tail's rows, never on top of them (2026-12-08, review fixes #17 and #32): the live view stays the
    /// header and <see cref="ThinkingBlock.LiveTailRows"/> rows, the gap dim under the header, the cut last.
    /// </summary>
    [Fact]
    public void TheCutAndTheGap_TakeTailRows_NotRowsOfTheirOwn()
    {
        var lines = Enumerable.Range(1, 12).Select(i => ("line " + i, false)).ToList();
        var cut = new ShellOutputBlock("h", lines, "(cut)", _ => "", ended: false);
        var tail = Rows(cut.LiveView());
        Assert.Equal(1 + ThinkingBlock.LiveTailRows, tail.Count);
        Assert.EndsWith("(cut)", tail[^1]);
        Assert.EndsWith("line 12", tail[^2]);

        var gapped = new ShellOutputBlock("h", lines, "(cut)", _ => "", ended: false, gap: "(3 earlier lines not shown)");
        tail = Rows(gapped.LiveView());
        Assert.Equal(1 + ThinkingBlock.LiveTailRows, tail.Count);
        Assert.EndsWith("(3 earlier lines not shown)", tail[1]);
        Assert.EndsWith("(cut)", tail[^1]);
        Assert.Equal(1 + 1 + 12 + 1, Rows(gapped).Count);   // committed whole: the header, the gap, every line, the cut
    }

    /// <summary>The renderer hands a frozen snapshot (2026-12-07, review #3): a block over an immutable list draws as one over a list.</summary>
    [Fact]
    public void AnImmutableList_DrawsTheSameLiveView_AsAList()
    {
        var lines = Enumerable.Range(1, 12).Select(i => ("line " + i, false)).ToList();
        var listed = new ShellOutputBlock("h", lines, null, _ => "", ended: false);
        var frozen = new ShellOutputBlock("h", System.Collections.Immutable.ImmutableList.CreateRange(lines), null, _ => "", ended: false);

        Assert.Equal(Rows(listed.LiveView()), Rows(frozen.LiveView()));
        Assert.Equal(Rows(listed), Rows(frozen));
    }

    [Fact]
    public void ALine_IsCleanedAsCmdDrawsIt_ABlankKeepsItsRow()
    {
        var block = new ShellOutputBlock("h", [("a\tb\u001b", false), ("", false), ("err", true)], null, _ => "", ended: true);
        var rows = Rows(block);
        Assert.Equal(4, rows.Count);
        Assert.Equal(TranscriptRenderer.ToolAnswerIndent + "a    b", rows[1]);
        Assert.Contains(Theme.Warn.ToMarkup(), TranscriptRenderer.ShellOutputMarkup("err", isError: true));
    }
}

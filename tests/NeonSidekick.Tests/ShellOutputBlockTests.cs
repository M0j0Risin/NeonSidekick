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

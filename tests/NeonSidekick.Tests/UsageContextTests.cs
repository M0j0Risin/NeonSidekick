using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using Spectre.Console;
using NeonSidekick.UI;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The <c>/usage</c> Context tab's words and layout (2026-11-01, feature idea #1): the estimate as the headline with the server's count under
/// it, the rows adding up to it, the tool groups largest first with what turning one off saves, no bar or share without a window, the
/// history worked out from the server's count while a reply runs, the Claude Code line, and the plain lines. Since 2026-11-02 (the review): schemas
/// as sent, the reference line's three cases, the last request's breakdown mid-reply, the prompt in a group's share, the bar's edges and shades, the
/// label cap. Since 2026-11-27 (plan G): the meter with the headline at its right, the legend, row bars, every row one line, the stops.
/// </summary>
public class UsageContextTests
{
    internal static readonly ContextLength Window = new(32_768, ContextLengthProbe.MaxModelLenSource);

    internal static ConversationCompactor.TokenEstimate History(long text = 8_000, long results = 4_000, long thinking = 0, long pictures = 0) =>
        new(text, 0, results, 0, thinking, pictures);

    /// <summary>The shared facts (2026-11-27: <see cref="UsageTextTests"/> builds the merged tab on them too).</summary>
    internal static ContextFacts Facts(ContextLength? window = null, long counted = 2_950, ConversationCompactor.TokenEstimate? history = null, bool preserve = false, bool running = false) =>
        new(window,
            counted,
            [("Persona", 100), ("Rules", 400), ("Memory", 0), ("Project", 200)],
            [new ContextToolGroup("Shell", 3, 500, Switch: SettingsField.FileTools), new ContextToolGroup("Databases", 6, 1_200, Switch: SettingsField.SqlTools), new ContextToolGroup("Clock", 1, 50, Switch: null)],
            null,
            running ? null : history ?? History(),
            running ? 0 : 18,
            preserve);

    /// <summary>A row's share of <see cref="Window"/> as its note starts (2026-11-28).</summary>
    private static string Share(long tokens) => UsageText.GroupShare(UsageText.Percent(tokens, Window)!.Value);

    [Fact]
    public void TheRows_AddUpToTheHeadline_NothingCountedTwice()
    {
        var facts = Facts(Window, history: History(thinking: 400, pictures: 1), preserve: true);
        var estimate = facts.History!.Value;

        Assert.Equal(700, facts.PromptTokens);
        Assert.Equal(1_750, facts.ToolTokens);
        Assert.Equal(estimate.HistoryTokens + estimate.PictureTokenCount + estimate.ThinkingTokens, estimate.Total);
        Assert.Equal(700 + 1_750 + estimate.Total, facts.Estimate);
        Assert.Equal(facts.Estimate, UsageText.BarPieces(facts).Sum(p => p.Tokens));
    }

    [Fact]
    public void TheRows_PromptPartsAndGroupsLargestFirst_WithEachGroupsShare()
    {
        var rows = UsageText.ContextRows(Facts(Window));

        Assert.Equal(
            [UsageText.PromptLabel, UsageText.ToolsLabel, "Databases", "Shell", "Clock", UsageText.HistoryLabel, UsageText.ThinkingLabel, UsageText.FreeLabel],
            rows.Select(r => r.Label));
        // Every row's note starts with its share (2026-11-28, Item #2 of the /usage cleanup); the parts largest first, the empty Memory left out.
        Assert.Equal(Share(700) + " · Rules 400 · Project 200 · Persona 100", rows[0].Note);
        Assert.Equal(Share(1_750) + " · " + UsageText.ToolsNote(10, 3), rows[1].Note);
        Assert.Equal("10 tools in 3 groups", UsageText.ToolsNote(10, 3));
        Assert.Equal(UsageText.GroupShare(4), rows[2].Note);   // 1,200 of 32,768
        Assert.Equal(UsageText.GroupShare(0), rows[4].Note);   // every group shows its share (2026-11-27), the clock's a sliver
        Assert.Equal("<1%", UsageText.GroupShare(0));
        Assert.Equal(1_200, rows[2].Tokens);
        Assert.True(rows[2].Sub && !rows[1].Sub);
        Assert.Equal(Share(rows[5].Tokens) + " · 18 turns · tool results 1.0k", rows[5].Note);
        Assert.Equal(UsageText.ThinkingNotSent, rows[6].Note);   // no share at 0 tokens
        Assert.Equal("0", rows[6].Value);
    }

    [Fact]
    public void TheHeadline_IsTheEstimate_TheServersCountBeneath()
    {
        var facts = Facts(Window);

        Assert.Equal($"~{facts.Estimate:N0} of 32,768 · {UsageText.PercentText(UsageText.Percent(facts.Estimate, Window)!.Value)}", UsageText.ContextHeadline(facts));
        Assert.Equal(UsageText.ServerCounted(2_950), UsageText.ContextReference(facts));
        Assert.Equal(UsageText.NothingSentYet, UsageText.ContextReference(Facts(Window, counted: 0)));
        // Free is marked an estimate (2026-11-02, review P1-3: the pin moved from the bare number).
        Assert.Equal((UsageText.FreeLabel, UsageText.EstimateMark + UsageText.CompactNumber(32_768 - facts.Estimate)), (UsageText.ContextRows(facts)[^1].Label, UsageText.ContextRows(facts)[^1].Value));
    }

    /// <summary>
    /// The KV precision led the headline from 2026-12-04; since 2026-12-05 (the user's pick) it is on the model line, so the headline is the
    /// count alone either way.
    /// </summary>
    [Fact]
    public void TheHeadline_NoLongerLeadsWithTheKvPrecision()
    {
        var facts = Facts(Window);
        string plain = UsageText.ContextHeadline(facts);

        Assert.Equal(plain, UsageText.ContextHeadline(facts with { KvCache = "8-bit" }));
        Assert.Equal(plain, UsageText.ContextHeadline(facts with { KvCache = null }));
        Assert.DoesNotContain("bit", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutAWindow_NoShareNoMeterNoFree()
    {
        var facts = Facts();
        var rows = UsageText.ContextRows(facts);

        Assert.EndsWith("tokens; window unknown", UsageText.ContextHeadline(facts), StringComparison.Ordinal);
        Assert.DoesNotContain(rows, r => r.Label is UsageText.FreeLabel or UsageText.OverLabel);
        Assert.All(rows.Where(r => r.Sub), r => Assert.Equal("", r.Note));   // no share without a window

        using var console = new TestConsole();
        console.Profile.Width = 100;
        console.Write(UsageText.ContextTab(facts, 100));
        string output = console.Output;
        Assert.DoesNotContain(UsageText.MeterFull + "" + UsageText.MeterFull, output, StringComparison.Ordinal);   // the legend's marks, no meter
        Assert.DoesNotContain(UsageText.MeterEmpty, output);
        Assert.Equal(UsageText.ContextHeadline(facts), output.Split('\n')[0].Trim());   // the headline alone on the first line
        Assert.Contains(UsageText.RowBarFull, output);   // the row bars scale to the largest row, not the window
    }

    [Fact]
    public void TheTab_DrawsTheMeterAcrossTheWidth_TheHeadlineAtItsRight_AndTheRows()
    {
        var facts = Facts(Window);
        using var console = new TestConsole();
        console.Profile.Width = 80;
        console.Write(UsageText.ContextTab(facts, 80));
        string output = console.Output;
        var lines = output.Split('\n');

        string meter = lines[0].TrimEnd();
        Assert.StartsWith(new string(' ', SystemPromptSummary.BodyIndent) + UsageText.MeterFull, meter, StringComparison.Ordinal);
        Assert.EndsWith(new string(' ', UsageText.MeterGap) + UsageText.ContextHeadline(facts), meter, StringComparison.Ordinal);
        Assert.Equal(80, NeonSidekick.UI.TextCells.Width(meter));   // the indent taken off once (2026-11-27, the last-3 review's #11)
        Assert.Contains(UsageText.MeterEmpty, meter);
        Assert.Contains(UsageText.LegendFree, lines[1], StringComparison.Ordinal);
        Assert.Equal(UsageText.ContextReference(facts), lines[2].Trim());
        Assert.Equal("", lines[3].Trim());   // a blank line, then the rows (no headings since 2026-12-07, the user's ask)
        Assert.StartsWith("  " + UsageText.PromptLabel, lines[4], StringComparison.Ordinal);
        Assert.DoesNotContain(lines, l => l.Trim().Length > 0 && l.Trim().All(c => c == ScreenPane.RuleGlyph));
        Assert.Contains("Databases", output, StringComparison.Ordinal);
        Assert.Contains(UsageText.GroupShare(4), output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A line too narrow for <see cref="UsageText.MeterMinCells"/> beside the headline (2026-11-27, the last-3 review's #30): the headline
    /// alone, cut to the line, still one line.
    /// </summary>
    [Fact]
    public void ANarrowTab_DrawsTheHeadlineAlone_CutToTheLine()
    {
        var facts = Facts(Window);
        string headline = UsageText.ContextHeadline(facts);
        int width = SystemPromptSummary.BodyIndent + UsageText.MeterGap + NeonSidekick.UI.TextCells.Width(headline) + UsageText.MeterMinCells - 1;
        using var console = new TestConsole();
        console.Profile.Width = width;
        console.Write(new ContextMeter(UsageText.BarPieces(facts), Window.Tokens, headline, SystemPromptSummary.BodyIndent));
        string line = console.Output.Split('\n')[0].TrimEnd();
        Assert.Equal(new string(' ', SystemPromptSummary.BodyIndent) + headline, line);
        Assert.DoesNotContain(UsageText.MeterFull, line);

        using var tiny = new TestConsole();
        tiny.Profile.Width = 12;
        tiny.Write(new ContextMeter(UsageText.BarPieces(facts), Window.Tokens, headline, SystemPromptSummary.BodyIndent));
        string cut = tiny.Output.Split('\n')[0].TrimEnd();
        Assert.True(NeonSidekick.UI.TextCells.Width(cut) <= 12, cut);
        Assert.Single(tiny.Output.TrimEnd('\n').Split('\n'));
    }

    [Fact]
    public void TheBar_EachPieceItsShare_AtLeastOneCell_PastTheWindowFull()
    {
        (ContextPiece, long)[] pieces = [(ContextPiece.Prompt, 1), (ContextPiece.Tools, 500), (ContextPiece.History, 0), (ContextPiece.Pictures, 250)];
        Assert.Equal([1, 49, 0, 24], UsageText.BarCells(pieces, 1_000, 100));   // a sliver keeps a cell; the empty piece none; 99 cells, one kept free

        (ContextPiece, long)[] over = [(ContextPiece.Prompt, 600), (ContextPiece.History, 600)];
        Assert.Equal(99, UsageText.BarCells(over, 1_000, 100).Sum());   // the last cell the warning's

        var rows = UsageText.ContextRows(new ContextFacts(new ContextLength(1_000, "configured"), 0, [("Rules", 600)], [], SystemPromptSummary.NoToolsLine(false), History(text: 2_400, results: 0), 2, false));
        Assert.Equal((UsageText.OverLabel, "~200"), (rows[^1].Label, rows[^1].Value));
        Assert.Equal(SystemPromptSummary.NoToolsLine(false), rows[1].Note);
        Assert.Equal("0", rows[1].Value);
    }

    [Fact]
    public void MidReply_TheHistoryIsTheServersCountLessThePromptAndTools()
    {
        var facts = Facts(Window, counted: 20_000, running: true);
        var rows = UsageText.ContextRows(facts);

        var history = Assert.Single(rows, r => r.Label == UsageText.HistoryLabel);
        Assert.Equal(Share(history.Tokens) + " · " + UsageText.HistoryFromCount, history.Note);
        Assert.Equal(20_000 - 700 - 1_750, facts.HistoryTokens);
        Assert.Equal(20_000, facts.Estimate);
        Assert.DoesNotContain(rows, r => r.Label is UsageText.ThinkingLabel or UsageText.PicturesLabel);

        Assert.DoesNotContain(UsageText.ContextRows(Facts(Window, counted: 0, running: true)), r => r.Label == UsageText.HistoryLabel);   // nothing counted yet
    }

    [Fact]
    public void Thinking_WithPreserveOn_IsCountedAndSaidSo()
    {
        var rows = UsageText.ContextRows(Facts(Window, history: History(thinking: 4_000), preserve: true));
        var thinking = Assert.Single(rows, r => r.Label == UsageText.ThinkingLabel);
        Assert.Equal(("~1.0k", Share(1_000) + " · " + UsageText.ThinkingSent), (thinking.Value, thinking.Note));

        var pictures = Assert.Single(UsageText.ContextRows(Facts(Window, history: History(pictures: 2))), r => r.Label == UsageText.PicturesLabel);
        Assert.Equal(("~2.0k", Share(pictures.Tokens) + " · 2 pictures"), (pictures.Value, pictures.Note));

        // The Anthropic and OpenAI APIs take back the turn in flight's alone, whatever the switch says (2026-11-02, the review's P8-4).
        var api = UsageText.ContextRows(Facts(Window, history: History(thinking: 4_000), preserve: true) with { InFlightOnly = true });
        Assert.EndsWith(" · " + UsageText.ThinkingInFlightOnly, Assert.Single(api, r => r.Label == UsageText.ThinkingLabel).Note, StringComparison.Ordinal);
    }

    /// <summary>A schema as the wire sends it (2026-11-02, the review's P3-2/P5-3): an indented literal weighs what its minified form does; no object, the empty one.</summary>
    [Fact]
    public void ASchema_CountsMinified_AndAnUndefinedOne_AsTheEmptyObject()
    {
        var indented = ToolSchema.Parse("""
            {
                "type": "object",
                "properties": {
                    "path": { "type": "string", "description": "The file." }
                }
            }
            """);
        var minified = ToolSchema.Parse("""{"type":"object","properties":{"path":{"type":"string","description":"The file."}}}""");

        Assert.Equal(minified.GetRawText().Length, ConversationCompactor.SchemaChars(indented));
        Assert.Equal(ConversationCompactor.SchemaChars(minified), ConversationCompactor.SchemaChars(indented));
        Assert.Equal(ConversationCompactor.EmptySchema.Length, ConversationCompactor.SchemaChars(default));
        Assert.Equal((4 + 5 + ConversationCompactor.EmptySchema.Length + ConversationCompactor.ToolWrapperChars) / ConversationCompactor.CharsPerToken, ConversationCompactor.ToolTokens(new NoSchemaTool()));
    }

    /// <summary>The reference line (2026-11-02, the review's P3-3/P8-3): a forgotten count is not "nothing sent", and after a connect the count is the previous model's.</summary>
    [Fact]
    public void TheReferenceLine_TellsAForgottenCount_AndThePreviousModelsCount()
    {
        Assert.Equal(UsageText.NothingSentYet, UsageText.ContextReference(Facts(Window, counted: 0)));
        Assert.Equal(UsageText.CountedAgain, UsageText.ContextReference(Facts(Window, counted: 0) with { Sent = true }));
        Assert.Equal(UsageText.PreviousModelCounted(2_950), UsageText.ContextReference(Facts(Window) with { Sent = true, PreviousModel = true }));
    }

    /// <summary>Mid-reply (2026-11-02, the review's P2-1/P8-1): the turn's last request's breakdown, said so; "a reply is running" only for a reply.</summary>
    [Fact]
    public void MidReply_TheLastSentBreakdown_KeepsEveryRow_AndSaysSo()
    {
        var facts = Facts(Window, history: History(thinking: 400, pictures: 1)) with { AsLastSent = true, ReplyRunning = true };
        var rows = UsageText.ContextRows(facts);

        var sent = Assert.Single(rows, r => r.Label == UsageText.HistoryLabel);
        Assert.Equal(Share(sent.Tokens) + " · 18 turns · tool results 1.0k · " + UsageText.HistoryAsSent + "; " + UsageText.ReplyRunningNote, sent.Note);
        Assert.Contains(rows, r => r.Label == UsageText.PicturesLabel);
        Assert.Contains(rows, r => r.Label == UsageText.ThinkingLabel);

        var load = UsageText.ContextRows(facts with { ReplyRunning = false });   // a model load's or a /print's wait
        Assert.EndsWith(" · " + UsageText.HistoryAsSent, Assert.Single(load, r => r.Label == UsageText.HistoryLabel).Note, StringComparison.Ordinal);
    }

    /// <summary>
    /// A group's share is its own tokens (2026-11-28, Item #2 of the /usage cleanup, the user's call): the prompt sentences its switch takes
    /// out counted in it from 2026-11-02 (the review's P2-8) until then, so its figure and share disagreed.
    /// </summary>
    [Fact]
    public void GroupShare_IsItsOwnTokens()
    {
        var facts = new ContextFacts(Window, 0, [("Rules", 400)], [new ContextToolGroup("Shell", 3, 1_000, Switch: SettingsField.FileTools)], null, History(), 1, false);

        Assert.Equal(UsageText.GroupShare(UsageText.Percent(1_000, Window)!.Value), UsageText.ContextRows(facts)[2].Note);   // 1,000 of 32,768
    }

    /// <summary>The bar (2026-11-02, the review's P6-2/P6-3): a large piece leaves the later ones their cell and a free one; past the window, the warning cell.</summary>
    [Fact]
    public void TheBar_ALargePiece_LeavesTheLaterOnesACell_AndPastTheWindow_TheWarningCell()
    {
        (ContextPiece, long)[] crowded = [(ContextPiece.Prompt, 990), (ContextPiece.Tools, 1), (ContextPiece.History, 1)];
        Assert.Equal([7, 1, 1], UsageText.BarCells(crowded, 1_000, 10));   // and one free

        (ContextPiece, long)[] over = [(ContextPiece.Prompt, 2_000), (ContextPiece.Tools, 1)];
        Assert.Equal([8, 1], UsageText.BarCells(over, 1_000, 10));

        (ContextPiece, long)[] full = [(ContextPiece.Prompt, 1_000)];
        Assert.Equal([10], UsageText.BarCells(full, 1_000, 10));   // exactly the window: no free cell to keep
    }

    /// <summary>With no color (2026-11-02, the review's P4-6) each piece draws its own shade, and past the window the warning cell is a <c>!</c>.</summary>
    [Fact]
    public void TheBar_WithNoColor_DrawsAShadeAPiece()
    {
        var facts = Facts(new ContextLength(4_000, "configured"), history: History(text: 4_000, results: 0, thinking: 400));
        string bar = Bar(facts, ColorSystem.NoColors);

        Assert.Contains('█', bar);
        Assert.Contains('▓', bar);
        Assert.Contains('▒', bar);
        Assert.Contains('▚', bar);
        Assert.DoesNotContain('▓', Bar(facts, ColorSystem.TrueColor));

        var over = Facts(new ContextLength(1_000, "configured"));
        Assert.EndsWith("!", Bar(over, ColorSystem.NoColors), StringComparison.Ordinal);
        Assert.Contains('░', Bar(facts, ColorSystem.NoColors));   // free, with no ▱ to tell apart
        Assert.Contains(UsageText.MeterEmpty, Bar(facts, ColorSystem.TrueColor));
    }

    /// <summary>A long group's label ends in an ellipsis at <see cref="UsageText.LabelCap"/> cells (2026-11-02, the review's P2-10); the plain lines keep it whole.</summary>
    [Fact]
    public void ALongGroupLabel_IsCut_AndTheNoteStillShows()
    {
        string name = "MCP: " + new string('x', 40);
        var facts = new ContextFacts(Window, 0, [("Rules", 400)], [new ContextToolGroup(name, 3, 1_200, Switch: SettingsField.FileTools)], null, History(), 1, false);
        using var console = new TestConsole();
        console.Profile.Width = 80;
        console.Profile.Capabilities.Unicode = true;
        console.Write(UsageText.ContextTab(facts, 80));
        string row = console.Output.Split('\n').Single(l => l.Contains("MCP: ", StringComparison.Ordinal));

        Assert.True(row.Contains('…', StringComparison.Ordinal), row);
        Assert.DoesNotContain(name, row, StringComparison.Ordinal);
        Assert.Contains(UsageText.GroupShare(4), row, StringComparison.Ordinal);
        Assert.Contains("  " + name + ": ~1.2k (" + UsageText.GroupShare(4) + ")", UsageText.ContextLines(facts));
    }

    /// <summary>The meter's cells alone: its line's first, up to the headline at its right.</summary>
    private static string Bar(ContextFacts facts, ColorSystem colors)
    {
        using var console = new TestConsole();
        console.Profile.Width = 60;
        console.Profile.Capabilities.ColorSystem = colors;
        console.Write(UsageText.ContextTab(facts, 60));
        string line = console.Output.Split('\n')[0];
        int head = line.IndexOf(UsageText.ContextHeadline(facts), StringComparison.Ordinal);
        return (head > 0 ? line[..head] : line).Trim();
    }

    /// <summary>A tool whose schema is undefined (an MCP server's that sent none).</summary>
    private sealed class NoSchemaTool : AIFunction
    {
        public override string Name => "bare";

        public override string Description => "Bare.";

        public override JsonElement JsonSchema => default;

        protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) => new("done");
    }

    /// <summary>
    /// The Claude Code server (2026-12-11, the user's ask: "nothing to break down" until then): the prompt and the tools as anywhere, History the
    /// last request's count less the two, marked as Claude Code's own, never below 0, and the note under the rows.
    /// </summary>
    [Fact]
    public void TheClaudeCodeServer_IsBrokenDown_TheConversationTheRemainder()
    {
        var group = new ContextToolGroup("Files", 3, 1_500, null);
        var facts = new ContextFacts(Window, 10_000, [("Rules", 2_000)], [group], null, null, 0, false, ClaudeCode: true) { CountMatches = true };
        var lines = UsageText.ContextLines(facts);
        Assert.StartsWith("Context: 10,000 of 32,768 tokens", lines[0], StringComparison.Ordinal);
        Assert.Contains(lines, line => line.StartsWith("prompt: ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("tools: ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("history: ~6.5k", StringComparison.Ordinal) && line.Contains(UsageText.ClaudeCodeHistory, StringComparison.Ordinal));
        Assert.Equal("(" + UsageText.ClaudeCodeContext + ")", lines[^1]);
        Assert.Equal(6_500, facts.HistoryTokens);

        // More prompt and tools than the count: the history is 0, never below.
        Assert.Equal(0, (facts with { LastCounted = 1_000 }).HistoryTokens);

        using var console = new TestConsole();
        console.Profile.Width = 120;
        console.Write(UsageText.ContextTab(facts, 120));
        Assert.Contains(UsageText.ClaudeCodeContext, console.Output, StringComparison.Ordinal);
        Assert.Contains(UsageText.HistoryLabel, console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlainLines_HeadlineReferenceAndARowEach()
    {
        var facts = Facts(Window);
        var lines = UsageText.ContextLines(facts);

        Assert.StartsWith($"Context: ~{facts.Estimate:N0} of 32,768 tokens (", lines[0], StringComparison.Ordinal);
        Assert.EndsWith(ContextLengthProbe.MaxModelLenSource + ")", lines[0], StringComparison.Ordinal);
        Assert.Equal(UsageText.PlainLegend(facts), lines[1]);
        Assert.Equal("(" + UsageText.ServerCounted(2_950) + ")", lines[2]);
        Assert.Equal("prompt: ~700 (" + Share(700) + " · Rules 400 · Project 200 · Persona 100)", lines[3]);
        Assert.Contains("  Databases: ~1.2k (" + UsageText.GroupShare(4) + ")", lines);
        Assert.Contains("thinking: 0 (" + UsageText.ThinkingNotSent + ")", lines);   // one pair, the note's own words since 2026-11-28
        Assert.Equal(3 + UsageText.ContextRows(facts).Count, lines.Count);
    }

    /// <summary>The plain legend (2026-11-27): each piece's word and figure, no marks; pictures only with some, over past the window.</summary>
    [Fact]
    public void ThePlainLegend_NamesEachPiece_WithNoMarks()
    {
        var facts = Facts(Window);
        string legend = UsageText.PlainLegend(facts);

        Assert.DoesNotContain(UsageText.MeterFull, legend);
        Assert.DoesNotContain(UsageText.MeterEmpty, legend);
        foreach (string word in new[] { UsageText.LegendPrompt, UsageText.LegendTools, UsageText.LegendHistory, UsageText.LegendThinking, UsageText.LegendFree })
        {
            Assert.Contains(word + " ", legend, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(UsageText.LegendPictures, legend, StringComparison.Ordinal);
        Assert.Contains(UsageText.LegendPictures + " ", UsageText.PlainLegend(Facts(Window, history: History(pictures: 2))), StringComparison.Ordinal);
        string over = UsageText.PlainLegend(Facts(new ContextLength(1_000, "configured")));
        Assert.Contains(UsageText.LegendOver + " ", over, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.LegendFree, over, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.LegendFree, UsageText.PlainLegend(Facts()));   // no window, no free
    }

    /// <summary>A row bar (2026-11-27): the largest row full, a sliver half a cell, zero empty; thin lines exact to half a cell since 2026-11-28.</summary>
    [Fact]
    public void ARowBar_ScalesToTheLargestRow()
    {
        Assert.Equal(new string(UsageText.RowBarFull, 20), UsageText.RowBar(1_000, 1_000, 20));
        Assert.Equal(UsageText.RowBarHalf.ToString(), UsageText.RowBar(1, 1_000, 20));
        Assert.Equal("", UsageText.RowBar(0, 1_000, 20));
        Assert.Equal(new string(UsageText.RowBarFull, 5), UsageText.RowBar(5_100, 20_000, 20));   // 5.1 cells: five
        Assert.Equal(new string(UsageText.RowBarFull, 5) + UsageText.RowBarHalf, UsageText.RowBar(5_300, 20_000, 20));   // 5.3: five and a half
        foreach (long tokens in new long[] { 1, 5_100, 5_300, 19_999, 20_000, 40_000 })
        {
            Assert.True(TextCells.Width(UsageText.RowBar(tokens, 20_000, UsageText.RowBarCells)) <= UsageText.RowBarCells, tokens.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        // Free is left out of the largest: the History row, the largest of the rest, is full.
        using var console = new TestConsole();
        console.Profile.Width = 120;
        console.Write(UsageText.ContextTab(Facts(Window), 120));
        string history = console.Output.Split('\n').Single(l => l.StartsWith("  " + UsageText.HistoryLabel, StringComparison.Ordinal));
        Assert.Contains(new string(UsageText.RowBarFull, UsageText.RowBarCells), history, StringComparison.Ordinal);
        string free = console.Output.Split('\n').Single(l => l.StartsWith("  " + UsageText.FreeLabel, StringComparison.Ordinal));
        Assert.DoesNotContain(UsageText.RowBarFull, free);
    }

    /// <summary>Below <see cref="UsageText.RowBarMinWidth"/> cells the bar column goes, before any note is cut (2026-11-27).</summary>
    [Fact]
    public void TheBarColumn_GoesBelowItsWidth()
    {
        string Drawn(int width)
        {
            using var console = new TestConsole();
            console.Profile.Width = width;
            console.Write(UsageText.ContextTab(Facts(Window), width));
            return string.Join('\n', console.Output.Split('\n').Skip(4));   // the rows
        }

        Assert.Contains(UsageText.RowBarFull, Drawn(UsageText.RowBarMinWidth));
        Assert.DoesNotContain(UsageText.RowBarFull, Drawn(UsageText.RowBarMinWidth - 1));
    }

    /// <summary>Every row is one line (2026-11-27): a long note is cut with an ellipsis, never wrapped, so a stop's line is its row.</summary>
    [Fact]
    public void EveryRow_IsOneLine_ALongNoteCut()
    {
        var facts = Facts(Window) with { NoToolsNote = null };
        var parts = Enumerable.Range(1, 12).Select(i => ("Part" + i, (long)(100 + i))).ToList();
        var wide = new ContextFacts(Window, 0, parts, facts.Groups, null, History(), 1, false);
        using var console = new TestConsole();
        console.Profile.Width = 70;
        console.Write(UsageText.ContextTab(wide, 70));
        var lines = console.Output.TrimEnd('\n').Split('\n');

        Assert.Equal(4 + UsageText.ContextRows(wide).Count, lines.Length);   // no headings line since 2026-12-07 (the user's ask; one 2026-11-30 to 12-07, two from 2026-11-29)
        Assert.Contains('…', lines[4]);
        Assert.All(lines, l => Assert.True(NeonSidekick.UI.TextCells.Width(l.TrimEnd()) <= 70, l));
    }

    private static List<string> TabLines(ContextFacts facts, int width = 120)
    {
        var layout = UsageText.StatisticsLayout(new TokenTally(), facts, [], Sessions.ModelBests.None, null, width);
        using var console = new TestConsole();
        console.Profile.Width = width;
        console.Write(layout.Content);
        return [.. console.Output.Split('\n').Select(l => l.TrimEnd())];
    }

    /// <summary>
    /// The model line (2026-12-05, the user's picks: the Model section gives way to it): a blank line, then the model, its server and an embedded
    /// model's KV precision, above the meter; neither line with no model, and the stops two lines lower with one.
    /// </summary>
    [Fact]
    public void TheModelLine_LeadsTheTab_WithItsServerAndKv_OnlyWithAModel()
    {
        string indent = new(' ', SystemPromptSummary.BodyIndent);
        var plain = Facts(Window);
        var facts = plain with { ModelId = "qwen3-coder-30b", Server = UsageText.ServerEmbedded, KvCache = "8-bit" };

        var lines = TabLines(facts);
        Assert.Equal("", lines[0]);
        Assert.Equal(indent + "qwen3-coder-30b · embedded · 8-bit", lines[1]);
        Assert.Equal(TabLines(plain), lines.Skip(2));   // the rest as without a model: the meter right under it
        var with = UsageText.StatisticsLayout(new TokenTally(), facts, [], Sessions.ModelBests.None, null, 120);
        var without = UsageText.StatisticsLayout(new TokenTally(), plain, [], Sessions.ModelBests.None, null, 120);
        Assert.Equal(without.Stops.Select(s => s + 2), with.Stops);
        Assert.Equal(without.InitialStop, with.InitialStop);

        // No KV known; a scan's no server word; no model, no line.
        Assert.Equal("qwen3 · embedded", UsageText.ModelLine(facts with { ModelId = "qwen3", KvCache = null }));
        Assert.Equal("qwen3", UsageText.ModelLine(facts with { ModelId = "qwen3", Server = null, KvCache = null }));
        Assert.Null(UsageText.ModelLine(plain));
        Assert.NotEqual("", TabLines(plain)[0]);   // no blank either: the meter leads as ever

        // The plain /usage lines: the model line first, whole; on Claude Code the breakdown too (2026-12-11), its note last.
        Assert.Equal("qwen3-coder-30b · embedded · 8-bit", UsageText.ContextLines(facts)[0]);
        Assert.StartsWith("Context: ", UsageText.ContextLines(facts)[1], StringComparison.Ordinal);
        Assert.StartsWith("Context: ", UsageText.ContextLines(plain)[0], StringComparison.Ordinal);
        var claude = new ContextFacts(Window, 0, [], [], null, null, 0, false, ClaudeCode: true, ModelId: "sonnet", Server: UsageText.ServerClaudeCode);
        Assert.Equal("sonnet · Claude Code", UsageText.ContextLines(claude)[0]);
        Assert.StartsWith("Context: ", UsageText.ContextLines(claude)[1], StringComparison.Ordinal);
        Assert.Equal("(" + UsageText.ClaudeCodeContext + ")", UsageText.ContextLines(claude)[^1]);
        Assert.Equal(["", indent + "sonnet · Claude Code"], TabLines(claude).Take(2));
        Assert.Contains(indent + UsageText.ClaudeCodeContext, TabLines(claude));
    }

    /// <summary>A sleeping embedded model (2027-01-01, the user's ask): the model line says so last, with and without a KV precision or a window.</summary>
    [Fact]
    public void TheModelLine_Asleep_SaysSoLast()
    {
        Assert.Equal("💤 asleep until your next message", UsageText.AsleepNote);
        string indent = new(' ', SystemPromptSummary.BodyIndent);
        var facts = Facts(Window) with { ModelId = "qwen3", Server = UsageText.ServerEmbedded, KvCache = "8-bit", Asleep = true };
        Assert.Equal("qwen3 · embedded · 8-bit · 💤 asleep until your next message", UsageText.ModelLine(facts));
        Assert.Equal(indent + UsageText.ModelLine(facts), TabLines(facts)[1]);
        Assert.Equal(TabLines(facts with { Asleep = false }).Skip(2), TabLines(facts).Skip(2));   // the meter and the rows as awake

        var bare = Facts(null) with { ModelId = "qwen3", Server = UsageText.ServerEmbedded, Asleep = true };
        Assert.Equal("qwen3 · embedded · 💤 asleep until your next message", UsageText.ModelLine(bare));
        Assert.Equal(indent + UsageText.ModelLine(bare), TabLines(bare)[1]);
        Assert.Equal(UsageText.ModelLine(bare), UsageText.ContextLines(bare)[0]);
    }

    /// <summary>A long id is cut in the middle so its size and quant suffix stay, and the whole dim tail with it (review #7, pass 17).</summary>
    [Fact]
    public void TheModelLine_CutsALongIdInTheMiddle_KeepingTheTail()
    {
        string id = new string('m', 48) + "-30b-Q4_K_M";
        var facts = Facts(Window) with { ModelId = id, Server = UsageText.ServerEmbedded, KvCache = "8-bit" };
        string line = TabLines(facts, 40)[1];
        Assert.True(TextCells.Width(line) <= 40, line);
        Assert.Contains('…', line);
        Assert.EndsWith("Q4_K_M · embedded · 8-bit", line, StringComparison.Ordinal);
        Assert.Equal(id + " · embedded · 8-bit", UsageText.ContextLines(facts)[0]);   // the plain lines have no width: whole
    }

    /// <summary>The server words (2026-12-05): one per kind of server; a scan has none. Pinned.</summary>
    [Fact]
    public void TheModelLine_ServerWords_ArePinned()
    {
        Assert.Equal("embedded", UsageText.ServerWord(NeonSidekick.Advisors.AdvisorServer.Embedded));
        Assert.Equal("endpoint", UsageText.ServerWord(NeonSidekick.Advisors.AdvisorServer.Http));
        Assert.Equal("Docker", UsageText.ServerWord(NeonSidekick.Advisors.AdvisorServer.Docker));
        Assert.Equal("Anthropic", UsageText.ServerWord(NeonSidekick.Advisors.AdvisorServer.Anthropic));
        Assert.Equal("OpenAI", UsageText.ServerWord(NeonSidekick.Advisors.AdvisorServer.OpenAI));
        Assert.Equal("Claude Code", UsageText.ServerWord(NeonSidekick.Advisors.AdvisorServer.ClaudeCode));
        Assert.Null(UsageText.ServerWord(NeonSidekick.Advisors.AdvisorServer.Saved));
        Assert.Equal(UsageText.ServerEmbedded, UsageText.ServerWord(NeonSidekick.Advisors.AdvisorServer.Kind(NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.BaseUrl.ToString())));
        Assert.Equal(UsageText.ServerSelfHosted, UsageText.ServerWord(NeonSidekick.Advisors.AdvisorServer.Kind("http://127.0.0.1:8080/v1")));
    }

    /// <summary>
    /// The model line's server word for a URL (2026-12-06, review #35, the user's pick): self-hosted on this machine, the LAN or a tailnet, the
    /// host for any other server, and a Docker server's engine word after it.
    /// </summary>
    [Fact]
    public void TheModelLine_ServerWordFor_NamesARemoteHost_AndTheDockerEngine()
    {
        Assert.Equal("endpoint", UsageText.ServerWordFor(new Uri("http://127.0.0.1:8080/v1"), null));
        Assert.Equal("endpoint", UsageText.ServerWordFor(new Uri("http://192.168.1.20:8000/v1"), null));
        Assert.Equal("endpoint", UsageText.ServerWordFor(new Uri("http://gpu-box:8000/v1"), null));
        Assert.Equal("endpoint", UsageText.ServerWordFor(new Uri("http://gpu-box.local:8000/v1"), null));
        Assert.Equal("endpoint", UsageText.ServerWordFor(new Uri("https://gpu.tail1234.ts.net/v1"), null));
        Assert.Equal("api.example.com", UsageText.ServerWordFor(new Uri("https://API.example.com/v1"), null));
        Assert.Equal("OpenRouter", UsageText.ServerWordFor(new Uri("https://OpenRouter.ai/api/v1"), null));   // a Frontier provider by its name (2026-12-11)
        Assert.Equal("Gemini", UsageText.ServerWordFor(new Uri("https://generativelanguage.googleapis.com/v1beta"), null));
        Assert.Equal("embedded", UsageText.ServerWordFor(NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.BaseUrl, "ignored"));
        var docker = NeonSidekick.Docker.DockerEndpoint.BaseUrl("sglang_a");
        Assert.Equal("Docker · sglang", UsageText.ServerWordFor(docker, "sglang"));
        Assert.Equal("Docker", UsageText.ServerWordFor(docker, null));
        Assert.Null(UsageText.ServerWordFor(null, null));
    }

    /// <summary>
    /// The merged tab's stops (2026-11-27): a line per row but Free and Over, each line starting with its row's label, the first group the start.
    /// </summary>
    [Fact]
    public void TheLayout_StopsLandOnTheRowsLines()
    {
        var facts = Facts(Window);
        var layout = UsageText.StatisticsLayout(new TokenTally(), facts, [], Sessions.ModelBests.None, null, 100);
        using var console = new TestConsole();
        console.Profile.Width = 100;
        console.Write(layout.Content);
        var lines = console.Output.Split('\n');

        var rows = UsageText.ContextRows(facts).Where(r => r.Piece is not (ContextPiece.Free or ContextPiece.Over)).ToList();
        Assert.Equal(rows.Select(r => r.Label), layout.StopRows.Select(r => r.Label));
        for (int i = 0; i < layout.Stops.Count; i++)
        {
            Assert.StartsWith(new string(' ', SystemPromptSummary.BodyIndent) + (rows[i].Sub ? new string(' ', UsageText.SubIndent) : "") + rows[i].Label,
                lines[layout.Stops[i]], StringComparison.Ordinal);
        }

        Assert.Equal("Databases", layout.StopRows[layout.InitialStop].Label);   // the first tool group
    }

    /// <summary>A group switched off from the tab (2026-11-27) stays in its place, dimmed, its figure kept and its note <see cref="UsageText.GroupOff"/>.</summary>
    [Fact]
    public void AGroupSwitchedOffFromTheTab_StaysListed_Off()
    {
        var databases = new ContextToolGroup("Databases", 6, 1_200, SettingsField.SqlTools);
        var facts = Facts(Window) with { Groups = [new ContextToolGroup("Shell", 3, 500, SettingsField.FileTools)], SwitchedOff = [databases] };
        var row = Assert.Single(UsageText.ContextRows(facts), r => r.Label == "Databases");

        Assert.True(row.Off);
        Assert.Equal(UsageText.GroupOff, row.Note);
        Assert.Equal("~1.2k", row.Value);
        Assert.Same(databases, row.Group);
        Assert.Equal(500, facts.ToolTokens);   // the meter and totals without it
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("context", UsageText.ContextTabIndex)]
    [InlineData(" Context ", UsageText.ContextTabIndex)]
    [InlineData("prompt", UsageText.PromptTabIndex)]   // the three from /sys (2026-11-07, the user's ask)
    [InlineData(" Prompt ", UsageText.PromptTabIndex)]
    [InlineData("tools", UsageText.ToolsTabIndex)]
    [InlineData("TOOLS", UsageText.ToolsTabIndex)]
    [InlineData("skills", UsageText.SkillsTabIndex)]
    [InlineData(" Skills", UsageText.SkillsTabIndex)]
    [InlineData("persona", null)]
    [InlineData("reset", null)]
    public void TheArgument_NamesTheTab(string args, int? tab)
    {
        Assert.Equal(tab, ChatScreen.UsageTab(args));
    }

    // ── Open rows (2026-11-28, Item #1 of the /usage cleanup) ─────────────────────────────────────────────────────────────────────────

    private static ContextToolGroup Shell() => new("Shell", 2, 500, SettingsField.FileTools)
    {
        ToolList = [new("run_command", 400, false, true), new("process", 100, false, true), new("ls", 30, true, true)],
    };

    [Fact]
    public void AnOpenGroup_ListsItsTools_LargestFirst_TheOffOnesLast_OneIndentIn()
    {
        var facts = Facts(Window) with { Groups = [Shell()], Expanded = new HashSet<string> { "Shell" } };
        var rows = UsageText.ContextRows(facts);

        int at = rows.ToList().FindIndex(r => r.Label == "Shell");
        Assert.True(rows[at].Expanded && rows[at].Expandable);
        Assert.Equal(["run_command", "process", "ls"], rows.Skip(at + 1).Take(3).Select(r => r.Label));
        Assert.All(rows.Skip(at + 1).Take(3), r => Assert.Equal((ContextRowKind.Tool, 2, "Shell"), (r.Kind, r.Depth, r.Parent)));
        Assert.Equal(UsageText.GroupOff, rows[at + 3].Note);
        Assert.True(rows[at + 3].Off);
        Assert.Equal(Share(400), rows[at + 1].Note);   // a tool's own share
        Assert.Equal(UsageText.ExpandedMark + " Shell", UsageText.RowLabel(rows[at]));
        Assert.Equal("    run_command", UsageText.RowLabel(rows[at + 1]));
        Assert.Equal(UsageText.CollapsedMark + " Shell", UsageText.RowLabel(UsageText.ContextRows(facts with { Expanded = new HashSet<string>() })[at]));
        Assert.Equal(500, facts.ToolTokens);   // the Tools row stays the offered groups' sum: the off tool isn't counted
    }

    [Fact]
    public void TheSystemPrompt_OpensIntoItsSections_ItsMarkAfterTheLabel_AndItsNoteTheShareAlone()
    {
        var rows = UsageText.ContextRows(Facts(Window) with { Expanded = new HashSet<string> { UsageText.PromptLabel } });

        Assert.Equal(UsageText.PromptLabel + " " + UsageText.ExpandedMark, UsageText.RowLabel(rows[0]));
        Assert.Equal(Share(700), rows[0].Note);
        Assert.Equal(["Rules", "Project", "Persona"], rows.Skip(1).Take(3).Select(r => r.Label));
        Assert.All(rows.Skip(1).Take(3), r => Assert.Equal(ContextRowKind.Section, r.Kind));
        Assert.Equal("  Rules", UsageText.RowLabel(rows[1]));
        Assert.Equal(UsageText.ToolsLabel, rows[4].Label);
    }

    [Fact]
    public void TheFirstOrder_Holds_AsARowShrinksPastItsNeighbor()
    {
        var before = Facts(Window);
        var order = UsageText.OrderOf(before);
        var shrunk = before with
        {
            Groups = [new ContextToolGroup("Shell", 3, 500, SettingsField.FileTools), new ContextToolGroup("Databases", 6, 100, SettingsField.SqlTools), new ContextToolGroup("Clock", 1, 50, null)],
        };

        Assert.Equal(["Databases", "Shell", "Clock"], UsageText.ContextRows(shrunk with { Order = order }).Where(r => r.Kind == ContextRowKind.Group).Select(r => r.Label));
        Assert.Equal(["Shell", "Databases", "Clock"], UsageText.ContextRows(shrunk).Where(r => r.Kind == ContextRowKind.Group).Select(r => r.Label));   // a fresh visit sorts afresh

        // A group new since the first read goes after the ordered ones.
        var added = shrunk with { Order = order, Groups = [.. shrunk.Groups, new ContextToolGroup("Web", 2, 9_000, SettingsField.WebTools)] };
        Assert.Equal("Web", UsageText.ContextRows(added).Last(r => r.Kind == ContextRowKind.Group).Label);
    }

    [Fact]
    public void TheOffRow_HoldsTheGroupsOffAtTheStart_ItsCountTheOnesStillOff()
    {
        var image = new ContextToolGroup("Image", 4, 2_300, SettingsField.ImageTools) { ToolList = [new("image_edit", 2_300, false, true)] };
        var video = new ContextToolGroup("Video", 1, 300, SettingsField.VideoTools);
        var facts = Facts(Window) with { OffGroups = [image, video] };

        var rows = UsageText.ContextRows(facts);
        var off = Assert.Single(rows, r => r.Kind == ContextRowKind.OffGroups);
        Assert.Equal(("", "2 groups", true), (off.Value, off.Note, off.Off));
        Assert.DoesNotContain(rows, r => r.Label == "Image");   // closed
        Assert.Equal(ContextRowKind.History, rows[rows.ToList().IndexOf(off) + 1].Kind);

        var open = UsageText.ContextRows(facts with { Expanded = new HashSet<string> { UsageText.OffLabel } });
        var shown = Assert.Single(open, r => r.Label == "Image");
        Assert.Equal((true, true, UsageText.GroupOff, "~2.3k", 2), (shown.Off, shown.UnderOff, shown.Note, shown.Value, shown.Depth));

        // Turned on in the visit: in place under Off, undimmed with its share, counted in the Tools row; the count one less.
        var on = facts with { Groups = [.. facts.Groups, image], Expanded = new HashSet<string> { UsageText.OffLabel } };
        var now = UsageText.ContextRows(on);
        var lit = Assert.Single(now, r => r.Label == "Image");
        Assert.Equal((false, true, Share(2_300)), (lit.Off, lit.UnderOff, lit.Note));
        Assert.Equal("1 group", Assert.Single(now, r => r.Kind == ContextRowKind.OffGroups).Note);
        Assert.Equal(1_750 + 2_300, on.ToolTokens);

        Assert.DoesNotContain(UsageText.ContextRows(Facts(Window)), r => r.Kind == ContextRowKind.OffGroups);   // none off: no row

        // Both turned on (2026-11-29, the review of 48472034's #33): "all on", not "0 groups".
        var both = facts with { Groups = [.. facts.Groups, image, video] };
        Assert.Equal(UsageText.OffAllOn, Assert.Single(UsageText.ContextRows(both), r => r.Kind == ContextRowKind.OffGroups).Note);
    }

    /// <summary>
    /// A group under Off turned on during the visit keeps the entry's flags (2026-11-29, the review's #2 and the user's call D3 on #61): the
    /// live row is still classed AllTools, so a second Space turns off what the first turned on, the switch too for a D3 group.
    /// </summary>
    [Fact]
    public void AnOffGroupTurnedOn_KeepsTheEntrysFlags_SoSpaceTurnsItOffAgain()
    {
        var entry = new ContextToolGroup("Help", 1, 270, SettingsField.FileTools) { AllToolsOff = true, SwitchOff = true, ToolList = [new("neon_help", 270, true, true)] };
        var live = new ContextToolGroup("Help", 1, 270, SettingsField.FileTools) { ToolList = [new("neon_help", 270, false, true)] };
        var facts = Facts(Window) with { OffGroups = [entry], Groups = [.. Facts(Window).Groups, live], Expanded = new HashSet<string> { UsageText.OffLabel } };

        var row = Assert.Single(UsageText.ContextRows(facts), r => r.Label == "Help" && r.Kind == ContextRowKind.Group);
        Assert.False(row.Off);
        Assert.True(row.Group is { AllToolsOff: true, SwitchOff: true });
        Assert.Equal(UsageText.ContextSpace.AllTools, UsageText.SpaceFor(row, replyRunning: false));
    }

    /// <summary>A tool turned on under a group that is still off reads on, dimmed with the group, never a share (2026-11-29, the review's #30).</summary>
    [Fact]
    public void AToolOnUnderAnOffGroup_ReadsOn_NoShare()
    {
        var image = new ContextToolGroup("Image", 2, 2_300, SettingsField.ImageTools) { ToolList = [new("image_edit", 2_000, false, true), new("image_info", 300, true, true)] };
        var facts = Facts(Window) with { OffGroups = [image], Expanded = new HashSet<string> { UsageText.OffLabel, "Image" } };

        var rows = UsageText.ContextRows(facts);
        var on = Assert.Single(rows, r => r.Kind == ContextRowKind.Tool && r.Tool?.Name == "image_edit");
        var off = Assert.Single(rows, r => r.Kind == ContextRowKind.Tool && r.Tool?.Name == "image_info");
        Assert.Equal((true, ToolsText.State(true)), (on.Off, on.Note));
        Assert.Equal(UsageText.GroupOff, off.Note);
    }

    [Fact]
    public void AGroupWithEveryToolOff_ReadsSo_UnderOff()
    {
        var help = new ContextToolGroup("Help", 1, 270, SettingsField.FileTools) { AllToolsOff = true, ToolList = [new("neon_help", 270, true, true)] };
        var rows = UsageText.ContextRows(Facts(Window) with { OffGroups = [help], Expanded = new HashSet<string> { UsageText.OffLabel } });

        Assert.Equal(UsageText.AllToolsOffNote, Assert.Single(rows, r => r.Label == "Help").Note);
    }

    [Fact]
    public void AnEmptiedGroup_StaysInPlace_AtZero_AndStillOpens()
    {
        var emptied = new ContextToolGroup("Clock", 0, 0, null) { Emptied = true, ToolList = [new("clock", 50, true, true)] };
        var before = Facts(Window);
        var facts = before with
        {
            Order = UsageText.OrderOf(before),
            Groups = [.. before.Groups.Where(g => g.Label != "Clock")],
            SwitchedOff = [emptied],
            Expanded = new HashSet<string> { "Clock" },
        };

        var rows = UsageText.ContextRows(facts).ToList();
        int at = rows.FindIndex(r => r.Label == "Clock");
        Assert.Equal(("0", UsageText.GroupOff, true, true), (rows[at].Value, rows[at].Note, rows[at].Off, rows[at].Expanded));
        Assert.Equal("clock", rows[at + 1].Label);
    }

    [Theory]
    [InlineData("pipe", "pipe__echo", "echo")]
    [InlineData("my__srv", "my__srv__fetch", "fetch")]   // Sanitize keeps "_", so never "after the first __"
    [InlineData("pipe", "echo", "echo")]                  // no prefix: the full name
    public void AnMcpToolsLabel_LosesItsServersOwnPrefix(string server, string name, string label)
    {
        var group = new ContextToolGroup(SystemPromptSummary.McpGroupPrefix + server, 1, 10, null, server);
        Assert.Equal(label, UsageText.ToolLabel(group, name));
        Assert.Equal(name, UsageText.ToolLabel(new ContextToolGroup("Files", 1, 10, null), name));   // only an MCP server's group
    }

    [Fact]
    public void AnMcpToolsLabel_CutIntoTheServerPart_KeepsItsFullName()
    {
        string server = new('s', 63);
        string name = Mcp.McpToolName.Prefixed(server, "fetch");
        Assert.Equal(name, UsageText.ToolLabel(new ContextToolGroup(SystemPromptSummary.McpGroupPrefix + server, 1, 10, null, server), name));
    }

    [Fact]
    public void TheLayout_StopsLandOnTheToolRows_Too()
    {
        var facts = Facts(Window) with { Groups = [Shell()], Expanded = new HashSet<string> { "Shell" } };
        var layout = UsageText.StatisticsLayout(new TokenTally(), facts, [], Sessions.ModelBests.None, null, 120);

        Assert.Contains(layout.StopRows, r => r.Kind == ContextRowKind.Tool && r.Label == "process");
        Assert.Equal("Shell", layout.StopRows[layout.InitialStop].Label);
    }

    // ── The headline scaled to the server's count (2026-11-28, Item #2 of the /usage cleanup) ─────────────────────────────────────────

    /// <summary>Nothing changed since the last request: the headline is the count itself, the pieces add up to it, and no reference line.</summary>
    [Fact]
    public void Calibrated_Unchanged_ShowsTheCountItself_ThePiecesAddingUpToIt()
    {
        var plain = Facts(Window);
        long count = (long)Math.Round(plain.Estimate * 1.1);
        var facts = UsageText.Calibrated(plain with { LastCounted = count }, input: count, basis: plain.Estimate);

        Assert.True(facts.CountMatches);
        Assert.Equal($"{count:N0} of 32,768 · {UsageText.PercentText(UsageText.Percent(count, Window)!.Value)}", UsageText.ContextHeadline(facts));
        Assert.Null(UsageText.ContextReference(facts));
        Assert.InRange(UsageText.BarPieces(facts).Sum(p => p.Tokens), count - 5, count + 5);   // each piece rounded on its own
        Assert.Equal(count, facts.ShownEstimate);
        Assert.StartsWith($"Context: {count:N0} of 32,768 tokens (", UsageText.ContextLines(facts)[0], StringComparison.Ordinal);
    }

    /// <summary>A change since (a tool switched, a memory added): the scaled estimate, then the last count after it.</summary>
    [Fact]
    public void Calibrated_AChangeSince_ShowsTheNextRequest_AndTheLastCount()
    {
        var plain = Facts(Window);
        long count = plain.Estimate;
        var facts = UsageText.Calibrated(plain with { LastCounted = count }, input: count, basis: (long)(plain.Estimate * 0.8));

        Assert.False(facts.CountMatches);
        Assert.True(facts.Calibrated);
        Assert.StartsWith(UsageText.EstimateMark + facts.ShownEstimate.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), UsageText.ContextHeadline(facts), StringComparison.Ordinal);
        Assert.EndsWith(" · " + UsageText.NextRequest(count), UsageText.ContextHeadline(facts), StringComparison.Ordinal);
        Assert.Null(UsageText.ContextReference(facts));
        Assert.EndsWith("; " + UsageText.NextRequest(count), UsageText.ContextLines(facts)[0], StringComparison.Ordinal);
    }

    /// <summary>
    /// The last turn's thinking (2026-11-29, the review of 48472034's #3, the user's call D1): its count holds the reasoning the next request
    /// drops, so the gap is allowed for and the headline is the server's count; without the gap the same facts read as a change since.
    /// </summary>
    [Fact]
    public void Calibrated_TheLastTurnsThinking_StillShowsTheCount()
    {
        var plain = Facts(Window);
        long thinking = plain.Estimate / 5;
        long count = plain.Estimate + thinking;
        var facts = plain with { LastCounted = count };

        var withGap = UsageText.Calibrated(facts, input: plain.Estimate, basis: plain.Estimate, thinkingGap: thinking);
        Assert.True(withGap.CountMatches);
        Assert.StartsWith($"{count:N0} of 32,768", UsageText.ContextHeadline(withGap), StringComparison.Ordinal);

        Assert.False(UsageText.Calibrated(facts, input: plain.Estimate, basis: plain.Estimate).CountMatches);
    }

    /// <summary>A stray count never scales the tab past two, nor under a half; no count, no basis or the previous model's count, no scale.</summary>
    [Fact]
    public void Calibrated_IsClamped_AndNeedsACountOfThisModel()
    {
        var plain = Facts(Window);
        Assert.Equal(UsageText.MaxScale, UsageText.Calibrated(plain, input: 1_000_000, basis: 10).Scale);
        Assert.Equal(UsageText.MinScale, UsageText.Calibrated(plain, input: 1, basis: 1_000_000).Scale);

        Assert.False(UsageText.Calibrated(Facts(Window, counted: 0), 500, 400).Calibrated);
        Assert.False(UsageText.Calibrated(plain, 500, null).Calibrated);
        var previous = UsageText.Calibrated(plain with { PreviousModel = true }, 500, 400);
        Assert.Equal((false, 1d), (previous.Calibrated, previous.Scale));
        Assert.Equal(UsageText.PreviousModelCounted(2_950), UsageText.ContextReference(previous));
    }

    // ── What Space does on a row, and the hint's keys (2026-11-28, Item #3 of the /usage cleanup) ─────────────────────────────────────

    /// <summary>A group row as ContextRows builds it: it opens unless it was switched off from the tab (under Off, or emptied, it still does).</summary>
    private static ContextRow GroupRow(SettingsField? field, string? server = null, bool off = false, bool underOff = false, bool expanded = false, bool allToolsOff = false,
        bool modeOnly = false, bool emptied = false, bool switchOff = false) =>
        new("G", "~1", "", ContextPiece.Tools, Off: off, Group: new ContextToolGroup("G", 1, 1, field, server) { AllToolsOff = allToolsOff, ModeOnly = modeOnly, Emptied = emptied, SwitchOff = switchOff })
        {
            Kind = ContextRowKind.Group,
            Expandable = !off || underOff || emptied,
            Expanded = expanded,
            UnderOff = underOff,
        };

    private static ContextRow KindRow(ContextRowKind kind, bool expanded = false, ContextTool? tool = null, bool? expandable = null) =>
        new("R", "~1", "", ContextPiece.Prompt) { Kind = kind, Expanded = expanded, Tool = tool, Expandable = expandable ?? kind is ContextRowKind.Prompt or ContextRowKind.OffGroups };

    /// <summary>SpaceFor, in the handler's order: an MCP server first (refused under a reply), all-tools-off, the resources group, no switch, more than on and off, else the flip.</summary>
    [Fact]
    public void SpaceFor_ClassesEveryRow()
    {
        Assert.Equal(UsageText.ContextSpace.Flip, UsageText.SpaceFor(GroupRow(SettingsField.FileTools), replyRunning: false));
        Assert.Equal(UsageText.ContextSpace.McpFlip, UsageText.SpaceFor(GroupRow(null, server: "chrome"), false));
        Assert.Equal(UsageText.ContextSpace.NotNow, UsageText.SpaceFor(GroupRow(null, server: "chrome"), true));
        Assert.Equal(UsageText.ContextSpace.McpNoSwitch, UsageText.SpaceFor(GroupRow(SettingsField.McpServers), false));
        Assert.Equal(UsageText.ContextSpace.NoSwitch, UsageText.SpaceFor(GroupRow(null), false));
        Assert.Equal(UsageText.ContextSpace.NotASwitch, UsageText.SpaceFor(GroupRow(SettingsField.ShellCommandPolicy), false));
        Assert.Equal(UsageText.ContextSpace.AllTools, UsageText.SpaceFor(GroupRow(SettingsField.FileTools, underOff: true, allToolsOff: true), false));
        Assert.Equal(UsageText.ContextSpace.Thinking, UsageText.SpaceFor(KindRow(ContextRowKind.Thinking), false));
        Assert.Equal(UsageText.ContextSpace.ToolFlip, UsageText.SpaceFor(KindRow(ContextRowKind.Tool, tool: new("read_file", 10, false, true)), false));
        Assert.Equal(UsageText.ContextSpace.Withheld, UsageText.SpaceFor(KindRow(ContextRowKind.Tool, tool: new("read_file", 10, false, true, Withheld: true)), false));
        Assert.Equal(UsageText.ContextSpace.ToolNoSwitch, UsageText.SpaceFor(KindRow(ContextRowKind.Tool, tool: new("ralph_step", 10, false, false)), false));
        Assert.Equal(UsageText.ContextSpace.Compact, UsageText.SpaceFor(KindRow(ContextRowKind.History), false));   // since 2026-12-01
        Assert.Equal(UsageText.ContextSpace.None, UsageText.SpaceFor(KindRow(ContextRowKind.Prompt), false));

        // The rows the review of 48472034 added (2026-11-29, #13, #31, #61): a mode's own group, an emptied MCP group, a D3 group under Off.
        Assert.Equal(UsageText.ContextSpace.ModeOnly, UsageText.SpaceFor(GroupRow(null, modeOnly: true), false));
        Assert.False(UsageText.SpaceSwitches(UsageText.ContextSpace.ModeOnly));
        Assert.Equal(UsageText.ContextSpace.AllTools, UsageText.SpaceFor(GroupRow(SettingsField.McpServers, server: "chrome", off: true, emptied: true), false));
        Assert.Equal(UsageText.ContextSpace.AllTools, UsageText.SpaceFor(GroupRow(SettingsField.FileTools, underOff: true, allToolsOff: true, switchOff: true), false));
        Assert.Equal("Ralph is offered while the loop runs; it has no switch", UsageText.NoSwitchHereNotice("Ralph", UsageText.RalphModeWord));
    }

    /// <summary>StopKeysFor: Space only where it switches, Enter by what it does there, the collapse-all part while it fits.</summary>
    [Fact]
    public void StopKeysFor_NamesEachRowsKeys()
    {
        string S = UsageText.KeySwitch, sep = " · ";
        Assert.Equal(S + sep + UsageText.KeyExpand, UsageText.StopKeysFor(GroupRow(SettingsField.FileTools), false, anyOpen: false));
        Assert.Equal(S + sep + UsageText.KeyCollapse, UsageText.StopKeysFor(GroupRow(SettingsField.FileTools, expanded: true), false, anyOpen: true));   // 127 cells with the part
        Assert.Equal(UsageText.KeyExpand, UsageText.StopKeysFor(GroupRow(SettingsField.ShellCommandPolicy), false, false));
        Assert.Equal(UsageText.KeyExpand, UsageText.StopKeysFor(GroupRow(SettingsField.McpServers), false, false));   // Resources (MCP): /mcp switches it
        Assert.Equal(UsageText.KeyExpand, UsageText.StopKeysFor(GroupRow(null, server: "chrome"), replyRunning: true, false));   // no Space under a reply
        Assert.Equal(S, UsageText.StopKeysFor(GroupRow(SettingsField.FileTools, off: true), false, false));   // switched off from the tab: no Enter
        Assert.Equal(S + sep + UsageText.KeyExpand, UsageText.StopKeysFor(GroupRow(SettingsField.ImageTools, off: true, underOff: true), false, false));
        Assert.Equal(S + sep + UsageText.KeyCollapse, UsageText.StopKeysFor(KindRow(ContextRowKind.Tool, tool: new("read_file", 10, false, true)), false, false));
        Assert.Equal(UsageText.KeyCollapse, UsageText.StopKeysFor(KindRow(ContextRowKind.Tool, tool: new("ralph_step", 10, false, false)), false, false));
        Assert.Equal(UsageText.KeyExpand, UsageText.StopKeysFor(KindRow(ContextRowKind.Prompt), false, false));
        Assert.Equal(UsageText.KeyCollapse + sep + UsageText.KeyCollapseAll, UsageText.StopKeysFor(KindRow(ContextRowKind.Prompt, expanded: true), false, true));
        Assert.Equal(UsageText.KeyRead + sep + UsageText.KeyCollapseAll, UsageText.StopKeysFor(KindRow(ContextRowKind.Section), false, true));
        Assert.Equal(UsageText.KeyToolsTab, UsageText.StopKeysFor(KindRow(ContextRowKind.Tools), false, false));
        Assert.Equal(UsageText.KeyCompact, UsageText.StopKeysFor(KindRow(ContextRowKind.History), false, false));
        Assert.Equal(S + sep + UsageText.KeyChoose, UsageText.StopKeysFor(KindRow(ContextRowKind.Thinking), false, false));
        Assert.Equal(UsageText.KeyPrune, UsageText.StopKeysFor(KindRow(ContextRowKind.Pictures), false, false));   // Space prunes since 2026-12-01; mid-reply it does not open
        // Enter by whether the row opens (2026-11-29, the review's #5): an emptied group switched off from the tab opens, a prompt with no parts doesn't.
        Assert.Equal(S + sep + UsageText.KeyExpand, UsageText.StopKeysFor(GroupRow(SettingsField.FileTools, off: true, emptied: true), false, false));
        Assert.Equal("", UsageText.StopKeysFor(KindRow(ContextRowKind.Prompt, expandable: false), false, false));
        Assert.Equal("Alt + - collapse all", UsageText.KeyCollapseAll);   // Alt since 2026-12-09 (Item #11)
    }

    /// <summary>The collapse-all part is dropped exactly when the whole hint would pass 119 cells.</summary>
    [Fact]
    public void StopKeysFor_DropsCollapseAll_ExactlyPastTheHintsRoom()
    {
        foreach (var row in new[] { GroupRow(SettingsField.FileTools), GroupRow(SettingsField.FileTools, expanded: true), KindRow(ContextRowKind.Tools), KindRow(ContextRowKind.Thinking), KindRow(ContextRowKind.History) })
        {
            string bare = UsageText.StopKeysFor(row, false, anyOpen: false);
            string with = (bare.Length == 0 ? "" : bare + " · ") + UsageText.KeyCollapseAll;
            bool fits = TextCells.Width(InfoPane.StopsHint(with)) <= UsageText.HintCells;
            Assert.Equal(fits ? with : bare, UsageText.StopKeysFor(row, false, anyOpen: true));
            Assert.True(TextCells.Width(InfoPane.StopsHint(UsageText.StopKeysFor(row, false, true))) <= UsageText.HintCells);
        }
    }

    // ── The cursor row's band (2026-11-28, Item #4 of the /usage cleanup) ────────────────────────────────────────────────────────────────

    /// <summary>The Context tab's rows as the pane gets them: each line's segments at <paramref name="width"/>.</summary>
    private static List<Spectre.Console.Rendering.Segment[]> RenderedLines(Spectre.Console.Rendering.IRenderable content, int width)
    {
        using var console = new TestConsole();
        console.Profile.Width = width;
        var segments = content.Render(Spectre.Console.Rendering.RenderOptions.Create(console, console.Profile.Capabilities), width);
        return [.. Spectre.Console.Rendering.Segment.SplitLines(segments, width).Select(l => l.ToArray())];
    }

    /// <summary>
    /// The cursor on a group row: every cell from the pointer through the note to one short of the pane's width is on the highlight (the
    /// user's screenshot: the band stopped at the bar, the note outside it), and the pointer replaces the indent.
    /// </summary>
    [Fact]
    public void TheCursorsRow_IsOnTheBand_ThroughTheNote_ToThePanesWidth()
    {
        const int Width = 120;
        var facts = Facts(Window);
        var layout = UsageText.StatisticsLayout(new TokenTally(), facts, [], Sessions.ModelBests.None, null, Width);
        var lines = RenderedLines(layout.Content, Width);
        int stop = layout.InitialStop;
        var row = layout.StopRows[stop];
        Assert.False(string.IsNullOrEmpty(row.Note));
        var drawn = lines[layout.Stops[stop]];

        var pointed = InfoPane.Pointed(drawn, Width);

        var cells = pointed.Where(s => !s.IsLineBreak && !s.IsControlCode).ToList();
        Assert.All(cells, s => Assert.Equal(Theme.MenuHighlight.Background, s.Style.Background));
        Assert.Equal(Width, cells.Sum(s => TextCells.Width(s.Text)));
        string text = string.Concat(cells.Select(s => s.Text));
        Assert.StartsWith(InfoPane.StopPointer, text, StringComparison.Ordinal);
        Assert.StartsWith(row.Label, text[InfoPane.StopPointer.Length..].TrimStart().TrimStart(UsageText.CollapsedMark).TrimStart(), StringComparison.Ordinal);
        Assert.Contains(row.Note, text, StringComparison.Ordinal);   // the note inside the band
    }

    /// <summary>A row already at the width gets no pad; one narrower is padded to it, never past.</summary>
    [Fact]
    public void Pointed_PadsToTheWidth_NeverPastIt()
    {
        // Rows start with their indent, which the pointer takes.
        var full = new[] { new Spectre.Console.Rendering.Segment("  " + new string('x', 38)) };
        Assert.Equal(40, InfoPane.Pointed(full, 40).Sum(s => TextCells.Width(s.Text)));
        Assert.Equal(2, InfoPane.Pointed(full, 40).Count);   // the pointer and the row, no pad
        var wide = new[] { new Spectre.Console.Rendering.Segment("  " + new string('x', 58)) };
        Assert.Equal(60, InfoPane.Pointed(wide, 40).Sum(s => TextCells.Width(s.Text)));
        var shortRow = new[] { new Spectre.Console.Rendering.Segment("  History"), new Spectre.Console.Rendering.Segment("  0") };
        var pointed = InfoPane.Pointed(shortRow, 40);
        Assert.Equal(40, pointed.Sum(s => TextCells.Width(s.Text)));
        Assert.Equal(InfoPane.StopPointer + "History  0", string.Concat(pointed.Select(s => s.Text)).TrimEnd());
        Assert.Equal(InfoPane.StopPointer + "History  0", string.Concat(InfoPane.Pointed(shortRow).Select(s => s.Text)));   // no width, no pad
    }
}

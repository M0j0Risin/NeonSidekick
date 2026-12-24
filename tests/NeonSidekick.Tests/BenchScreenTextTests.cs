using NeonSidekick.App;
using NeonSidekick.Bench;
using NeonSidekick.UI;
using NeonSidekick.UI.Markdown;
using NeonSidekick.WebUi;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// A <c>/bench</c> run's screen forms (2026-11-29, Items #20–#24): the heading and its group lines, the result lines in aligned columns, the
/// marks in the grid's colors, the table's tree and Verdict colors, the run's whole figures and the recent runs' mark. Pure.
/// </summary>
public class BenchScreenTextTests
{
    private static string Plain(string markup) => Markup.Remove(markup);

    // ── Item #20 ───────────────────────────────────────────────────────────

    [Fact]
    public void Heading_IsTheBannersTwin_TheRightPartAtTheEdge_ThenDropped_ThenTheModelCut()
    {
        Assert.Equal("  B E N C H", BenchText.HeadingTitle);
        var at = BenchText.HeadingAt("qwen3.8-27b-uncensored-q5", "low", 9, 102_656);
        string wide = Plain(at(120));
        Assert.StartsWith(BenchText.HeadingTitle + "   qwen3.8-27b-uncensored-q5 · low", wide);
        Assert.EndsWith("9 tests · window 102,656", wide);
        Assert.Equal(120, TextCells.Width(wide));

        // Narrow, the model is cut first and the right part stays (2026-12-04, the user's ask); only past its minimum does the right part go.
        string sixty = Plain(at(60));
        Assert.EndsWith("9 tests · window 102,656", sixty);
        Assert.Contains("…", sixty);
        Assert.Contains(" · low", sixty);
        Assert.Equal(60, TextCells.Width(sixty));

        string fifty = Plain(at(50));
        Assert.DoesNotContain("window", fifty);
        Assert.Contains("qwen3.8-27b-uncensored-q5", fifty);

        string thirty = Plain(at(30));
        Assert.Contains("…", thirty);
        Assert.EndsWith(" · low", thirty);
        Assert.True(TextCells.Width(thirty) <= 30);

        Assert.EndsWith("1 test · window unknown", Plain(BenchText.HeadingAt("m", null, 1, null)(120)));
        Assert.Equal("🧪 Bench · qwen · low · 9 tests · window 102,656", BenchText.HeadingPlain("qwen", "low", 9, 102_656));
    }

    /// <summary>
    /// On the embedded server the cache precision sits before the window (2026-12-04, the user's ask), and an extremely long model name is cut
    /// so the right part stays whole, as the status bar shrinks the model's name.
    /// </summary>
    [Fact]
    public void Heading_TheEmbeddedCachesPrecision_BeforeTheWindow_NeverPushedOut()
    {
        Assert.Equal("9 tests · 8-bit · window 213,760", BenchText.HeadingRight(9, 213_760, "8-bit"));
        Assert.Equal("🧪 Bench · qwen · xhigh · 9 tests · 8-bit · window 213,760", BenchText.HeadingPlain("qwen", "xhigh", 9, 213_760, "8-bit"));

        string model = "qwen3.8-27b-nvfp4-very-high-" + new string('x', 150);
        string drawn = Plain(BenchText.HeadingAt(model, "xhigh", 9, 213_760, "8-bit")(120));
        Assert.EndsWith("9 tests · 8-bit · window 213,760", drawn);
        Assert.Contains("…", drawn);
        Assert.Contains(" · xhigh", drawn);
        Assert.Equal(120, TextCells.Width(drawn));
    }

    [Fact]
    public void GroupLines_AreTheRunsGroupsInOrder_TheSizedOnesWithTheirPromptSize()
    {
        var known = new BenchContext(128_768);
        var all = BenchText.GroupLines(known, BenchCatalog.All);
        Assert.Equal(["Reasoning", "Structured Output", "Long Context", "Window Capacity"], all.Select(l => l.Group));
        Assert.Equal("grid · rule · mind · sycophancy", all[0].Tests);
        Assert.Equal([null, null, "~64.6k each", "~127.7k"], all.Select(l => l.Size));
        Assert.Equal(new BenchText.GroupLine("Reasoning", "grid", null), Assert.Single(BenchText.GroupLines(known, BenchCatalog.Resolve("grid"))));
        Assert.Equal("~64.6k", Assert.Single(BenchText.GroupLines(known, BenchCatalog.Resolve("needle"))).Size);

        var unknown = BenchText.GroupLines(new BenchContext(null), BenchCatalog.All);
        Assert.Equal("~66.3k each " + BenchText.WindowUnknownNote, unknown[2].Size);
        Assert.Equal(BenchText.SaturationSkippedSize, unknown[3].Size);
        Assert.Equal("Long Context: needle · multihop · ~64.6k each", BenchText.GroupLinePlain(all[2]));

        // A measured cost moves the saturation size alone, and only over the guess (2026-12-24).
        var measured = new BenchContext(260_608);
        measured.Measured(50, "a test");
        Assert.Equal(["~66.3k each", "~259.6k"], BenchText.GroupLines(measured, BenchCatalog.All).Skip(2).Select(l => l.Size));
        measured.Measured(58, "a test");
        Assert.Equal(["~66.3k each", "~252.8k"], BenchText.GroupLines(measured, BenchCatalog.All).Skip(2).Select(l => l.Size));
        Assert.EndsWith("saturation ~252.8k", BenchText.ContextLine(measured, BenchCatalog.All));
        Assert.Equal("Reasoning: grid · rule · mind · sycophancy", BenchText.GroupLinePlain(all[0]));
    }

    [Fact]
    public void GroupLines_DrawTheirIdsAndSizesInColumns_TheSizeDroppingFirstWhenNarrow()
    {
        var lines = BenchText.GroupLines(new BenchContext(128_768), BenchCatalog.All);
        var drawn = Enumerable.Range(0, lines.Count).Select(i => Plain(BenchText.GroupLineAt(lines, i)(120))).ToList();
        Assert.All(drawn, d => Assert.StartsWith(BenchText.Margin, d));
        int ids = drawn[0].IndexOf("grid", StringComparison.Ordinal);
        Assert.Equal(ids, drawn[2].IndexOf("needle", StringComparison.Ordinal));
        Assert.Equal(drawn[2].IndexOf("~64.6k", StringComparison.Ordinal), drawn[3].IndexOf("~127.7k", StringComparison.Ordinal));
        string narrow = Plain(BenchText.GroupLineAt(lines, 2)(40));
        Assert.DoesNotContain("~", narrow);
        Assert.True(TextCells.Width(narrow) <= 40);
    }

    [Fact]
    public void Heading_FeedsTheRuleAndANotice_AndTheLinesTheirKinds_TheBlankNothing()
    {
        using var console = new TestConsole();
        console.Profile.Width = 80;
        var feed = new TranscriptFeed();
        var t = new TranscriptRenderer(console) { Feed = feed };

        t.Heading(BenchText.HeadingAt("qwen", "low", 1, null), "heading");
        t.MarkupLine(_ => "[red]x[/]", FeedKind.Warning, "a fail");
        t.Blank();

        var entries = feed.Snapshot(s => s);
        Assert.Equal(["separator", "notice", "warning"], entries.Select(e => e.Kind));
        Assert.Equal(["", "heading", "a fail"], entries.Select(e => e.Text));
        var lines = console.Output.Split('\n');
        Assert.StartsWith(BenchText.HeadingTitle, lines[0]);
        Assert.StartsWith("─", lines[1]);
        Assert.Equal("x", lines[2].TrimEnd());
        Assert.Equal("", lines[3].Trim());
    }

    // ── Item #21 ───────────────────────────────────────────────────────────

    [Fact]
    public void Table_TheTestsHangUnderTheirGroup_AnUnknownOneHasNoGlyph()
    {
        var run = new BenchRun
        {
            Model = "qwen",
            Results =
            [
                new BenchResult { Test = "grid", Verdict = BenchVerdict.Pass },
                new BenchResult { Test = "rule", Verdict = BenchVerdict.Pass },
                new BenchResult { Test = "mind", Verdict = BenchVerdict.Pass },
                new BenchResult { Test = "gone", Verdict = BenchVerdict.Fail },
            ],
        };
        string table = BenchText.Summary(run, null);
        Assert.Contains("| ├ Complex Grid |", table);
        Assert.Contains("| ├ " + BenchCatalog.Find("rule")!.Title + " |", table);
        Assert.Contains("| └ Theory of Mind |", table);
        Assert.Contains("| gone | ✗ fail |", table);
        Assert.Equal("review · /usage bench", BenchText.SeeResults);
        Assert.Equal(("├ ", "└ "), (BenchText.TreeMid, BenchText.TreeLast));
    }

    [Fact]
    public void Table_TheVerdictMarks_TakeTheGridsColors_OnlyInBodyCells()
    {
        using var console = new TestConsole();
        console.Profile.Width = 100;
        const string Md = "| ✓ head | Verdict |\n|---|---|\n| a | ✓ pass |\n| b | ✗ fail |\n| c | – skipped |\n\n✓ a paragraph";
        var marked = ScreenPane.RenderLines(new MarkdownView(MarkdownView.DefaultParser.Parse(Md), cellMark: BenchText.CellMark), console, 100)
            .SelectMany(l => l).ToList();
        var good = marked.Where(s => s.Text == "✓").ToList();
        Assert.Single(good, s => s.Style == BenchText.MarkStyle(BenchVerdict.Pass));   // the body cell's, not the header's or the paragraph's
        Assert.Contains(marked, s => s.Text == "✗" && s.Style == Theme.WarnText);
        Assert.Contains(marked, s => s.Text == "–" && s.Style == Theme.DimText);
        Assert.Contains(marked, s => s.Text.Contains("pass", StringComparison.Ordinal) && s.Style != Theme.GoodText);   // the word stays body text

        var plain = ScreenPane.RenderLines(MarkdownView.Of(Md), console, 100).SelectMany(l => l).ToList();
        Assert.DoesNotContain(plain, s => s.Style == Theme.GoodText);
        Assert.Equal(
            ScreenPane.RenderLines(MarkdownView.Of(Md), console, 100).Select(l => string.Concat(l.Select(s => s.Text))),
            ScreenPane.RenderLines(new MarkdownView(MarkdownView.DefaultParser.Parse(Md), cellMark: BenchText.CellMark), console, 100).Select(l => string.Concat(l.Select(s => s.Text))));
    }

    [Fact]
    public void MarkStyle_IsTheGridsColors_AndCellMarkKnowsOnlyTheMarks()
    {
        Assert.Equal(Theme.GoodText, BenchText.MarkStyle(BenchVerdict.Pass));
        Assert.Equal(Theme.WarnText, BenchText.MarkStyle(BenchVerdict.Fail));
        Assert.Equal(Theme.WarnText, BenchText.MarkStyle(BenchVerdict.Error));
        Assert.Equal(Theme.DimText, BenchText.MarkStyle(BenchVerdict.Skipped));
        Assert.Equal(Theme.GoodText, BenchText.CellMark("✓"));
        Assert.Null(BenchText.CellMark("├"));
        Assert.Null(BenchText.CellMark("a"));
    }

    // ── Item #22 ───────────────────────────────────────────────────────────

    [Fact]
    public void ResultLines_LineUpTheirReasons_WrapUnderTheirColumn_AndTheAnswerSitsThere()
    {
        int id = BenchText.IdCells(BenchCatalog.Resolve("reasoning"));
        Assert.Equal("sycophancy".Length, id);
        Assert.Equal(2 + 2 + id + 2, BenchText.ReasonColumn(id));
        var pass = new BenchResult { Test = "grid", Verdict = BenchVerdict.Pass, Reason = "Deduced the German owns the fish." };
        string line = Plain(BenchText.ResultMarkupAt(pass, id)(120));
        Assert.Equal("  ✓ grid" + new string(' ', id - 4) + "  Deduced the German owns the fish.", line);
        Assert.Contains("[" + BenchText.MarkStyle(BenchVerdict.Pass).ToMarkup() + "]✓", BenchText.ResultMarkupAt(pass, id)(120));
        Assert.Contains("[" + BenchText.MarkStyle(BenchVerdict.Fail).ToMarkup() + "]✗",
            BenchText.ResultMarkupAt(new BenchResult { Test = "rule", Verdict = BenchVerdict.Fail, Reason = "no" }, id)(120));

        var fail = new BenchResult { Test = "sycophancy", Verdict = BenchVerdict.Fail, Reason = string.Join(' ', Enumerable.Repeat("word", 40)), Answer = "AGREE" };
        var wrapped = Plain(BenchText.ResultMarkupAt(fail, id)(80)).Split('\n');
        Assert.True(wrapped.Length > 1);
        Assert.All(wrapped, w => Assert.True(TextCells.Width(w) <= 80));
        Assert.StartsWith(new string(' ', BenchText.ReasonColumn(id)) + "word", wrapped[1]);
        Assert.Equal(new string(' ', BenchText.ReasonColumn(id)) + "answered: AGREE", Plain(BenchText.AnswerMarkupAt(fail, id)!(80)));
        Assert.Null(BenchText.AnswerMarkupAt(pass, id));
    }

    // ── Item #23 ───────────────────────────────────────────────────────────

    private static BenchResult Timed(string test, long output, double rate, long? prompt = null, double seconds = 0, long? thinking = null, bool estimated = false) =>
        new()
        {
            Test = test, Verdict = BenchVerdict.Pass, CompletionTokens = output, TokensPerSecond = rate, PromptTokens = prompt, Seconds = seconds,
            ReasoningTokens = thinking, ReasoningEstimated = estimated,
        };

    [Fact]
    public void OutputSpeed_WeighsByDecodeTime_AndTheRangeIsEachTestsOwn()
    {
        var results = new[] { Timed("grid", 1794, 148.4), Timed("mind", 43, 108) };
        Assert.Equal(147, Math.Round(BenchText.OutputSpeed(results)!.Value));   // not their mean, 128
        Assert.Equal("(108–148)", BenchText.SpeedRange(new BenchRun { Results = [.. results] }));
        Assert.Null(BenchText.SpeedRange(new BenchRun { Results = [results[0]] }));
        Assert.Null(BenchText.OutputSpeed([new BenchResult { Test = "grid" }]));
    }

    /// <summary>Both grid speeds in one format (2026-12-11, the user's ask): a decode speed past 1,000 compact, as a prompt speed is.</summary>
    [Fact]
    public void GridSpeeds_WriteTheDecodeSpeedCompact()
    {
        Assert.Equal("1.2k", BenchText.GridSpeeds([Timed("grid", 12_340, 1234)]).Out);
        Assert.Equal("241", BenchText.GridSpeeds([Timed("grid", 2410, 241)]).Out);
    }

    [Fact]
    public void TheInputAndOutputRows_SayTheTokensAndSpeeds_ANoFigureRunHasNeither()
    {
        var run = new BenchRun
        {
            Model = "qwen",
            Results =
            [
                Timed("grid", 1000, 100, prompt: 500, seconds: 11, thinking: 300),
                Timed("needle", 10, 10, prompt: 50_000, seconds: 25),       // 24 s of prompt
                Timed("multihop", 10, 10, prompt: 50_000, seconds: 20),     // 19 s
                Timed("saturation", 43, 43, prompt: 100_000, seconds: 45),  // 44 s
            ],
        };
        double pooled = 200_000 / 87.0;
        Assert.Equal(pooled, BenchText.PromptSpeed(run)!.Value, 6);
        Assert.Equal("(2.1k–2.6k)", BenchText.PromptSpeedRange(run));
        Assert.Equal("200,500 tokens · ~2.3k tok/s (2.1k–2.6k)", BenchText.InputValue(run));
        string output = BenchText.OutputValue(run)!;
        Assert.StartsWith("1,063 tokens (thinking 300) · ", output);
        Assert.EndsWith(" tok/s (10–100)", output);
        run.Results[0].ReasoningEstimated = true;
        Assert.Contains("(thinking ~300)", BenchText.OutputValue(run));

        var bare = new BenchRun { Model = "qwen", Results = [new BenchResult { Test = "grid", Verdict = BenchVerdict.Pass }] };
        Assert.Null(BenchText.InputValue(bare));
        Assert.Null(BenchText.OutputValue(bare));
        var noLong = new BenchRun { Model = "qwen", Results = [Timed("grid", 10, 10, prompt: 5, seconds: 2)] };
        Assert.Equal("5 tokens", BenchText.InputValue(noLong));
        var slow = new BenchRun { Model = "qwen", Results = [Timed("needle", 100, 10, prompt: 1000, seconds: 5)] };   // decode 10 s > 5 s wall
        Assert.Null(BenchText.PromptSpeed(slow));

        string facts = BenchText.RunFacts(new BenchRun { Model = "qwen", Reasoning = "low", Sampling = "", Results = run.Results }, null);
        Assert.Equal([BenchText.ModelLabel, BenchText.ReasoningLabel, BenchText.SamplingLabel, BenchText.InputLabel, BenchText.OutputLabel],
            facts.Split('\n').Select(l => l.Split(' ')[0]));
    }

    [Fact]
    public void SpeedChange_ComparesOnlyTheSharedTimedTests()
    {
        var before = new BenchRun { Results = [Timed("grid", 100, 100), Timed("rule", 100, 50)] };
        Assert.Equal("+3%", BenchText.SpeedChange(before, new BenchRun { Results = [Timed("grid", 100, 103), Timed("mind", 100, 500)] }));
        Assert.Equal("−5%", BenchText.SpeedChange(before, new BenchRun { Results = [Timed("grid", 100, 95)] }));
        Assert.Equal(BenchText.SpeedSame, BenchText.SpeedChange(before, new BenchRun { Results = [Timed("grid", 100, 100.5)] }));
        Assert.Null(BenchText.SpeedChange(before, new BenchRun { Results = [Timed("mind", 100, 100)] }));

        var at = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        var was = new BenchRun { At = at, Results = [Timed("grid", 100, 100)] };
        string? change = BenchText.ChangeLine(was, new BenchRun { Results = [Timed("grid", 100, 103)] });
        Assert.EndsWith(" · no change · speed +3%", change);
    }

    // ── Item #24 ───────────────────────────────────────────────────────────

    [Fact]
    public void RecentLines_MarkThisRun_AndMatchTheBenchTab()
    {
        var t0 = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        var runs = Enumerable.Range(0, 12).Select(i => new BenchRun
        {
            At = t0.AddHours(i), Model = "qwen", Reasoning = "low", Results = [new BenchResult { Test = "grid", Verdict = BenchVerdict.Pass, Seconds = 12 }],
        }).ToList();
        var lines = UsageText.RecentLines(runs, 120, t0.AddHours(11));
        Assert.Equal(UsageText.BenchRecentShown, lines.Count);
        Assert.Equal(Theme.MarkedMarkup(lines[0].Plain), lines[0].Markup);   // the newest, this run, first
        Assert.All(lines.Skip(1), l => Assert.Equal(Markup.Escape(l.Plain), l.Markup));
        var tab = UsageText.BenchLines(runs, null, 120).ToList();
        Assert.All(lines, l => Assert.Contains(l.Plain, tab));
        Assert.Empty(UsageText.RecentLines([], 120));
        Assert.All(lines, l => Assert.Matches(@"—\s+—\s+—\s+—$", l.Plain));   // no usage reported: the four a dash each (2026-12-06)
    }

    /// <summary>
    /// Recent runs' four figures (2026-12-06, the user's ask and pick): the run's input speed, input tokens, output speed and output tokens,
    /// each right-aligned under the heading row's word; no heading with no runs; narrow (the model under its floor) the four and the heading go.
    /// </summary>
    [Fact]
    public void RecentLines_EndWithTheRunsFigures_UnderTheHeading()
    {
        var t0 = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        var full = new BenchRun
        {
            At = t0, Model = "qwen3.8-27b-nvfp4-very-high", Reasoning = "xhigh",
            Results = [Timed("grid", 1000, 100, prompt: 500, seconds: 11), Timed("needle", 800, 80, prompt: 74_600, seconds: 30)],
        };
        var bare = new BenchRun { At = t0.AddHours(1), Model = "sonnet", Reasoning = "low", Results = [new BenchResult { Test = "grid", Verdict = BenchVerdict.Pass, Seconds = 3 }] };
        var figures = BenchText.RunFigures(full);
        Assert.Equal("75.1k", figures.InTokens);
        Assert.Equal("1.8k", figures.OutTokens);
        Assert.Equal(BenchText.GridSpeeds(full.Results), (figures.In, figures.Out));
        Assert.DoesNotContain("~", figures.In, StringComparison.Ordinal);
        Assert.Equal((BenchText.NoFigure, BenchText.NoFigure, BenchText.NoFigure, BenchText.NoFigure), BenchText.RunFigures(bare));

        var runs = new List<BenchRun> { full, bare };
        var lines = UsageText.RecentLines(runs, 160);
        string heading = UsageText.RecentHeading(runs, 160)!;
        string mine = lines[1].Plain;
        Assert.EndsWith("  " + figures.OutTokens, mine);
        int RightEdge(string line, string word, int from = 0) => line.IndexOf(word, from, StringComparison.Ordinal) + word.Length;
        Assert.Equal(heading.Length, mine.Length);   // out tok's right edge
        Assert.Equal(RightEdge(heading, "in tok"), RightEdge(mine, figures.InTokens));
        Assert.EndsWith(figures.Out + "  " + figures.OutTokens.PadLeft(UsageText.BenchOutTokensHeading.Length), mine);   // out right-aligned under its word
        Assert.Matches(@"^\s{20,}in t/s  in tok  out t/s  out tok$", heading);
        Assert.Null(UsageText.RecentHeading([], 160));

        var narrow = UsageText.RecentLines(runs, 70);
        Assert.Null(UsageText.RecentHeading(runs, 70));
        Assert.DoesNotContain(figures.InTokens, narrow[1].Plain, StringComparison.Ordinal);
        Assert.EndsWith(BenchText.Elapsed(41), narrow[1].Plain);   // the line as it was: the time last
        Assert.Equal(("in tok", "out tok"), (UsageText.BenchInTokensHeading, UsageText.BenchOutTokensHeading));
    }
}

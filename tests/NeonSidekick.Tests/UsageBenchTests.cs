using NeonSidekick.App;
using NeonSidekick.Bench;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;
using Spectre.Console.Rendering;

namespace NeonSidekick.Tests;

/// <summary>
/// The <c>/usage</c> Bench tab (2026-11-27, the user's idea: the Models tab named "Bench", with <c>/bench</c>'s saved runs): the caption, In use,
/// a grid of each model and level's latest verdicts (yours marked) and the recent runs.
/// </summary>
public sealed class UsageBenchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private static BenchRun Run(string model, string? reasoning, DateTimeOffset at, params (string Test, BenchVerdict Verdict)[] results) => new()
    {
        At = at,
        Model = model,
        Reasoning = reasoning,
        Results = results.Select(r => new BenchResult { Test = r.Test, Verdict = r.Verdict, Reason = "why", Seconds = 6 }).ToList(),
    };

    /// <remarks>Up to About the tests (2026-12-02), the tab's last section since, which <c>BenchAboutTests</c> covers.</remarks>
    private static List<string> Lines(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current = null, int width = 140)
    {
        var lines = UsageText.BenchLines(runs, current, width).ToList();
        int about = lines.IndexOf(SectionRule.Lead + " " + UsageText.BenchAboutHeading);
        return about > 0 ? lines.Take(about - 1).ToList() : lines;   // less the blank row before it
    }

    /// <summary>
    /// The grid row of <paramref name="model"/> at <paramref name="level"/> (2026-11-28, Item #7 of the /usage cleanup: two columns, no
    /// <c>model · level</c> string): the line that starts with the model, then the level after spaces, a score in it and no time.
    /// </summary>
    private static string Row(List<string> lines, string model, string level) => lines.Single(l =>
        System.Text.RegularExpressions.Regex.IsMatch(l, "^" + System.Text.RegularExpressions.Regex.Escape(model) + @"\s+" + System.Text.RegularExpressions.Regex.Escape(level) + @"(\s|$)")
        && l.Contains('/') && !l.Contains(':'));

    [Fact]
    public void TheGrid_HasARowPerModelAndLevel_EachWithItsOwnVerdicts()
    {
        var runs = new List<BenchRun>
        {
            Run("qwen", "none", T0, ("grid", BenchVerdict.Fail), ("rule", BenchVerdict.Pass)),
            Run("qwen", "xhigh", T0.AddDays(1), ("grid", BenchVerdict.Pass), ("json", BenchVerdict.Error)),
            Run("gemma", null, T0.AddHours(1), ("mind", BenchVerdict.Pass)),
            Run("qwen", "xhigh", T0.AddDays(2), ("grid", BenchVerdict.Skipped), ("rule", BenchVerdict.Fail)),   // a skip keeps the earlier pass
        };
        var rows = BenchGrid.Rows(runs);
        Assert.Equal([("gemma", (string?)null), ("qwen", "none"), ("qwen", "xhigh")], rows.Select(r => (r.Model, r.Reasoning)));
        Assert.Equal(BenchVerdict.Pass, rows[2].Latest["grid"].Result.Verdict);
        Assert.Equal(BenchVerdict.Fail, rows[2].Latest["rule"].Result.Verdict);
        Assert.False(rows[2].Latest.ContainsKey("mind"));   // never run there: blank
        Assert.Equal((1, 3), (rows[2].Passed, rows[2].Counted));
        Assert.Equal(T0.AddDays(2), rows[2].LastRun);
        Assert.Equal(BenchVerdict.Fail, rows[1].Latest["grid"].Result.Verdict);   // the other level's own

        var lines = Lines(runs);
        string xhigh = Row(lines, "qwen", "xhigh");
        string legacy = Row(lines, "gemma", UsageText.BenchNoLevel);
        Assert.Contains("1/3", xhigh);
        Assert.Contains("✓", xhigh);
        Assert.Contains("✗", xhigh);
        Assert.Contains("!", xhigh);
        // in and out instead of the last run's date (2026-12-06, the user's ask): these results carry no tokens, so a dash in each.
        Assert.Matches(@"1/3\s+—\s+—$", xhigh);
        Assert.DoesNotContain(T0.AddDays(2).ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), xhigh);
        Assert.Contains("1/1", legacy);
        Assert.True(lines.IndexOf(legacy) < lines.IndexOf(Row(lines, "qwen", "none")));
        Assert.True(lines.IndexOf(Row(lines, "qwen", "none")) < lines.IndexOf(xhigh));
        Assert.Contains(UsageText.BenchLegend, lines);
        // A blank row between the last grid row and the legend (2026-12-29, the user's ask).
        int legend = lines.IndexOf(UsageText.BenchLegend);
        Assert.Equal([xhigh, ""], lines.GetRange(legend - 2, 2));
        // The legend's marks alone, and saturation's column "sat" (2026-11-28, the user's asks).
        Assert.Equal("✓ pass · ✗ fail · ! error", UsageText.BenchLegend);
        Assert.DoesNotContain("sycophancy", UsageText.BenchLegend, StringComparison.Ordinal);
        Assert.Equal("sat", UsageText.BenchGridHeading("saturation"));
        Assert.Contains(lines, l => l.Contains(UsageText.BenchGridHeading("sycophancy"), StringComparison.Ordinal) && l.Contains(UsageText.BenchScoreHeading, StringComparison.Ordinal));
    }

    /// <summary>
    /// The grid's order (2026-12-29, the user's ask; the newest run first until then): the models A to Z whatever their case, each one's levels from
    /// least thinking to most, then the server's default, a word that is no level, and last the runs saved without one. When each ran says nothing.
    /// </summary>
    [Fact]
    public void TheGrid_ListsModelsAToZ_EachFromLeastReasoningToMost()
    {
        (string Model, string? Level)[] saved =
        [
            ("RadixArk/Muse", "none"), ("qwen4", null), ("qwen4", "XHigh"), ("google/gemma", "medium"), ("qwen4", "odd"), ("qwen4", "medium"), ("Firworks/Dolphin", "low"),
            ("qwen4", BenchText.ReasoningDefault), ("qwen4", "none"), ("qwen3.8", "high"), ("QWEN4", "high"), ("google/gemma", "none"), ("qwen4", "low"),
        ];
        var runs = saved.Select((s, i) => Run(s.Model, s.Level, T0.AddHours(i), ("grid", BenchVerdict.Pass))).ToList();
        (string Model, string? Level)[] expected =
        [
            ("Firworks/Dolphin", "low"), ("google/gemma", "none"), ("google/gemma", "medium"), ("qwen3.8", "high"),
            ("qwen4", "none"), ("qwen4", "low"), ("qwen4", "medium"), ("QWEN4", "high"), ("qwen4", "XHigh"), ("qwen4", BenchText.ReasoningDefault), ("qwen4", "odd"), ("qwen4", null),
            ("RadixArk/Muse", "none"),
        ];
        Assert.Equal(expected, BenchGrid.Rows(runs).Select(r => (r.Model, r.Reasoning)));
        runs.Reverse();
        Assert.Equal(expected, BenchGrid.Rows(runs).Select(r => (r.Model, r.Reasoning)));
    }

    /// <summary>
    /// Your setup's row (2026-11-28, Item #7; by color alone since 2026-11-29, the user's pick): its model and level bold in the accent, no
    /// word added, so the level column is as wide whether a row is marked or not; no pointer slot on any row.
    /// </summary>
    [Fact]
    public void YourSetup_IsMarked_AndNothingWithNoModel()
    {
        var runs = new List<BenchRun> { Run("qwen", "xhigh", T0, ("grid", BenchVerdict.Pass)), Run("qwen", "none", T0, ("grid", BenchVerdict.Pass)) };
        var lines = Lines(runs, ("QWEN", "XHigh"));
        Assert.Matches(@"^qwen\s+xhigh\s+", Row(lines, "qwen", "xhigh"));
        Assert.DoesNotContain("(yours)", string.Join("\n", lines), StringComparison.Ordinal);
        Assert.DoesNotContain(lines, l => l.StartsWith("▸", StringComparison.Ordinal));
        Assert.Equal(Lines(runs, null), lines);   // the same plain text marked or not: the color is the mark

        var marked = new Style(Theme.Accent.Foreground, decoration: Decoration.Bold);
        bool Accented(string text, (string? Model, string Reasoning)? current, string level) =>
            DrawnRow(UsageText.BenchTab(runs, current, 120), "qwen", level)
                .Any(s => s.Text.Trim() == text && s.Style.Foreground == marked.Foreground && s.Style.Decoration.HasFlag(Decoration.Bold));
        Assert.True(Accented("qwen", ("QWEN", "XHigh"), "xhigh"));
        Assert.True(Accented("xhigh", ("QWEN", "XHigh"), "xhigh"));
        Assert.False(Accented("qwen", ("QWEN", "XHigh"), "none"));
        Assert.False(Accented("qwen", null, "xhigh"));
        Assert.False(Accented("qwen", (null, "xhigh"), "xhigh"));
    }

    /// <summary>The drawn grid row of <paramref name="model"/> at <paramref name="level"/>: its segments, as the pane draws them.</summary>
    private static List<Segment> DrawnRow(Spectre.Console.Rendering.IRenderable content, string model, string level)
    {
        using var console = new TestConsole();
        console.Profile.Width = 124;
        return ScreenPane.RenderLines(content, console, 124)
            .Select(l => l.ToList())
            .Single(l => System.Text.RegularExpressions.Regex.IsMatch(string.Concat(l.Select(s => s.Text)).TrimStart(), "^" + model + @"\s+" + level + @"\s"));
    }

    /// <summary>
    /// The grid's names start in the tab's column (2026-11-28, Item #7, the user's ask): with no pointer slot, a grid row starts where In use's
    /// <c>Model</c> heading and Recent runs' dates do, and the levels make one column, a long name cut while its level stays whole.
    /// </summary>
    [Fact]
    public void TheGrid_LinesUpWithTheTab_AndItsLevelsMakeOneColumn()
    {
        string longName = "gittensor-model-hub/Qwen3.8-27B-NVFP4-RTX5090-very-long-name-indeed";
        var runs = new List<BenchRun>
        {
            Run("qwen", "xhigh", T0, ("grid", BenchVerdict.Pass)),
            Run(longName, "medium", T0.AddHours(1), ("grid", BenchVerdict.Pass)),
            Run("lyf/Qwen3.6-35B", "low", T0.AddHours(2), ("grid", BenchVerdict.Pass)),
        };
        var lines = Lines(runs, width: 120);

        string shortRow = Row(lines, "qwen", "xhigh");
        string other = Row(lines, "lyf/Qwen3.6-35B", "low");
        string cut = lines.Single(l => l.Contains("medium", StringComparison.Ordinal) && l.Contains('/') && !l.Contains(':') && l.StartsWith("gittensor", StringComparison.Ordinal));
        Assert.Contains("…", cut, StringComparison.Ordinal);   // the name cut in the middle
        Assert.Contains("  medium", cut, StringComparison.Ordinal);   // its level whole
        int level = shortRow.IndexOf("xhigh", StringComparison.Ordinal);
        Assert.Equal(level, other.IndexOf("low", StringComparison.Ordinal));
        Assert.Equal(level, TextCells.Width(cut[..cut.IndexOf("medium", StringComparison.Ordinal)]));
        // Column 0 for all three sections' first column, as the pane indents them alike.
        Assert.False(char.IsWhiteSpace(shortRow[0]));
        Assert.DoesNotContain(SectionRule.Lead + " " + UsageText.ModelsHeading, lines);   // no Models without its facts (2026-11-30)
        int rule = lines.IndexOf(SectionRule.Lead + " " + UsageText.BenchRecentHeading);
        Assert.Matches(@"^\s+in tok\s+in t/s\s+out tok\s+out t/s$", lines[rule + 1]);   // the heading row (2026-12-06; the tokens first 2027-01-01)
        Assert.Matches(@"^\d{4}-\d{2}-\d{2} ", lines[rule + 2]);
    }

    /// <summary>
    /// The narrow test counts the level column (2026-11-28, Item #7, review 5, pass 7): at the width where the whole grid just fits, and one cell
    /// under it (the test columns dropped), no grid line is wider than the width.
    /// </summary>
    [Fact]
    public void TheGrid_FitsAtTheEdgeOfNarrow_EitherSide()
    {
        var runs = new List<BenchRun> { Run("qwen-model-x", "medium", T0, ("grid", BenchVerdict.Pass)) };
        // The widest grid line at a roomy width is the width the full grid needs.
        int full = Lines(runs, ("qwen-model-x", "medium"), width: 400).Where(l => l.Contains('/') && !l.Contains(':') && l.Contains("score", StringComparison.Ordinal) is false && l.StartsWith("qwen", StringComparison.Ordinal))
            .Max(l => TextCells.Width(l.TrimEnd()));
        foreach (int width in new[] { full, full - 1 })
        {
            var lines = Lines(runs, ("qwen-model-x", "medium"), width: width);
            string row = Row(lines, "qwen-model-x", "medium");
            Assert.True(TextCells.Width(row.TrimEnd()) <= width, width + ": " + row);
            Assert.Equal(width == full, row.Contains('✓'));
        }
    }

    [Fact]
    public void Narrow_TheTestColumnsGo_TheScoreAndSpeedsStay()
    {
        var runs = new List<BenchRun> { Run("qwen", "xhigh", T0, ("grid", BenchVerdict.Pass)) };
        var lines = Lines(runs, width: 50);
        string row = Row(lines, "qwen", "xhigh");
        Assert.True(TextCells.Width(row) <= 50, row);   // the grid row fits; prose lines wrap in the pane
        Assert.DoesNotContain("✓", row);
        Assert.Matches(@"1/1\s+—\s+—$", row);
        Assert.DoesNotContain(UsageText.BenchLegend, lines);
        // No legend, so no blank row of its own either (2026-12-29): the one before Recent runs alone.
        Assert.Equal(["", SectionRule.Lead + " " + UsageText.BenchRecentHeading], lines.GetRange(lines.IndexOf(row) + 1, 2));
    }

    /// <summary>
    /// The grid's in and out (2026-12-06, the user's asks): each row's own latest results' prompt speed compact and decode speed whole, bare
    /// figures right-aligned under their headings; a row with no long test a dash under in; a dash dim in the markup.
    /// </summary>
    [Fact]
    public void TheGrid_InAndOut_AreTheRowsOwnSpeeds_RightAligned()
    {
        static BenchResult Timed(string test, long completion, double rate, long prompt, double seconds) =>
            new() { Test = test, Verdict = BenchVerdict.Pass, Reason = "why", Seconds = seconds, PromptTokens = prompt, CompletionTokens = completion, TokensPerSecond = rate };
        var full = new BenchRun { At = T0, Model = "qwen", Reasoning = "xhigh", Results = [Timed("grid", 920, 92, 500, 12), Timed("needle", 10, 10, 42_000, 11)] };
        var reasoning = new BenchRun { At = T0.AddHours(1), Model = "qwen", Reasoning = "medium", Results = [Timed("grid", 1080, 108, 500, 12)] };
        var lines = Lines([full, reasoning]);
        string heading = lines.Single(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"score\s+in t/s\s+out t/s$"));
        string xhigh = Row(lines, "qwen", "xhigh");
        string medium = Row(lines, "qwen", "medium");
        var (input, output) = BenchText.GridSpeeds(full.Results);
        Assert.Equal("4.2k", input);   // 42,000 prompt tokens over 10 s less decode: no ~, no tok/s
        Assert.Equal("85", output);   // 930 tokens over 11 s of decoding, pooled: compact, under 1,000 whole
        Assert.EndsWith("  " + input + "  " + output!.PadLeft(UsageText.BenchOutHeading.Length), xhigh);
        Assert.Matches(@"\s—\s+108$", medium);   // no long test: a dash under in
        Assert.Equal(heading.Length, xhigh.Length);   // out's right edge
        Assert.Equal(heading.IndexOf(" in t/s", StringComparison.Ordinal) + " in t/s".Length, xhigh.LastIndexOf(input!, StringComparison.Ordinal) + input!.Length);   // in's right edge
        Assert.DoesNotContain("last run", heading, StringComparison.Ordinal);
        Assert.Equal(("in t/s", "out t/s"), (UsageText.BenchInHeading, UsageText.BenchOutHeading));
    }

    [Fact]
    public void RecentRuns_SayWhatRan_TheirTime_AndHowManyAreSaved()
    {
        var all = Run("qwen", "xhigh", T0.AddHours(3), BenchCatalog.All.Select(t => (t.Id, BenchVerdict.Pass)).ToArray());
        var group = Run("qwen", "xhigh", T0.AddHours(2), BenchCatalog.Resolve("long").Select(t => (t.Id, BenchVerdict.Pass)).ToArray());
        var ids = Run("qwen", null, T0.AddHours(1), ("grid", BenchVerdict.Pass), ("json", BenchVerdict.Fail));
        var canceled = Run("qwen", "none", T0, BenchCatalog.Resolve("reasoning").Select(t => (t.Id, BenchVerdict.Pass)).ToArray());
        canceled.Cancelled = true;
        Assert.Equal(BenchCatalog.AllWord, BenchGrid.WhatRan(all));
        Assert.Equal("long", BenchGrid.WhatRan(group));
        Assert.Equal("grid, json", BenchGrid.WhatRan(ids));
        Assert.Equal("grid, rule, mind, sycophancy (canceled)", BenchGrid.WhatRan(canceled));
        Assert.Equal("saturation", BenchGrid.WhatRan(Run("qwen", "x", T0, ("saturation", BenchVerdict.Pass))));

        var lines = Lines([canceled, ids, group, all]);
        int rule = lines.IndexOf(SectionRule.Lead + " " + UsageText.BenchRecentHeading);
        Assert.True(rule > 0);
        string newest = lines[rule + 2];   // under the heading row (2026-12-06)
        Assert.StartsWith(all.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), newest);
        Assert.Contains("9/9", newest);
        Assert.Contains(BenchText.Elapsed(54) + "  ", newest);   // nine results of 6 s, then the four figures
        Assert.Matches(@"—\s+—\s+—\s+—$", newest);   // no usage reported: a dash each
        Assert.Equal(UsageText.BenchRunsSaved(4), lines[^1]);
        Assert.Equal("1 run saved", UsageText.BenchRunsSaved(1));
    }

    /// <summary>
    /// Short model names keep Recent runs within the width wherever the four figures show (2026-12-07, review #19: a name under
    /// <c>ModelsModelMin</c> took the floor's width and ran past a width a few cells under the full one).
    /// </summary>
    [Fact]
    public void RecentRuns_ShortNames_StayWithinTheWidth_WhereverTheFiguresShow()
    {
        var runs = new[] { Run("qwen", "low", T0, ("grid", BenchVerdict.Pass)), Run("gem", "low", T0.AddHours(1), ("grid", BenchVerdict.Pass)) };
        int shown = 0;
        for (int width = 40; width <= 160; width++)
        {
            if (UsageText.RecentHeading(runs, width) is not { } head)
            {
                continue;
            }

            shown++;
            Assert.True(TextCells.Width(head) <= width, width + ": " + head);
            Assert.All(UsageText.RecentLines(runs, width), l => Assert.True(TextCells.Width(l.Plain) <= width, width + ": " + l.Plain));
        }

        Assert.True(shown > 0);
    }

    /// <summary>Recent runs lists the newest ten (2026-11-28, the user's ask; eight until then), the note counting every saved run.</summary>
    [Fact]
    public void RecentRuns_ShowTheNewestTen()
    {
        var runs = Enumerable.Range(0, 12).Select(i => Run("qwen", "xhigh", T0.AddHours(i), ("grid", BenchVerdict.Pass))).ToList();
        var lines = Lines(runs);
        int rule = lines.IndexOf(SectionRule.Lead + " " + UsageText.BenchRecentHeading);
        var recent = lines.Skip(rule + 2).TakeWhile(l => l.Length > 0).ToList();   // past the heading row (2026-12-06), up to the blank over the count (2027-01-01)
        Assert.Equal(10, recent.Count);
        Assert.Equal("", lines[^2]);
        Assert.StartsWith(T0.AddHours(11).ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), recent[0]);
        Assert.Equal(UsageText.BenchRunsSaved(12), lines[^1]);
    }

    /// <summary>Tests first since 2026-11-29 (In use went to the Context tab as Models, the user's ask); with no run its rule over NoRuns.</summary>
    [Fact]
    public void Tests_First_AndWithoutRunsNoRuns()
    {
        var lines = Lines([]);
        Assert.Equal([SectionRule.Lead + " " + UsageText.BenchTestsHeading, BenchText.NoRuns], lines);
        Assert.DoesNotContain(SectionRule.Lead + " " + UsageText.BenchRecentHeading, lines);
        Assert.DoesNotContain(SectionRule.Lead + " " + UsageText.ModelsHeading, lines);
    }

    // Models (2026-11-30 to 2026-12-06 at the tab's top) is the Database tab's since: SessionDatabaseStatsTests holds its rows and mark.

    [Fact]
    public void TheTab_DrawsTheLinesAsListed_TheTestsRuleFirst()
    {
        var runs = new List<BenchRun> { Run("qwen", "xhigh", T0, ("grid", BenchVerdict.Pass)) };
        var content = UsageText.BenchTab(runs, null, 100);
        using var console = new TestConsole();
        console.Profile.Width = 104;
        var drawn = ScreenPane.RenderLines(content, console, 104).Select(l => string.Concat(l.Select(s => s.Text))).ToList();
        Assert.Contains(UsageText.BenchTestsHeading, drawn[0]);
        int recent = UsageText.BenchLines(runs, null, 100).ToList().IndexOf(SectionRule.Lead + " " + UsageText.BenchRecentHeading);
        Assert.True(recent > 0);
        Assert.Contains(UsageText.BenchRecentHeading, drawn[recent]);
    }

    // ── The row cursor's stops (2026-11-28, Item #8 of the /usage cleanup) ─────────────────────────────────────────────────────────────

    private static List<string> Drawn(Spectre.Console.Rendering.IRenderable content, int width)
    {
        var console = new TestConsole();
        console.Profile.Width = width;
        console.Write(content);
        return console.Output.TrimEnd('\n').Split('\n').Select(l => l.TrimEnd()).ToList();
    }

    private static int Count(Spectre.Console.Rendering.IRenderable content, int width) => Drawn(content, width).Count;

    /// <summary>
    /// The stops land on the grid rows and the Recent runs lines and nowhere else (review 5, pass 5): measured, since a blank row draws no line
    /// and a dim note wraps at a narrow width. Each grid row's target is its model and level; each run's carries its time.
    /// </summary>
    [Theory]
    [InlineData(60)]
    [InlineData(200)]
    public void TheStops_LandOnTheGridAndRunLines_AtAnyWidth(int width)
    {
        var runs = new List<BenchRun>
        {
            Run("qwen", "low", T0, ("grid", BenchVerdict.Pass)),
            Run("gemma", null, T0.AddHours(1), ("mind", BenchVerdict.Fail)),
            Run("qwen", "high", T0.AddHours(2), ("json", BenchVerdict.Pass)),
        };
        var layout = UsageText.BenchLayout(runs, null, width, r => Count(r, width));
        var drawn = Drawn(layout.Content, width);

        int runStops = layout.Targets.Count(t => t.TestId is null);   // About the tests' stops come after (2026-12-02)
        Assert.Equal(6, runStops);   // three grid rows, three runs
        Assert.Equal(layout.Stops.Count, layout.Targets.Count);
        for (int i = 0; i < runStops; i++)
        {
            var target = layout.Targets[i];
            string line = drawn[layout.Stops[i]];
            Assert.StartsWith(new string(' ', SystemPromptSummary.BodyIndent), line, StringComparison.Ordinal);
            Assert.Contains(target.Model, line, StringComparison.Ordinal);   // short names, never cut
            if (target.At is { } at)
            {
                Assert.Contains(at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), line, StringComparison.Ordinal);
            }
        }

        Assert.Equal(3, layout.Targets.Count(t => t.At is null && t.TestId is null));
        Assert.Contains(layout.Targets, t => t.At is null && t.Model == "gemma" && t.Level is null);
        Assert.True(layout.Stops.SequenceEqual(layout.Stops.Order()), "the stops in order");
    }

    /// <summary>
    /// The stops' lines from a running count (2026-11-29, the review of 48472034's #28): the same as rendering every row before each stop
    /// again, blank rows and a wrapped dim note included, at the app's own render.
    /// </summary>
    [Theory]
    [InlineData(40)]
    [InlineData(120)]
    public void TheStops_RunningCount_IsTheRowsBeforeEach(int width)
    {
        var runs = new List<BenchRun>
        {
            Run("qwen", "low", T0, ("grid", BenchVerdict.Pass)),
            Run("gemma", null, T0.AddHours(1), ("mind", BenchVerdict.Fail)),
        };
        using var console = new TestConsole();
        console.Profile.Width = width;
        int Lines(Spectre.Console.Rendering.IRenderable r) => ScreenPane.RenderLines(r, console, width).Count;
        var layout = UsageText.BenchLayout(runs, null, width, Lines);
        var drawn = ScreenPane.RenderLines(layout.Content, console, width).Select(l => string.Concat(l.Select(s => s.Text))).ToList();

        int runStops = layout.Targets.Count(t => t.TestId is null);   // About the tests' stops come after (2026-12-02)
        Assert.Equal(4, runStops);
        for (int i = 0; i < layout.Stops.Count; i++)
        {
            Assert.Contains(layout.Targets[i].TestId ?? layout.Targets[i].Model, drawn[layout.Stops[i]], StringComparison.Ordinal);   // a test's row by its id
        }
    }

    [Fact]
    public void NoSavedRuns_NoStops()
    {
        var layout = UsageText.BenchLayout([], null, 100, r => Count(r, 100));
        Assert.All(layout.Targets, target => Assert.NotNull(target.TestId));   // only About the tests' (2026-12-02): no run to stop on
        Assert.Equal(layout.Stops.Count, layout.Targets.Count);
    }

    /// <summary>A stop deletes what it stands for: a grid row's runs at every age (<see cref="BenchGrid.SameRow"/>), or the one run.</summary>
    [Fact]
    public void AStop_MatchesItsRowsRuns_OrItsOneRun()
    {
        var old = Run("qwen", "low", T0, ("grid", BenchVerdict.Pass));
        var newer = Run("QWEN", "LOW", T0.AddDays(1), ("grid", BenchVerdict.Pass));
        var other = Run("qwen", "high", T0.AddDays(2), ("grid", BenchVerdict.Pass));

        var row = new UsageText.BenchStop("qwen", "low");
        Assert.True(row.Matches(old) && row.Matches(newer) && !row.Matches(other));
        var one = new UsageText.BenchStop("qwen", "low", T0);
        Assert.True(one.Matches(old) && !one.Matches(newer));
    }

    /// <summary>
    /// The delete-all button's can is the emoji form (2026-11-29, the user's ask): two cells by the app's count, as Windows Terminal draws it,
    /// so the space after it shows and the click span is the drawn one.
    /// </summary>
    [Fact]
    public void TheDeleteAllButton_IsTheEmojiCan_ItsCellsAsDrawn()
    {
        Assert.Equal("🗑️ delete all", UsageText.BenchDeleteAllButton);
        Assert.Equal(2 + " delete all".Length, TextCells.Width(UsageText.BenchDeleteAllButton));
        Assert.Equal("📗 export", UsageText.BenchExportButton);   // the user's pick (2026-12-29)
        Assert.Equal(2 + " export".Length, TextCells.Width(UsageText.BenchExportButton));
    }

    // ── A Tests row's runs (2027-01-01, the user's ask) ──────────────────────────────────────────────────────────────────────────────

    private static string When(BenchRun run) => run.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Every run of the row and no other, newest first, more than Recent runs' ten; the heading, the blank, the legend and the count are notes.</summary>
    [Fact]
    public void TheRunsPage_ListsEveryRunOfTheRow_NewestFirst()
    {
        var mine = Enumerable.Range(0, 14).Select(i => Run(i % 2 == 0 ? "qwen" : "QWEN", "low", T0.AddHours(i), ("grid", BenchVerdict.Pass))).ToList();
        List<BenchRun> runs = [.. mine, Run("qwen", "high", T0.AddHours(20), ("grid", BenchVerdict.Pass)), Run("gemma", "low", T0.AddHours(21), ("grid", BenchVerdict.Pass)), Run("qwen", null, T0.AddHours(22), ("json", BenchVerdict.Fail))];

        var page = UsageText.BenchRunsPage(runs, new UsageText.BenchStop("Qwen", "LOW"), 116);

        Assert.Equal(mine.AsEnumerable().Reverse(), page.Runs.OfType<BenchRun>());
        Assert.Equal(14 + 4, page.Rows.Count);
        Assert.Equal([0, 15, 16, 17], page.Notes.Order());
        Assert.All(page.Notes, n => Assert.Null(page.Runs[n]));
        Assert.Equal(["", UsageText.BenchLegend, UsageText.BenchRunsSaved(14)], page.Plain.Skip(15));
        Assert.Equal(page.Plain, page.Rows.Select(Markup.Remove));
        Assert.All(Enumerable.Range(1, 14), i => Assert.StartsWith(When(page.Runs[i]!), page.Plain[i], StringComparison.Ordinal));

        var unnamed = UsageText.BenchRunsPage(runs, new UsageText.BenchStop("qwen", null), 116);   // saved without a level
        Assert.Equal(T0.AddHours(22), Assert.Single(unnamed.Runs.OfType<BenchRun>()).At);
        Assert.Empty(UsageText.BenchRunsPage(runs, new UsageText.BenchStop("nobody", "low"), 116).Rows);
        Assert.Equal(UsageText.Label + " › Bench › qwen · on", UsageText.BenchRunsTitle("qwen", "on"));
        Assert.Equal(UsageText.Label + " › Bench › qwen · —", UsageText.BenchRunsTitle("qwen", null));
    }

    /// <summary>A mark stands under its test, a test not run is blank, a skip is a dash, a canceled run's score ends in a star; the legend names the last two only when a run has one.</summary>
    [Fact]
    public void TheRunsPage_MarksEachRunsTests_AndNamesOnlyTheMarksItHas()
    {
        var full = Run("qwen", "low", T0.AddHours(2), BenchCatalog.All.Select(t => (t.Id, t.Id == "saturation" ? BenchVerdict.Skipped : t.Id == "mind" ? BenchVerdict.Fail : BenchVerdict.Pass)).ToArray());
        var canceled = Run("qwen", "low", T0.AddHours(1), ("grid", BenchVerdict.Pass), ("rule", BenchVerdict.Pass));
        canceled.Cancelled = true;
        var one = Run("qwen", "low", T0, ("needle", BenchVerdict.Error));
        var stop = new UsageText.BenchStop("qwen", "low");

        var plain = UsageText.BenchRunsPage([one, canceled, full], stop, 116).Plain;
        char Under(string row, string id) => row[plain[0].IndexOf("  " + UsageText.BenchGridHeading(id), StringComparison.Ordinal) + 2 + (UsageText.BenchGridHeading(id).Length - 1) / 2];
        Assert.Equal(('✓', '✗', '–'), (Under(plain[1], "grid"), Under(plain[1], "mind"), Under(plain[1], "saturation")));
        Assert.Equal(('✓', ' ', ' '), (Under(plain[2], "rule"), Under(plain[2], "mind"), Under(plain[2], "saturation")));
        Assert.Equal(('!', ' '), (Under(plain[3], "needle"), Under(plain[3], "grid")));
        Assert.Matches(@"\s7/8\s\s", plain[1]);
        Assert.Matches(@"\s2/2\*\s\s", plain[2]);
        Assert.Matches(@"\s0/1\s\s", plain[3]);
        Assert.Equal("✓ pass · ✗ fail · ! error · – skipped · * canceled", plain[^2]);
        Assert.Matches(@"score\s+time\s+in t/s\s+out t/s$", plain[0]);
        Assert.DoesNotContain("qwen", string.Join("\n", plain), StringComparison.Ordinal);   // the title's

        Assert.Equal(UsageText.BenchLegend, UsageText.BenchRunsPage([one], stop, 116).Plain[^2]);
        Assert.Equal(UsageText.BenchLegend + UsageText.BenchLegendSkipped, UsageText.BenchRunsPage([one, full], stop, 116).Plain[^2]);
        Assert.Equal(UsageText.BenchLegend + UsageText.BenchLegendCanceled, UsageText.BenchRunsPage([one, canceled], stop, 116).Plain[^2]);
    }

    /// <summary>No row passes the width, from 40 to 160: narrow, what ran stands in for the marks, then the speeds go, then it is cut.</summary>
    [Fact]
    public void TheRunsPage_FitsAnyWidth()
    {
        var full = Run("qwen", "low", T0.AddHours(2), BenchCatalog.All.Select(t => (t.Id, BenchVerdict.Pass)).ToArray());
        var canceled = Run("qwen", "low", T0.AddHours(1), BenchCatalog.All.Take(8).Select(t => (t.Id, BenchVerdict.Pass)).ToArray());
        canceled.Cancelled = true;
        var stop = new UsageText.BenchStop("qwen", "low");
        for (int width = 40; width <= 160; width++)
        {
            var plain = UsageText.BenchRunsPage([canceled, full], stop, width).Plain;
            Assert.All(plain.Take(3), l => Assert.True(TextCells.Width(l) <= width, width + ": " + l));
        }

        Assert.Contains('✓', UsageText.BenchRunsPage([canceled, full], stop, 116).Plain[1]);   // a 120-column window has the marks
        var narrow = UsageText.BenchRunsPage([canceled, full], stop, 90).Plain;
        Assert.DoesNotContain('✓', narrow[1]);
        Assert.Contains("  " + BenchCatalog.AllWord + " ", narrow[1], StringComparison.Ordinal);
        Assert.DoesNotContain('*', narrow[2]);
        Assert.Contains(UsageText.BenchOutHeading, narrow[0], StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.BenchLegend, string.Join("\n", narrow), StringComparison.Ordinal);
        Assert.Equal(UsageText.BenchRunsSaved(2), narrow[^1]);
        Assert.DoesNotContain(UsageText.BenchOutHeading, UsageText.BenchRunsPage([canceled, full], stop, 46).Plain[0], StringComparison.Ordinal);
    }

    // ── A level as the model has it (2027-01-01, the user's ask) ─────────────────────────────────────────────────────────────────────

    private static BenchRun OnOff(string? reasoning, int hours, params (string Test, BenchVerdict Verdict)[] results)
    {
        var run = Run("gemma", reasoning, T0.AddHours(hours), results);
        run.Levels = [.. NeonSidekick.Llm.ReasoningChoices.OnOff.ByLevel];
        return run;
    }

    /// <summary>Gemma's medium and xhigh are one setting: one <c>on</c> row, marked as yours at on, its stop both runs; the levels go from least thinking to most.</summary>
    [Fact]
    public void TheGrid_HasOneRowForLevelsTheModelCantTellApart()
    {
        List<BenchRun> runs = [OnOff("medium", 0, ("grid", BenchVerdict.Pass)), OnOff("xhigh", 1, ("rule", BenchVerdict.Fail)), OnOff("none", 2, ("grid", BenchVerdict.Pass))];

        var rows = BenchGrid.Rows(runs);

        Assert.Equal(["none", "on"], rows.Select(r => r.Reasoning));
        Assert.Equal(["grid", "rule"], rows[1].Latest.Keys.Order());
        Assert.Contains(DrawnRow(UsageText.BenchTab(runs, ("gemma", "on"), 120), "gemma", "on"), s => s.Text.Trim() == "on" && s.Style.Decoration.HasFlag(Decoration.Bold));
        var recent = UsageText.RecentLines(runs, 120);
        Assert.Matches(@"gemma\s+on\s", recent[1].Plain);
        Assert.Equal(2, UsageText.BenchRunsPage(runs, new UsageText.BenchStop("gemma", "on"), 116).Runs.OfType<BenchRun>().Count());

        var order = new[] { "xhigh", "on", "high", "minimal", "low", "none" }.Select((l, i) => Run("m", l, T0.AddHours(i), ("grid", BenchVerdict.Pass))).ToList();
        Assert.Equal(["none", "minimal", "low", "on", "high", "xhigh"], BenchGrid.Rows(order).Select(r => r.Reasoning));
    }
}

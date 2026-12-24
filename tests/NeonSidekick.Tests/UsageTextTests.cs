using NeonSidekick.App;
using NeonSidekick.UI;
using NeonSidekick.Llm;
using NeonSidekick.Sessions;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public class UsageTextTests
{
    /// <summary>A small window, so the filled tally's last request (1,240 tokens) is a readable share of it.</summary>
    private static readonly ContextLength Window = new(4_096, ContextLengthProbe.MaxModelLenSource);

    private static TokenUsage Usage(long input, long output, int requests, double waitSeconds, double generatingSeconds, long? reasoning = null) =>
        new(input, output, input + output, requests, TimeSpan.FromSeconds(waitSeconds), TimeSpan.FromSeconds(generatingSeconds), reasoning);

    /// <summary>
    /// Three replies, the first before a /clear: the conversation and the session differ. Only the
    /// last reply's server counted its thinking, so the summed scopes carry that one report.
    /// </summary>
    private static TokenTally Filled()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(16_800, 832, 12, 5, 20.8));
        tally.EndTurn();
        tally.ResetConversation();
        tally.BeginTurn();
        tally.Add(Usage(10_798, 442, 7, 4, 11.5));
        tally.EndTurn();
        tally.BeginTurn();
        tally.Add(Usage(1_102, 138, 2, 0.8, 3, reasoning: 120));
        tally.EndTurn();
        return tally;
    }

    [Theory]
    [InlineData(0, "0 tokens")]
    [InlineData(999, "999 tokens")]
    [InlineData(1_000, "1.0k tokens")]
    [InlineData(12_480, "12.5k tokens")]
    [InlineData(999_499, "999.5k tokens")]
    [InlineData(1_234_567, "1.2M tokens")]
    public void Compact_IsPinned(long tokens, string expected)
    {
        Assert.Equal(expected, UsageText.Compact(tokens));
        Assert.Equal(expected[..^" tokens".Length], UsageText.CompactNumber(tokens));
    }

    [Fact]
    public void SpeedAndSeconds_ArePinned()
    {
        Assert.Equal("42.3 tok/s", UsageText.Speed(42.34, 1));
        Assert.Equal("42 tok/s", UsageText.Speed(42.34, 0));
        Assert.Equal("1234.6 tok/s", UsageText.Speed(1234.56, 1));
        Assert.Equal("0.8 s", UsageText.Seconds(TimeSpan.FromMilliseconds(800)));
        Assert.Equal("12.3 s", UsageText.Seconds(TimeSpan.FromMilliseconds(12_345)));
        Assert.Equal("0.0 s", UsageText.Seconds(TimeSpan.Zero));
    }

    [Fact]
    public void Percent_IsTheRoundedShare_NullWithoutAWindowOrAnythingInUse()
    {
        Assert.Null(UsageText.Percent(1_240, null));
        Assert.Null(UsageText.Percent(0, Window));
        Assert.Null(UsageText.Percent(100, new ContextLength(0, "x")));
        Assert.Equal(30, UsageText.Percent(1_240, Window));
        Assert.Equal(1, UsageText.Percent(50, Window));
        Assert.Equal(0, UsageText.Percent(1, Window));
        Assert.Equal(110, UsageText.Percent(4_500, Window));   // past a server-side trim: shown as is
        Assert.Equal("38%", UsageText.PercentText(38));
    }

    [Fact]
    public void HintPart_IsTheContextInUse_OverTheWindow_ItsShare_AndTheLastReplySpeed()
    {
        Assert.Null(UsageText.HintPart(new TokenTally(), Window));

        // One base throughout: the last request's 1,240 tokens, never the conversation's 12,480 sum.
        Assert.Equal("1.2k / 4.1k · 30% · 46 tok/s", UsageText.HintPart(Filled(), Window));
        Assert.Equal("1.2k tokens · 46 tok/s", UsageText.HintPart(Filled(), null));   // no window: the count keeps its unit
        Assert.Equal("4.6k / 151.4k · 3% · 136 tok/s", UsageText.HintPart(WithLast(4_604), new ContextLength(151_427, "x")));   // the live SGLang figures

        // The last reply said nothing: the last request still stands, with the last known speed (2026-10-26, the user's choice).
        var tally = Filled();
        tally.BeginTurn();
        tally.EndTurn();
        Assert.Equal("1.2k / 4.1k · 30% · 46 tok/s", UsageText.HintPart(tally, Window));
        Assert.Equal("1.2k tokens · 46 tok/s", UsageText.HintPart(tally, null));

        // A reply of untimed requests alone (a tool call sent whole) keeps the reply before's speed too.
        tally.BeginTurn();
        tally.Add(new TokenUsage(1_300, 200, 1_500, 1, TimeSpan.FromSeconds(0.5), TimeSpan.FromMilliseconds(4)).Judged(shown: 1));
        Assert.Equal("1.5k / 4.1k · 37% · 46 tok/s", UsageText.HintPart(tally, Window));
        Assert.DoesNotContain("tok/s", UsageText.Lines(tally)[0], StringComparison.Ordinal);   // /usage's last reply stays exact: no speed

        // A cleared conversation shows nothing until the next reply, whatever the session holds.
        tally.ResetConversation();
        Assert.Null(UsageText.HintPart(tally, Window));
        Assert.Null(UsageText.HintPart(tally, null));
    }

    /// <summary>The filled tally with one more reply whose request totals <paramref name="total"/> tokens.</summary>
    private static TokenTally WithLast(long total)
    {
        var tally = Filled();
        tally.BeginTurn();
        tally.Add(Usage(total - 150, 150, 1, 0.5, 1.1));
        tally.EndTurn();
        return tally;
    }

    [Fact]
    public void Lines_ArePinned()
    {
        // The context line left them (2026-11-27): ContextLines' headline covers it.
        Assert.Equal([UsageText.NothingCounted], UsageText.Lines(new TokenTally()));

        Assert.Equal(
        [
            "Tokens — last reply: 1,240 (1,102 in, 138 out, 120 thinking, 2 requests) · 0.8 s to first token · 46.0 tok/s",
            // The aggregates' wait is per request (4.8 s over 9), their speed over every request's streaming. This run and this session
            // (2026-11-30, Item #10: since launch gone) agree, so one line.
            "Tokens — this run · this session (every request summed): 12,480 (11,900 in, 580 out, 120 thinking, 9 requests) · 0.5 s to first token · 40.0 tok/s",
        ], UsageText.Lines(Filled()));
    }

    [Fact]
    public void Lines_NameTheRepliesWithoutAReport()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        tally.BeginTurn();
        tally.EndTurn();

        Assert.Equal(
        [
            "(last reply: no usage reported)",
            "Tokens — this run · this session (every request summed): 120 (100 in, 20 out, 1 request) · 0.5 s to first token · 20.0 tok/s",
            "(1 reply reported no usage)",
        ], UsageText.Lines(tally));

        tally.BeginTurn();
        tally.EndTurn();
        tally.BeginTurn();
        tally.EndTurn();
        Assert.Equal("(3 replies reported no usage)", UsageText.Lines(tally)[^1]);
    }

    [Fact]
    public void ASkillLearningReflection_IsARowUnderTheLaunchSection_OnlyOnceOneRan()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        Assert.DoesNotContain(UsageText.Lines(tally), l => l.StartsWith("skill learning", StringComparison.Ordinal));

        tally.AddLearning(Usage(3000, 120, 2, 0.5, 1), requests: 2);

        Assert.Equal("2 requests · 3,120 tokens (in the totals)", UsageText.LearningValue(tally));
        Assert.Equal("skill learning: 2 requests · 3,120 tokens (in the totals)", UsageText.Lines(tally)[^1]);
        Assert.Contains(UsageText.Lines(tally), l => l.StartsWith("Tokens — this run · this session (every request summed): 3,240 (3,100 in, 140 out, 3 requests)", StringComparison.Ordinal));

        string[] lines = Tab(tally);
        // The Side runs section's row (2026-11-29; Other runs from 2026-11-27, the launch section's until then), the tab's last.
        Assert.Equal(Head(UsageText.SideRunsHeading, width: 100), lines[^3]);
        Assert.Equal("  " + UsageText.LearningLabel + new string(' ', SlashCommands.HelpColumnGap) + "2 requests · 3,120 tokens (in the totals)", lines.Last(l => l.Length > 0));

        var one = new TokenTally();
        one.AddLearning(TokenUsage.Zero, requests: 1);
        Assert.Equal("1 request · 0 tokens (in the totals)", UsageText.LearningValue(one));
    }

    /// <summary>
    /// Side runs names every side request (2026-11-29, the user's picks): the ones in the totals in order, each once counted, with the
    /// note; then the apart rows, the advisors and the bots each with a row a run under their total.
    /// </summary>
    [Fact]
    public void SideRuns_NameEverySideRequest_InOrder_AndEachAdvisorAndBot()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        tally.AddReview(Usage(2000, 410, 1, 0.5, 1), SideRequest.CategorySuggestions);
        tally.AddCompaction(Usage(9000, 860, 1, 0.5, 1));
        tally.AddCompaction(null);   // a prune: no request
        tally.AddReview(Usage(30000, 1200, 1, 0.5, 1), SideRequest.RalphReviewer);
        tally.AddReview(Usage(1000, 200, 1, 0.5, 1), SideRequest.RalphReviewer);
        tally.AddAdvisors(Usage(24000, 1300, 2, 0.5, 11), 2, "Coder", "qwen3.8-27b", "high");
        tally.AddAdvisors(Usage(16000, 587, 1, 0.5, 1), 1, "critic", "gemma-4-31b", null);
        tally.AddBots(Usage(500, 50, 1, 0.5, 1), 1, "neon", "qwen3.8-27b", "medium");
        tally.AddBots(Usage(500, 50, 1, 0.5, 1), 1, "neon", "qwen3.8-27b", "medium");

        var lines = UsageText.Lines(tally).ToList();
        int at = lines.IndexOf("compaction: 1 request · 9,860 tokens (in the totals)");
        Assert.True(at > 0, string.Join("\n", lines));
        Assert.Equal("ralph reviewer: 2 requests · 32,400 tokens (in the totals)", lines[at + 1]);
        Assert.Equal("category suggestions: 1 request · 2,410 tokens (in the totals)", lines[at + 2]);
        Assert.StartsWith("botchat: 2 requests", lines[at + 3]);
        Assert.Equal("  neon: qwen3.8-27b · medium · 2 requests · 1,000 in · 100 out · 50 tok/s", lines[at + 4]);
        Assert.StartsWith("advisors: 3 requests", lines[at + 5]);
        Assert.Equal("  Coder: qwen3.8-27b · high · 2 requests · 24,000 in · 1,300 out · 118 tok/s", lines[at + 6]);
        Assert.Equal("  critic: gemma-4-31b · 1 request · 16,000 in · 587 out · 587 tok/s", lines[at + 7]);
        Assert.DoesNotContain(lines, l => l.StartsWith("skill drafts", StringComparison.Ordinal));   // none counted

        var sections = UsageText.Sections(tally, null).Sections;
        Assert.Contains(sections.SelectMany(s => s.Rows), r => r.Label == UsageText.CompactionLabel);
        Assert.Contains(sections.SelectMany(s => s.Rows), r => r.Label == UsageText.SubRowIndent + "Coder");
    }

    [Fact]
    public void Rows_ArePinned()
    {
        Assert.Equal(
        [
            ("Total", "1,240"), ("Prompt", "1,102"), ("Completion", "138"), (UsageText.ThinkingRowLabel, "120"), ("Requests", "2"),
            ("Time to first token", "0.8 s"), ("Speed", "46.0 tok/s"),
        ], UsageText.Rows(Usage(1_102, 138, 2, 0.8, 3, reasoning: 120), averaged: false));

        // An aggregate's wait is per request (2026-09-17): 3 s over 4 requests; no speed when nothing streamed.
        Assert.Equal(
        [
            ("Total", "100"), ("Prompt", "100"), ("Completion", "0"), (UsageText.ThinkingRowLabel, "—"), ("Requests", "4"),
            ("Time to first token", "0.8 s"),
        ], UsageText.Rows(Usage(100, 0, 4, 3, 0), averaged: true));

        // The Thinking row is always there: a dash when no request reported a count, 0 when thinking was off.
        Assert.Equal(
        [
            ("Total", "100"), ("Prompt", "100"), ("Completion", "0"), (UsageText.ThinkingRowLabel, "—"), ("Requests", "1"),
            ("Time to first token", "0.5 s"),
        ], UsageText.Rows(Usage(100, 0, 1, 0.5, 0), averaged: true));
        Assert.Contains((UsageText.ThinkingRowLabel, "0"), UsageText.Rows(Usage(100, 4, 1, 0.5, 1, reasoning: 0), averaged: true));

        // An aggregate with nothing counted (the conversation after /clear) has no wait to average.
        Assert.DoesNotContain(UsageText.Rows(TokenUsage.Zero, averaged: true), row => row.Label == "Time to first token");
    }

    [Fact]
    public void ContextRows_ArePinned()
    {
        Assert.Equal([("Window", "unknown")], UsageText.ContextRows(new TokenTally(), null));
        Assert.Equal([("Window", "4,096")], UsageText.ContextRows(new TokenTally(), Window));
        Assert.Equal([("Window", "unknown"), ("In use", "1,240")], UsageText.ContextRows(Filled(), null));
        Assert.Equal([("Window", "4,096"), ("In use", "1,240"), ("Used", "30%")], UsageText.ContextRows(Filled(), Window));

        // /clear: the history went, so did the context in use; the window stays.
        var cleared = Filled();
        cleared.ResetConversation();
        Assert.Equal([("Window", "4,096")], UsageText.ContextRows(cleared, Window));
    }

    /// <summary>A section's rule as the tab draws it at <paramref name="width"/> (2026-10-10, the user's ask): the label, its note after a run of rule, the rule to the edge.</summary>
    private static string Head(string label, string note = "", int width = 80)
    {
        string text = "── " + label + (note.Length > 0 ? " ── " + note : "");
        return text + " " + new string(ScreenPane.RuleGlyph, width - TextCells.Width(text) - 1);
    }

    /// <summary>
    /// The Tokens section (2026-11-27, plan C4): one table of the scopes, This run only after a restore (2026-12-24), matched by label, each scope's value right-aligned under its head,
    /// one label width.
    /// </summary>
    [Fact]
    public void TheTokensTable_HasAColumnPerScope_ARowPerLabel()
    {
        var tally = Filled();
        string[] lines = Tab(tally);
        int rule = Array.IndexOf(lines, Head(UsageText.TokensHeading, width: 100));
        Assert.True(rule > 0);

        string heads = lines[rule + 1];
        int last = heads.IndexOf(UsageText.LastReplyColumn, StringComparison.Ordinal);
        int session = heads.IndexOf(UsageText.ThisSessionColumn, StringComparison.Ordinal);
        Assert.True(last > 0 && session > last, heads);
        Assert.DoesNotContain(lines, l => l.Contains(UsageText.ThisRunColumn, StringComparison.Ordinal));   // nothing restored: it would repeat This session

        var labels = UsageText.Rows(tally.WholeSession, averaged: true).Select(r => r.Label).ToList();
        for (int i = 0; i < labels.Count; i++)
        {
            string row = lines[rule + 2 + i];
            Assert.StartsWith("  " + labels[i], row, StringComparison.Ordinal);
            string value = UsageText.Rows(tally.WholeSession, averaged: true)[i].Value;
            Assert.EndsWith(value, row, StringComparison.Ordinal);
            Assert.Equal(session + UsageText.ThisSessionColumn.Length, row.Length);   // right-aligned under its head
        }

        string total = lines[rule + 2];
        Assert.True(total.IndexOf("1,240", StringComparison.Ordinal) < total.IndexOf("12,480", StringComparison.Ordinal));
        Assert.DoesNotContain("30,112", total, StringComparison.Ordinal);   // Since launch went on 2026-11-30 (Item #10)
    }

    /// <summary>
    /// With nothing counted the top and the breakdown show, then the Tokens rule over <see cref="UsageText.NothingCounted"/>, no Trend or Records
    /// (2026-11-27); an unreported last reply leaves its column blank and says so under the table, as the conversation's count of them.
    /// </summary>
    [Fact]
    public void TheTab_SaysNothingCounted_AndNamesTheRepliesWithoutAReport()
    {
        string[] empty = Tab(new TokenTally());
        int rule = Array.IndexOf(empty, Head(UsageText.TokensHeading, width: 100));
        Assert.True(rule > 0);
        Assert.Equal("  " + UsageText.NothingCounted, empty[rule + 1]);
        Assert.DoesNotContain(empty, l => l.StartsWith("── " + UsageText.TrendHeading, StringComparison.Ordinal));
        Assert.DoesNotContain(empty, l => l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal));
        Assert.StartsWith("  " + UsageText.MeterFull, empty[0], StringComparison.Ordinal);   // the meter first, no rule

        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        tally.BeginTurn();
        tally.EndTurn();

        string[] lines = Tab(tally);
        Assert.Contains("  " + UsageText.ScopeNote(UsageText.LastReplyColumn, UsageText.NoReportNote), lines);
        Assert.Contains("  " + UsageText.ScopeNote(UsageText.ThisSessionColumn, "1 reply reported no usage"), lines);
        int tokens = Array.IndexOf(lines, Head(UsageText.TokensHeading, width: 100));
        string heads = lines[tokens + 1];
        string total = lines[tokens + 2];
        int lastEnd = heads.IndexOf(UsageText.LastReplyColumn, StringComparison.Ordinal) + UsageText.LastReplyColumn.Length;
        Assert.Equal(UsageText.NoFigureCell, total[(lastEnd - UsageText.LastReplyColumn.Length)..lastEnd].Trim());   // the last reply's cell a dash (2026-11-30)
        Assert.Equal('—', total[lastEnd - 1]);   // right-aligned under its heading
        Assert.Contains("  " + UsageText.ThinkingRowLabel, lines.Skip(tokens).First(l => l.StartsWith("  " + UsageText.ThinkingRowLabel, StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.EndsWith("—", lines.Skip(tokens).First(l => l.StartsWith("  " + UsageText.ThinkingRowLabel, StringComparison.Ordinal)), StringComparison.Ordinal);   // no request counted its thinking
    }

    /// <summary>The merged tab at <paramref name="width"/> on the shared facts, its lines' padding trimmed.</summary>
    private static string[] Tab(TokenTally tally, IReadOnlyList<ReplyPoint>? replies = null, ModelBests? bests = null, string? model = null, int width = 100)
    {
        using var console = new TestConsole();
        console.Profile.Width = width;
        console.Write(UsageText.StatisticsTab(tally, UsageContextTests.Facts(UsageContextTests.Window), replies ?? tally.Replies, bests ?? ModelBests.None, model, width));
        return Lines(console);
    }

    private static ReplyPoint Point(int number, double? speed = 100, double? first = 0.5, long? context = 1_000, long? output = 200, string? model = "qwen", bool marked = false,
        bool seeded = false, bool unsaved = false) =>
        new(model, speed, first is { } s ? TimeSpan.FromSeconds(s) : null, context, output, null, marked, number, seeded, unsaved);

    /// <summary>
    /// The trend as a table (2026-11-28, Item #16, the user's pick over the sparklines): none under two replies; a header of reply numbers, a
    /// row per measure with bare figures, — for a reply with none, ┆ before a compaction and │ at a model change, and a line naming the marks.
    /// </summary>
    [Fact]
    public void TheTrend_IsATable_MarksAModelChangeAndACompaction_AndKeepsTheNewestThatFit()
    {
        Assert.Empty(UsageText.TrendLines([Point(1)]));
        var replies = new List<ReplyPoint> { Point(1, speed: 100), Point(2, speed: 120), Point(3, speed: 90, marked: true), Point(4, speed: 80, model: "other"), Point(5, speed: null) };
        var lines = UsageText.TrendLines(replies);

        Assert.Equal(6, lines.Count);
        Assert.Equal("trend (5 replies): 1, 2 ┆ 3 │ 4 │ 5", lines[0]);   // back to qwen at 5
        Assert.Equal(UsageText.TrendSpeedLabel.ToLowerInvariant() + ": 100, 120 ┆ 90 │ 80 │ —", lines[1]);
        Assert.Equal("first token (s): 0.5, 0.5 ┆ 0.5 │ 0.5 │ 0.5", lines[2]);
        Assert.Equal("output: 200, 200 ┆ 200 │ 200 │ 200", lines[4]);
        Assert.Equal(UsageText.CompactedNote + " · " + UsageText.ModelSwitchNote, lines[5]);
        Assert.Equal("┆ compacted", UsageText.CompactedNote);   // the marks only (2026-11-30, Item #11)
        Assert.Equal("│ model switch", UsageText.ModelSwitchNote);

        // At a narrow width the pane keeps the newest and says how many of how many.
        var many = Enumerable.Range(1, 100).Select(i => Point(i, speed: i)).ToList();
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        string[] tab = Tab(tally, replies: many, width: 60);
        int at = Array.FindIndex(tab, l => l.StartsWith("── " + UsageText.TrendHeading, StringComparison.Ordinal));
        string rule = tab[at];
        Assert.Contains("last ", rule, StringComparison.Ordinal);
        Assert.Contains(" of 100", rule, StringComparison.Ordinal);
        Assert.All(tab, l => Assert.True(TextCells.Width(l) <= 60, l));
        Assert.EndsWith("100", tab[at + 1].TrimEnd(), StringComparison.Ordinal);   // the header ends with the newest
        Assert.Equal(UsageText.Plural(31, "reply", "replies"), UsageText.TrendCount(31, 31));

        // The count is the conversation's, past the points the cap dropped.
        var dropped = Enumerable.Range(51, 50).Select(i => Point(i, speed: i)).ToList();
        string droppedRule = Tab(tally, replies: dropped, width: 60).Single(l => l.StartsWith("── " + UsageText.TrendHeading, StringComparison.Ordinal));
        Assert.Contains(" of 100", droppedRule, StringComparison.Ordinal);
    }

    /// <summary>
    /// The table's columns line up (2026-11-28, the user's question): measured in cells, each column's right edge is one cell on all five rows,
    /// with a — in one, a mark before it, and a five-digit Output beside one-digit figures; a column is as wide as its own widest cell.
    /// </summary>
    [Fact]
    public void TheTrendTable_RightAlignsEachColumn_OnEveryRow()
    {
        var replies = new List<ReplyPoint> { Point(1, speed: 9, output: 12_345), Point(2, speed: null, output: 7, marked: true), Point(3, speed: 8, output: 6) };
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        string[] tab = Tab(tally, replies: replies, width: 100);
        int at = Array.FindIndex(tab, l => l.StartsWith("── " + UsageText.TrendHeading, StringComparison.Ordinal));
        var rows = tab.Skip(at + 1).Take(5).ToArray();
        Assert.StartsWith("  " + UsageText.TrendSpeedLabel, rows[1], StringComparison.Ordinal);
        Assert.Equal(UsageText.CompactedNote, tab[at + 6].Trim());

        // Each column's right edge: the cell after its last character, the same on every row.
        static int[] Edges(string row)
        {
            var edges = new List<int>();
            int cells = 0;
            for (int i = 0; i < row.Length; i++)
            {
                cells += TextCells.Width(row[i]);
                bool figure = row[i] is not ' ' and not UsageText.CompactedMark and not UsageText.ModelChangeMark;
                bool next = i + 1 < row.Length && row[i + 1] is not ' ';
                if (figure && !next && cells > 2 + UsageText.TrendFirstTokenLabel.Length)   // past the label column
                {
                    edges.Add(cells);
                }
            }

            return [.. edges];
        }

        var header = Edges(rows[0]);
        Assert.Equal(3, header.Length);
        Assert.All(rows, r => Assert.Equal(header, Edges(r)));
        Assert.Contains("12,345", rows[4], StringComparison.Ordinal);
        Assert.Contains("  ┆ ", rows[1], StringComparison.Ordinal);
        // The long Output widens only its own column: the third is its own widest cell (the context) past the gap.
        Assert.Equal(2 + UsageText.CompactNumber(1_000).Length, header[2] - header[1]);
    }

    /// <summary>
    /// Records over this conversation's replies (2026-11-27, the last-3 review's #8, #10, #15, #18, #36, #38, #39): another model's reply (or a
    /// bot's) holds no record in the conversation column; an unsaved reply's output adds to the model's written total; a reply past the
    /// saved any-model best takes it; a model with no saved best gets its column; a restored record is starred, never "new"; a plain line with
    /// no figure says "none yet".
    /// </summary>
    [Fact]
    public void TheRecords_FoldInThisConversation_AndCountOnlyTheModelsOwnReplies()
    {
        var mine = new ModelBest("qwen", 150, 6_120, 14_800, 128_000, 5_000);
        var bests = new ModelBests(mine, (412, "tiny"), (6_120, "qwen"), (14_800, 128_000, "qwen"), 9_000);

        // Another model's faster reply isn't the conversation's record for qwen.
        var cells = UsageText.RecordCells([Point(1, speed: 100), Point(2, speed: 500, model: "bot")], bests, "qwen");
        var fastest = cells.Single(c => c.Label == UsageText.FastestLabel);
        Assert.StartsWith("100 tok/s", fastest.Conversation, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.RecordStar, fastest.Conversation, StringComparison.Ordinal);
        Assert.Equal("500 tok/s · bot", fastest.Any);   // any model's from every reply, its own model holding it

        // An unsaved reply's output is added to the model's and any model's written; a saved one's is in the store's sums already.
        var written = UsageText.RecordCells([Point(1, output: 1_000, unsaved: true), Point(2, output: 500)], bests, "qwen").Single(c => c.Label == UsageText.WrittenLabel);
        Assert.StartsWith(UsageText.CompactNumber(6_000) + " tokens", written.Model, StringComparison.Ordinal);
        Assert.StartsWith(UsageText.CompactNumber(10_000) + " tokens", written.Any, StringComparison.Ordinal);

        // A restored best is starred in the conversation's column only; a live one in the model's too (2026-11-28: the star right after
        // the figure, no "new").
        var seeded = UsageText.RecordCells([Point(1, speed: 187, seeded: true)], bests, "qwen").Single(c => c.Label == UsageText.FastestLabel);
        Assert.Equal("187 tok/s " + UsageText.RecordStar + " · " + UsageText.ReplyRef(1), seeded.Conversation);
        Assert.Equal("187 tok/s", seeded.Model);
        var live = UsageText.RecordCells([Point(1, speed: 187)], bests, "qwen").Single(c => c.Label == UsageText.FastestLabel);
        Assert.Equal("187 tok/s " + UsageText.RecordStar, live.Model);

        // A model with no saved best yet gets its column from the conversation.
        var others = ModelBests.Of([new ModelBest("tiny", 412, 100, 10, null, 100)], "qwen");
        Assert.Null(others.ThisModel);
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        string[] tab = Tab(tally, [Point(1, speed: 90), Point(2, speed: 95)], others, "qwen", 140);
        string heads = tab[Array.FindIndex(tab, l => l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal)) + 1];
        Assert.Contains(UsageText.ThisModelColumn, heads, StringComparison.Ordinal);

        // A plain line with no figure for the conversation.
        var lines = UsageText.RecordLines([Point(1, speed: null)], bests, "qwen");
        Assert.StartsWith(UsageText.FastestLabel.ToLowerInvariant() + ": " + UsageText.NoRecordYet, lines[0], StringComparison.Ordinal);
        Assert.Equal("none yet", UsageText.NoRecordYet);
        // No store: nothing folded in.
        Assert.Same(ModelBests.None, UsageText.Merged([Point(1)], ModelBests.None, "qwen"));
    }

    /// <summary>
    /// A restored conversation with nothing counted since launch (2026-11-27, the last-3 review's #27): its trend and records show, the Tokens
    /// rule over "nothing counted" between them; with no replies either, "nothing counted" alone.
    /// </summary>
    [Fact]
    public void ARestoredConversation_ShowsItsTrendAndRecords_BeforeAnythingIsCounted()
    {
        var tally = new TokenTally();
        tally.SeedReplies([Point(1, speed: 100), Point(2, speed: 120)]);
        var bests = new ModelBests(new ModelBest("qwen", 150, 6_120, 14_800, 128_000, 5_000), (150, "qwen"), (6_120, "qwen"), (14_800, 128_000, "qwen"), 5_000);

        string[] tab = Tab(tally, bests: bests, model: "qwen");

        Assert.Contains(tab, l => l.StartsWith("── " + UsageText.TrendHeading, StringComparison.Ordinal));
        Assert.Contains(tab, l => l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal));
        Assert.Contains(tab, l => l.Trim() == UsageText.NothingCounted);

        string[] empty = Tab(new TokenTally());
        Assert.DoesNotContain(empty, l => l.StartsWith("── " + UsageText.TrendHeading, StringComparison.Ordinal) || l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal));
        Assert.Contains(empty, l => l.Trim() == UsageText.NothingCounted);
    }

    /// <summary>
    /// Records (2026-11-27): this conversation's bests beside the model's and any model's; ★ when the conversation holds the model's best, "★ new"
    /// in its column; the any-model column only when it says something else; two columns when narrow.
    /// </summary>
    [Fact]
    public void TheRecords_StarTheModelsBest_AndShowAnyModelOnlyWhenItDiffers()
    {
        var replies = new List<ReplyPoint> { Point(1, speed: 120, output: 300), Point(2, speed: 187, output: 2_914, first: 6.2, context: 52_000) };
        var mine = new ModelBest("qwen", 150, 6_120, 14_800, 128_000, 1_200_000);
        var bests = new ModelBests(mine, (412, "tiny"), (6_120, "qwen"), (14_800, 128_000, "qwen"), 1_500_000);
        var cells = UsageText.RecordCells(replies, bests, "qwen");

        var fastest = cells.Single(c => c.Label == UsageText.FastestLabel);
        Assert.Equal("187 tok/s " + UsageText.RecordStar + " · " + UsageText.ReplyRef(2), fastest.Conversation);
        Assert.Equal("187 tok/s " + UsageText.RecordStar, fastest.Model);
        Assert.EndsWith("tiny", fastest.Any, StringComparison.Ordinal);
        var longest = cells.Single(c => c.Label == UsageText.LongestLabel);
        Assert.DoesNotContain(UsageText.RecordStar, longest.Conversation, StringComparison.Ordinal);   // 2,914 short of the model's 6,120
        Assert.Contains(UsageText.Pages(3_214), cells.Single(c => c.Label == UsageText.WrittenLabel).Conversation, StringComparison.Ordinal);
        Assert.Equal("≈ 5 pages", UsageText.Pages(3_214));

        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        string[] wide = Tab(tally, replies, bests, "qwen", 140);
        string heads = wide[Array.FindIndex(wide, l => l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal)) + 1];
        Assert.Contains(UsageText.ThisModelColumn, heads, StringComparison.Ordinal);
        Assert.Contains(UsageText.AnyModelColumn, heads, StringComparison.Ordinal);
        Assert.Equal("── " + UsageText.RecordsHeading + " ", wide[Array.FindIndex(wide, l => l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal))][..(UsageText.RecordsHeading.Length + 4)]);
        Assert.DoesNotContain(wide, l => l.Contains("all time", StringComparison.Ordinal));   // the rule's note went (2026-11-28)

        // Every best this model's, the written sums one: the any-model column says nothing new.
        var same = new ModelBests(mine, (150, "qwen"), (6_120, "qwen"), (14_800, 128_000, "qwen"), 1_200_000);
        string[] alone = Tab(tally, replies, same, "qwen", 140);
        Assert.DoesNotContain(UsageText.AnyModelColumn, alone[Array.FindIndex(alone, l => l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal)) + 1], StringComparison.Ordinal);

        // Narrow: fewer columns, the conversation's kept.
        string[] narrow = Tab(tally, replies, bests, "qwen", 70);
        string narrowHeads = narrow[Array.FindIndex(narrow, l => l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal)) + 1];
        Assert.Contains(UsageText.ThisSessionColumn, narrowHeads, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.AnyModelColumn, narrowHeads, StringComparison.Ordinal);

        // The plain lines: the all-time parts only with saved figures.
        Assert.Contains("this model ", UsageText.RecordLines(replies, bests, "qwen")[0], StringComparison.Ordinal);
        Assert.DoesNotContain("this model", UsageText.RecordLines(replies, ModelBests.None, "qwen")[0], StringComparison.Ordinal);
        Assert.Empty(UsageText.RecordLines([], ModelBests.None, "qwen"));
    }

    /// <summary>The rendered rows with the grid's column padding trimmed off.</summary>
    private static string[] Lines(TestConsole console) => console.Output.Split('\n').Select(l => l.TrimEnd()).ToArray();

    [Fact]
    public void Lines_DropTheSpeed_WhenNothingWasGenerated()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 0, 1, 0.5, 0));
        tally.EndTurn();

        // One reply: the three scopes agree, so one line (2026-11-28), with no "summed" note since a reply's own figures aren't summed.
        Assert.Equal(
        [
            "Tokens — last reply · this run · this session: 100 (100 in, 0 out, 1 request) · 0.5 s to first token",
        ], UsageText.Lines(tally));
    }

    [Fact]
    public void BusyHintPart_LastKnown_IsTheHintPartShape_WithTheSpeedCarriedIntoTheNextTurn()
    {
        var streaming = new StreamMeter.Reading(true, 500, 40);
        Assert.Null(UsageText.BusyHintPart(new TokenTally(), Window, MidTurnUsage.LastKnown, streaming));

        var tally = Filled();
        Assert.Equal("1.2k / 4.1k · 30% · 46 tok/s", UsageText.BusyHintPart(tally, Window, MidTurnUsage.LastKnown, streaming));

        // The next turn has begun: both keep the last known speed (the idle part since 2026-10-26).
        tally.BeginTurn();
        Assert.Equal("1.2k / 4.1k · 30% · 46 tok/s", UsageText.HintPart(tally, Window));
        Assert.Equal("1.2k / 4.1k · 30% · 46 tok/s", UsageText.BusyHintPart(tally, Window, MidTurnUsage.LastKnown, streaming));
        Assert.Equal("1.2k tokens · 46 tok/s", UsageText.BusyHintPart(tally, null, MidTurnUsage.LastKnown, streaming));
    }

    [Fact]
    public void TheParts_AreTheHintRowsFiguresApart_EachMarkedWhenEstimated_AndJoinToTheRow()
    {
        var tally = Filled();

        var idle = UsageText.HintParts(tally, Window)!;
        Assert.Equal(("1.2k / 4.1k", "30%", "46 tok/s"), (idle.Tokens, idle.Percent, idle.Speed));
        Assert.Equal(UsageText.HintPart(tally, Window), idle.Joined);

        var unknown = UsageText.HintParts(tally, null)!;
        Assert.Equal(("1.2k tokens", (string?)null), (unknown.Tokens, unknown.Percent));
        Assert.Equal(UsageText.HintPart(tally, null), unknown.Joined);
        Assert.Null(UsageText.HintParts(new TokenTally(), Window));

        var live = new StreamMeter.Reading(true, 500, 40);
        var estimate = UsageText.BusyHintParts(tally, Window, MidTurnUsage.Estimate, live)!;
        Assert.Equal(("1.7k / 4.1k", "42%", "40 tok/s"), (estimate.Tokens, estimate.Percent, estimate.Speed));
        Assert.Equal(UsageText.BusyHintPart(tally, Window, MidTurnUsage.Estimate, live), estimate.Joined);
        Assert.Equal(UsageText.BusyHintPart(tally, Window, MidTurnUsage.LastKnown, live), UsageText.BusyHintParts(tally, Window, MidTurnUsage.LastKnown, live)!.Joined);
        Assert.Equal("46 tok/s", UsageText.BusyHintParts(tally, Window, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 1, null))!.Speed);   // no rate yet: the last known, unmarked
    }

    [Fact]
    public void TokensPerSecond_IsTheBusyRowsSpeed_TheLiveRateEvenWhileHidden()
    {
        // TOKS (2026-12-05, the user's ask): the busy row's speed from one place.
        var tally = Filled();
        var live = new StreamMeter.Reading(true, 500, 40);
        Assert.Equal(46, UsageText.TokensPerSecond(tally, MidTurnUsage.Estimate, StreamMeter.Reading.Idle)!.Value, 0);   // the last known
        Assert.Equal((double?)40, UsageText.TokensPerSecond(tally, MidTurnUsage.Estimate, live));   // the live rate
        Assert.Equal(46, UsageText.TokensPerSecond(tally, MidTurnUsage.LastKnown, live)!.Value, 0);   // last-known takes no live rate
        Assert.Equal(46, UsageText.TokensPerSecond(tally, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 1, null))!.Value, 0);   // no rate yet
        Assert.Equal("40 tok/s", UsageText.BusyHintParts(tally, Window, MidTurnUsage.Estimate, live)!.Speed);   // the row's own

        tally.HideFromHint();   // a connect: the old model's speed goes, the new one's live rate shows
        Assert.Null(UsageText.TokensPerSecond(tally, MidTurnUsage.Estimate, StreamMeter.Reading.Idle));
        Assert.Equal((double?)40, UsageText.TokensPerSecond(tally, MidTurnUsage.Estimate, live));
        Assert.Null(UsageText.TokensPerSecond(new TokenTally(), MidTurnUsage.Estimate, StreamMeter.Reading.Idle));   // never ran
    }

    [Fact]
    public void FirstTokenWait_IsTheLastKnownWait_NullWhileHidden()
    {
        // TTFT (2026-12-06, the user's ask): the tally's last known wait, none while a connect hides the figures, none before any request.
        var tally = new TokenTally();
        Assert.Null(UsageText.FirstTokenWait(tally));
        tally.Add(new TokenUsage(10, 5, 15, 1, TimeSpan.FromMilliseconds(700), TimeSpan.FromSeconds(1)));
        Assert.Equal(TimeSpan.FromMilliseconds(700), UsageText.FirstTokenWait(tally));
        tally.HideFromHint();
        Assert.Null(UsageText.FirstTokenWait(tally));
        tally.Add(new TokenUsage(10, 5, 15, 1, TimeSpan.FromMilliseconds(300), TimeSpan.FromSeconds(1)));
        Assert.Equal(TimeSpan.FromMilliseconds(300), UsageText.FirstTokenWait(tally));
    }

    [Fact]
    public void UsageParts_Without_DropsWhatThePerfBarShows_NeverTheTokens()
    {
        // 2026-12-05, the user's ask: no figure twice.
        var parts = UsageText.HintParts(Filled(), Window)!;
        Assert.Equal("1.2k / 4.1k · 30% · 46 tok/s", parts.Joined);
        Assert.Equal("1.2k / 4.1k · 46 tok/s", parts.Without(percent: true, speed: false).Joined);
        Assert.Equal("1.2k / 4.1k · 30%", parts.Without(percent: false, speed: true).Joined);
        Assert.Equal("1.2k / 4.1k", parts.Without(percent: true, speed: true).Joined);
        Assert.Equal(parts.Joined, parts.Without(false, false).Joined);
    }

    [Fact]
    public void ContextPercent_IsTheStatusBarsShare_ZeroWithNothing_NullWithoutAWindow()
    {
        // The performance bar's CTX (2026-11-21, the user's ask): the busy row's share, from the same figure.
        var tally = Filled();
        var idle = StreamMeter.Reading.Idle;
        Assert.Equal(30, UsageText.ContextPercent(tally, Window, MidTurnUsage.LastKnown, idle));
        Assert.Equal(30, UsageText.ContextPercent(tally, Window, MidTurnUsage.Estimate, idle));   // idle: no estimate

        var live = new StreamMeter.Reading(true, 500, 40);
        Assert.Equal(30, UsageText.ContextPercent(tally, Window, MidTurnUsage.LastKnown, live));   // last known: moves at a report
        Assert.Equal(42, UsageText.ContextPercent(tally, Window, MidTurnUsage.Estimate, live));    // estimate: known plus the chunks
        Assert.Equal(UsageText.ContextPercent(tally, Window, MidTurnUsage.Estimate, live) + "%",
            UsageText.BusyHintParts(tally, Window, MidTurnUsage.Estimate, live)!.Percent);

        Assert.Null(UsageText.ContextPercent(tally, null, MidTurnUsage.LastKnown, idle));   // the window unknown: left out
        Assert.Equal(0, UsageText.ContextPercent(new TokenTally(), Window, MidTurnUsage.LastKnown, idle));   // nothing in use

        // After a connect the figure stays: the history crossed over, and the meter shows no speed.
        tally.HideFromHint();
        Assert.Null(UsageText.BusyHintParts(tally, Window, MidTurnUsage.LastKnown, idle));
        Assert.Equal(UsageText.Percent(tally.LastRequest.Total, Window), UsageText.ContextPercent(tally, Window, MidTurnUsage.LastKnown, idle));
    }

    [Fact]
    public void BusyHintPart_Estimate_AddsTheStreamedChunks_Unmarked_AndFallsBackOutsideAStream()
    {
        var tally = Filled();

        // The last request's 1,240 plus 500 chunks, at the chunks' rate; unmarked since 2026-12-05 (the user's ask: every figure was marked ~).
        Assert.Equal("1.7k / 4.1k · 42% · 40 tok/s", UsageText.BusyHintPart(tally, Window, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 500, 40)));
        Assert.Equal("1.7k tokens · 40 tok/s", UsageText.BusyHintPart(tally, null, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 500, 40)));
        // One chunk in, no rate yet: the context estimated, the last known speed (2026-10-26).
        Assert.Equal("1.2k / 4.1k · 30% · 46 tok/s", UsageText.BusyHintPart(tally, Window, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 1, null)));
        Assert.Equal("12 tokens", UsageText.BusyHintPart(new TokenTally(), null, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 12, null)));   // none known
        // The very first request of a conversation estimates from nothing.
        Assert.Equal("12 tokens · 6 tok/s", UsageText.BusyHintPart(new TokenTally(), null, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 12, 6)));

        // The prefill (no chunk yet) and between requests: the last known figures, unmarked.
        Assert.Equal("1.2k / 4.1k · 30% · 46 tok/s", UsageText.BusyHintPart(tally, Window, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 0, null)));
        Assert.Equal("1.2k / 4.1k · 30% · 46 tok/s", UsageText.BusyHintPart(tally, Window, MidTurnUsage.Estimate, StreamMeter.Reading.Idle));
        Assert.Null(UsageText.BusyHintPart(new TokenTally(), Window, MidTurnUsage.Estimate, StreamMeter.Reading.Idle));
    }

    [Fact]
    public void HiddenFromTheHint_TheLastKnownFiguresGo_TheLiveEstimateStays_AndTheNextReportBringsThemBack()
    {
        var tally = Filled();
        tally.HideFromHint();   // an LLM connect: the figures are the old model's

        Assert.Null(UsageText.HintPart(tally, Window));
        Assert.Null(UsageText.BusyHintPart(tally, Window, MidTurnUsage.LastKnown, new StreamMeter.Reading(true, 500, 40)));
        Assert.Null(UsageText.BusyHintPart(tally, Window, MidTurnUsage.Estimate, StreamMeter.Reading.Idle));
        Assert.Equal("1.7k / 4.1k · 42% · 40 tok/s", UsageText.BusyHintPart(tally, Window, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 500, 40)));
        Assert.Equal("1.7k / 4.1k · 42%", UsageText.BusyHintPart(tally, Window, MidTurnUsage.Estimate, new StreamMeter.Reading(true, 500, null)));   // no old speed before the rate
        Assert.StartsWith("Tokens — last reply: 1,240 ", UsageText.Lines(tally)[0], StringComparison.Ordinal);   // /usage keeps them
        Assert.Equal(1_240, tally.LastRequest.Total);   // and the headline's count is the same figure

        tally.BeginTurn();
        tally.Add(Usage(1_300, 20, 1, 0.5, 1));
        Assert.Equal("1.3k / 4.1k · 32% · 20 tok/s", UsageText.HintPart(tally, Window));
    }

    /// <summary>The bots' and the advisors' rows (2026-10-10): under the launch section, and with nothing of this chat's counted, under the empty note.</summary>
    [Fact]
    public void StatisticsTab_AndLines_ShowTheBotsAndTheAdvisors_OnceEachCounted()
    {
        var tally = new TokenTally();
        tally.AddBots(Usage(1000, 50, 1, 0.5, 1), 3);
        tally.AddAdvisors(Usage(300, 40, 1, 0.5, 1), 1);

        Assert.Equal("3 requests · 1,000 in · 50 out", UsageText.ApartValue(3, tally.Bots));
        Assert.Equal([UsageText.NothingCounted, "botchat: 3 requests · 1,000 in · 50 out", "advisors: 1 request · 300 in · 40 out"], UsageText.Lines(tally));

        string[] lines = Tab(tally);
        Assert.Contains(lines, l => l.StartsWith("  " + UsageText.BotsLabel, StringComparison.Ordinal) && l.EndsWith("3 requests · 1,000 in · 50 out", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  " + UsageText.AdvisorsLabel, StringComparison.Ordinal) && l.EndsWith("1 request · 300 in · 40 out", StringComparison.Ordinal));

        tally.Add(Usage(100, 20, 1, 0.5, 1));
        Assert.Contains("advisors: 1 request · 300 in · 40 out", UsageText.Lines(tally));
    }

    // ── The sections, shared with the Web UI's card (2026-10-16) ──

    [Fact]
    public void Sections_AreThePanesInItsOrder_TheExtrasInSideRuns()
    {
        var tally = Filled();
        tally.AddBots(Usage(500, 50, 1, 0.5, 1), requests: 3);

        var shown = UsageText.Sections(tally, Window);

        Assert.False(shown.Nothing || shown.NothingYet);
        Assert.Empty(shown.Apart);
        Assert.Equal(
            [UsageText.ContextHeading, UsageText.LastReplyHeading, UsageText.ConversationHeading, UsageText.SessionHeading, UsageText.SideRunsHeading],
            shown.Sections.Select(s => s.Heading));
        Assert.Equal(("This run", "This session"), (UsageText.ConversationHeading, UsageText.SessionHeading));
        Assert.Equal(ContextLengthProbe.MaxModelLenSource, shown.Sections[0].Note);
        Assert.Equal(UsageText.ContextRows(tally, Window), shown.Sections[0].Rows);
        Assert.Equal(UsageText.Rows(tally.LastReply, averaged: false), shown.Sections[1].Rows);
        Assert.Equal(UsageText.Rows(tally.WholeSession, averaged: true), shown.Sections[3].Rows);
        Assert.Equal((UsageText.BotsLabel, UsageText.ApartValue(3, Usage(500, 50, 1, 0.5, 1))), shown.Sections[4].Rows[^1]);
    }

    [Fact]
    public void Sections_BeforeAnythingWasCounted_TheContextAlone_TheExtrasApart_OrNothing()
    {
        Assert.True(UsageText.Sections(new TokenTally(), null).Nothing);

        var windowOnly = UsageText.Sections(new TokenTally(), Window);
        Assert.Equal((false, true), (windowOnly.Nothing, windowOnly.NothingYet));
        Assert.Equal([UsageText.ContextHeading], windowOnly.Sections.Select(s => s.Heading));

        var bots = new TokenTally();
        bots.AddBots(Usage(500, 50, 1, 0.5, 1), requests: 3);
        var apart = UsageText.Sections(bots, null);
        Assert.False(apart.Nothing);
        Assert.Equal([UsageText.BotsLabel], apart.Apart.Select(r => r.Label));
        Assert.Equal(UsageText.WindowUnknown, apart.Sections[0].Note);
    }

    [Fact]
    public void TheWebUsageCard_IsTheMeterAndTheTiles_FromTheSameSections()
    {
        var tally = Filled();
        var card = NeonSidekick.WebUi.WebUsageView.Of(tally, Window);

        Assert.Equal(UsageText.Label, card.Title);
        Assert.Equal(new NeonSidekick.WebUi.WebUsageContext(UsageText.ContextHeading, "1.2k", "4.1k", 30, ContextLengthProbe.MaxModelLenSource), card.Context);
        Assert.Equal([UsageText.LastReplyHeading, UsageText.ConversationHeading, UsageText.SessionHeading], card.Sections.Select(s => s.Heading));
        Assert.Equal(UsageText.Rows(tally.LastReply, averaged: false).Select(r => (r.Label, r.Value)), card.Sections[0].Rows.Select(r => (r.Label, r.Value)));
        Assert.Null(card.Empty);

        var nothing = NeonSidekick.WebUi.WebUsageView.Of(new TokenTally(), null);
        Assert.Equal((null, 0, UsageText.NothingCounted), (nothing.Context, nothing.Sections.Count, nothing.Empty));

        var bots = new TokenTally();
        bots.AddBots(Usage(500, 50, 1, 0.5, 1), requests: 3);
        var apart = NeonSidekick.WebUi.WebUsageView.Of(bots, null);
        Assert.Equal((UsageText.WindowUnknown, null, null), (apart.Context!.Source, apart.Context.Window, apart.Context.Percent));
        Assert.Equal(UsageText.NothingCounted, apart.Empty);
        Assert.Equal([UsageText.SideRunsHeading], apart.Sections.Select(s => s.Heading));   // the extras in a tile of their own (Side runs since 2026-11-30)
    }

    // ── Item #2 of the /usage cleanup (2026-11-28): merged columns, the cache row, when Records show ──────────────────────────────────

    private static string TokensRow(string[] lines, string label) =>
        lines.Skip(Array.IndexOf(lines, Head(UsageText.TokensHeading, width: 100))).First(l => l.StartsWith("  " + label + " ", StringComparison.Ordinal));

    /// <summary>
    /// After one reply the two columns stand under their own headings (2026-11-30, Item #3, the user's pick: a dim dot where a column
    /// repeats the next; This run between them until 2026-12-24), the figures once in This session; the plain lines still join the scopes in one sentence.
    /// </summary>
    [Fact]
    public void TheTokens_OneReply_DotsUnderLastReply_AndOneLine()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();

        string[] lines = Tab(tally);
        int tokens = Array.IndexOf(lines, Head(UsageText.TokensHeading, width: 100));
        Assert.Matches("^ +" + UsageText.LastReplyColumn + " +" + UsageText.ThisSessionColumn + "$", lines[tokens + 1]);
        Assert.Matches("^  Total +· +120$", TokensRow(lines, "Total"));
        string heads = lines[tokens + 1];
        string total = TokensRow(lines, "Total");
        Assert.Equal('·', total[heads.IndexOf(UsageText.LastReplyColumn, StringComparison.Ordinal) + UsageText.LastReplyColumn.Length - 1]);   // right-aligned

        var plain = UsageText.Lines(tally);
        Assert.StartsWith("Tokens — last reply · this run · this session: 120 (", plain[0], StringComparison.Ordinal);
        Assert.Single(plain, l => l.StartsWith("Tokens — ", StringComparison.Ordinal));
    }

    /// <summary>Two replies in one conversation: Last reply its own figures, This session the totals, no This run (2026-12-24).</summary>
    [Fact]
    public void TheTokens_TwoReplies_LastReplyAndTheTotals()
    {
        var tally = new TokenTally();
        for (int i = 0; i < 2; i++)
        {
            tally.BeginTurn();
            tally.Add(Usage(100 + i, 20, 1, 0.5, 1));
            tally.EndTurn();
        }

        Assert.Matches("^  Total +121 +241$", TokensRow(Tab(tally), "Total"));
        Assert.Equal(2, UsageText.Lines(tally).Count(l => l.StartsWith("Tokens — ", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Right after /clear, a new turn before its first report (2026-11-29, the review of 48472034's #26; since 2026-11-30, with Since launch
    /// gone, This run and This session both empty): nothing counted, the Tokens rule over it.
    /// </summary>
    [Fact]
    public void TheTokens_AfterClear_BeforeAReport_SayNothingCounted()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        tally.ResetConversation();
        tally.BeginTurn();

        string[] lines = Tab(tally);
        Assert.Equal("  " + UsageText.NothingCounted, lines[Array.IndexOf(lines, Head(UsageText.TokensHeading, width: 100)) + 1]);
    }

    /// <summary>
    /// A restored session's earlier launches (2026-11-30, Item #10): just restored, the table shows This session's figures with Last reply
    /// and This run a dash and no Last reply note; after a reply This session is its own sum, its unstored rows (Requests) a dash.
    /// </summary>
    [Fact]
    public void TheTokens_ARestoredSession_ShowsThisSession()
    {
        var tally = new TokenTally();
        tally.ResetConversation();
        tally.SeedEarlier(Usage(5_000, 400, 3, 1.5, 4));

        string[] restored = Tab(tally);
        Assert.DoesNotContain("  " + UsageText.NothingCounted, restored);
        Assert.Matches("^ +" + UsageText.LastReplyColumn + " +" + UsageText.ThisRunColumn + " +" + UsageText.ThisSessionColumn + "$",
            restored[Array.IndexOf(restored, Head(UsageText.TokensHeading, width: 100)) + 1]);   // the only place This run shows (2026-12-24)
        Assert.Matches("^  Total +— +— +5,400$", TokensRow(restored, "Total"));
        Assert.Matches("^  Requests +— +— +—$", TokensRow(restored, "Requests"));
        Assert.DoesNotContain(restored, l => l.Contains(UsageText.NoReportNote, StringComparison.Ordinal));
        Assert.DoesNotContain(UsageText.Lines(tally), l => l.Contains("this run", StringComparison.Ordinal));

        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        string[] after = Tab(tally);
        Assert.Matches("^  Total +· +120 +5,520$", TokensRow(after, "Total"));
        Assert.Matches("^  Requests +· +1 +—$", TokensRow(after, "Requests"));
        Assert.True(tally.HasEarlier);
        Assert.Equal(5_520, tally.WholeSession.Total);
        Assert.Equal(120, tally.Conversation.Total);
    }

    /// <summary>The cache's figures (2026-11-30, Item #12): a reported 0 is <c>0</c>, no report null; the rows gone at zeros by their own figures.</summary>
    [Fact]
    public void TheCacheValues_AndTheirRows()
    {
        var zeros = Usage(100, 20, 1, 0.5, 1) with { CacheRead = 0, CacheWrite = 0 };
        Assert.Equal("0", UsageText.CacheReadValue(zeros));
        Assert.DoesNotContain(UsageText.Rows(zeros, averaged: false), r => r.Label is UsageText.CacheReadLabel or UsageText.CacheWriteLabel);
        Assert.Equal("12", UsageText.CacheReadValue(zeros with { CacheRead = 12 }));
        Assert.Equal("5", UsageText.CacheWriteValue(zeros with { CacheWrite = 5 }));
        Assert.Null(UsageText.CacheReadValue(Usage(100, 20, 1, 0.5, 1)));
        Assert.Null(UsageText.CacheWriteValue(Usage(100, 20, 1, 0.5, 1)));
        Assert.Equal(("Cache read", "Cache write"), (UsageText.CacheReadLabel, UsageText.CacheWriteLabel));
    }

    /// <summary>
    /// The table's cache rows (2026-11-30, Item #12): reads in one column show Cache read in every column (0 elsewhere), no Cache write; a
    /// write adds Cache write; neither with none anywhere.
    /// </summary>
    [Fact]
    public void TheTokensTable_CacheRows_ByAnyColumn()
    {
        TokenTally With(TokenUsage first, TokenUsage second)
        {
            var tally = new TokenTally();
            tally.BeginTurn();
            tally.Add(first);
            tally.EndTurn();
            tally.BeginTurn();
            tally.Add(second);
            tally.EndTurn();
            return tally;
        }

        var plain = Usage(100, 20, 1, 0.5, 1) with { CacheRead = 0, CacheWrite = 0 };
        string[] reads = Tab(With(plain with { CacheRead = 80 }, plain));
        Assert.Matches("^  Cache read +0 +80$", TokensRow(reads, UsageText.CacheReadLabel));
        Assert.DoesNotContain(reads, l => l.StartsWith("  " + UsageText.CacheWriteLabel, StringComparison.Ordinal));

        string[] writes = Tab(With(plain, plain with { CacheWrite = 7 }));
        Assert.Matches("^  Cache write +7 +7$", TokensRow(writes, UsageText.CacheWriteLabel));
        Assert.DoesNotContain(writes, l => l.StartsWith("  " + UsageText.CacheReadLabel, StringComparison.Ordinal));

        Assert.DoesNotContain(Tab(With(plain, plain)), l => l.StartsWith("  Cache", StringComparison.Ordinal));
    }

    /// <summary>
    /// The cache meter (2026-12-05, the user's pick): This run's prompt read from the cache against the rest, over the Tokens table, only with a
    /// cache read. An Anthropic-shaped run (413k in, 302k of it read from the cache) reads 73% cached and 111k new: the reads aren't counted twice.
    /// </summary>
    [Fact]
    public void TheTokensSection_OpensWithTheCacheMeter_OnlyWithACacheReadThisRun()
    {
        var run = Usage(413_000, 14_900, 3, 1, 10, reasoning: 4_100) with { CacheRead = 302_000 };
        var pieces = UsageText.CachePieces(run);
        Assert.Equal([(ContextPiece.CacheRead, 302_000L), (ContextPiece.NewPrompt, 111_000L), (ContextPiece.Completion, 10_800L), (ContextPiece.Thinking, 4_100L)], pieces);
        Assert.Equal("This run · 73% cached", UsageText.CacheHeadline(run, UsageText.ThisRunColumn));
        Assert.Equal("73% cached", UsageText.CachedShare(73));
        Assert.Equal(["cache read 302.0k", "new prompt 111.0k", "completion 10.8k", "thinking 4.1k"], UsageText.CacheLegend(pieces).Select(p => p.Word + " " + p.Value));
        Assert.Equal(["cache read 50", "new prompt 50"], UsageText.CacheLegend(UsageText.CachePieces(Usage(100, 0, 1, 0, 0) with { CacheRead = 50 })).Select(p => p.Word + " " + p.Value));   // no completion, no thinking
        Assert.Empty(UsageText.CachePieces(run with { CacheRead = 0 }));
        Assert.Equal(100, UsageText.CachePieces(Usage(100, 0, 1, 0, 0) with { CacheRead = 500 })[0].Tokens);   // never past the prompt

        static TokenTally One(TokenUsage usage)
        {
            var tally = new TokenTally();
            tally.BeginTurn();
            tally.Add(usage);
            tally.EndTurn();
            return tally;
        }

        string[] lines = Tab(One(run), width: 120);
        int rule = Array.FindIndex(lines, l => l.Contains(SectionRule.Lead + " " + UsageText.TokensHeading, StringComparison.Ordinal));
        Assert.EndsWith("This session · 73% cached", lines[rule + 1].TrimEnd(), StringComparison.Ordinal);   // nothing restored (2026-12-24)
        var restored = One(run);
        restored.SeedEarlier(Usage(5_000, 400, 3, 1.5, 4));
        string[] again = Tab(restored, width: 120);
        Assert.EndsWith("This run · 73% cached", again[Array.FindIndex(again, l => l.Contains(SectionRule.Lead + " " + UsageText.TokensHeading, StringComparison.Ordinal)) + 1].TrimEnd(),
            StringComparison.Ordinal);
        Assert.Contains('▰', lines[rule + 1]);
        Assert.DoesNotContain('▱', lines[rule + 1]);   // the pieces fill it: nothing free
        Assert.StartsWith("  ", lines[rule + 2], StringComparison.Ordinal);
        Assert.Contains("cache read 302.0k", lines[rule + 2], StringComparison.Ordinal);

        // No cache read this run (a /clear after one): no meter, the table right under the rule.
        var cleared = One(run);
        cleared.ResetConversation();
        cleared.BeginTurn();
        cleared.Add(Usage(100, 20, 1, 0.5, 1));
        cleared.EndTurn();
        string[] after = Tab(cleared, width: 120);
        int at = Array.FindIndex(after, l => l.Contains(SectionRule.Lead + " " + UsageText.TokensHeading, StringComparison.Ordinal));
        Assert.DoesNotContain(after, l => l.Contains("cached", StringComparison.Ordinal));
        Assert.Contains(UsageText.ThisSessionColumn, after[at + 1], StringComparison.Ordinal);   // the table's head

        Assert.Equal('█', UsageText.PieceGlyph(ContextPiece.CacheRead, noColor: true));
        Assert.Equal('▓', UsageText.PieceGlyph(ContextPiece.NewPrompt, noColor: true));
        Assert.Equal('▒', UsageText.PieceGlyph(ContextPiece.Completion, noColor: true));
        Assert.Equal(Theme.Good, UsageText.PieceColor(ContextPiece.CacheRead));
        Assert.Equal(Theme.Tint, UsageText.PieceColor(ContextPiece.NewPrompt));
        Assert.Equal(Theme.Tertiary, UsageText.PieceColor(ContextPiece.Completion));   // Dim until 2026-12-07 (the user's pick)
    }

    /// <summary>The dots and dashes are dim, Last reply's figures bold (2026-11-30, Item #3).</summary>
    [Fact]
    public void TheTokensTable_DotsAndDashesDim_LastReplyBold()
    {
        static Spectre.Console.Rendering.SegmentLine TotalAfter(int replies)
        {
            var tally = new TokenTally();
            for (int i = 0; i < replies; i++)
            {
                tally.BeginTurn();
                tally.Add(Usage(100 + i, 20, 1, 0.5, 1));
                tally.EndTurn();
            }

            var content = UsageText.StatisticsTab(tally, UsageContextTests.Facts(UsageContextTests.Window), tally.Replies, ModelBests.None, null, 100);
            using var console = new TestConsole();
            console.Profile.Width = 100;
            return ScreenPane.RenderLines(content, console, 100).First(l => string.Concat(l.Select(s => s.Text)).StartsWith("  Total ", StringComparison.Ordinal));
        }

        Assert.Equal(Theme.DimText.Foreground, TotalAfter(1).First(s => s.Text.Trim() == UsageText.RepeatsCell).Style.Foreground);   // two replies have no dot since 2026-12-24
        var total = TotalAfter(2);
        Assert.True(total.First(s => s.Text.Trim() == "121").Style.Decoration.HasFlag(Spectre.Console.Decoration.Bold));
        Assert.False(total.First(s => s.Text.Trim() == "241").Style.Decoration.HasFlag(Spectre.Console.Decoration.Bold));
    }

    /// <summary>
    /// Records from the second reply, or once the store holds another conversation's figures: one reply over a store holding only this
    /// conversation's has none; the same with another conversation's turn, or two replies, has them.
    /// </summary>
    [Fact]
    public void TheRecords_ShowFromTheSecondReply_OrWithAnotherConversationsFigures()
    {
        var one = new List<ReplyPoint> { Point(1, output: 300) };
        var onlyThis = new ModelBests(new ModelBest("qwen", 100, 300, 500, 1_000, 300), (100, "qwen"), (300, "qwen"), (500, 1_000, "qwen"), 300);
        Assert.False(UsageText.RecordsShow(one, onlyThis, "qwen"));
        Assert.False(UsageText.RecordsShow(one, ModelBests.None, "qwen"));

        var withOther = onlyThis with { ThisModel = onlyThis.ThisModel! with { Written = 900 }, Written = 900 };
        Assert.True(UsageText.RecordsShow(one, withOther, "qwen"));
        Assert.True(UsageText.RecordsShow(one, onlyThis with { Written = 2_000 }, "qwen"));   // another model's conversation
        Assert.True(UsageText.RecordsShow([.. one, Point(2, output: 100)], onlyThis, "qwen"));

        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(Usage(100, 20, 1, 0.5, 1));
        tally.EndTurn();
        Assert.DoesNotContain(Tab(tally, one, onlyThis, "qwen", 140), l => l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal));
        Assert.Empty(UsageText.RecordLines(one, onlyThis, "qwen"));
        Assert.Contains(Tab(tally, one, withOther, "qwen", 140), l => l.StartsWith("── " + UsageText.RecordsHeading, StringComparison.Ordinal));
    }

    /// <summary>Written leaves its pages off under half a page; Slowest start says "at … context".</summary>
    [Fact]
    public void TheRecords_WrittenAndSlowestStart_ReadPlainly()
    {
        Assert.Equal("104 tokens", UsageText.WrittenCell("104 tokens", 104));
        Assert.Equal("400 tokens · ≈ 1 page", UsageText.WrittenCell("400 tokens", 400));
        Assert.Equal("at 34.8k context", UsageText.AtContext(34_801));

        var cells = UsageText.RecordCells([Point(1, output: 104, first: 11.2, context: 34_801), Point(2, output: 0, first: 0.4)], ModelBests.None, "qwen");
        Assert.Equal("104 tokens", cells.Single(c => c.Label == UsageText.WrittenLabel).Conversation);
        Assert.Equal("11.2 s · " + UsageText.ReplyRef(1) + " · at 34.8k context", cells.Single(c => c.Label == UsageText.SlowestLabel).Conversation);
    }
}

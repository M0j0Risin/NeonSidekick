using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage</c> › Models (2026-11-21, feature idea #7): the saved turns grouped by the model that answered, with the session's model for
/// a turn from before the column; side turns as rows of their own; tok/s over the timed turns alone; the error rate capped at the calls.
/// </summary>
public sealed class ModelStatsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly SessionStore _store;

    public ModelStatsTests() => _store = new SessionStore(_dir, _time);

    public void Dispose()
    {
        _store.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static TokenUsage Timed(long output, double seconds) =>
        new(Input: 1, Output: output, Total: output + 1, Requests: 1, ToFirstToken: TimeSpan.Zero, Generating: TimeSpan.FromSeconds(seconds));

    private void Turn(long id, string? model, int calls = 0, int errors = 0, long output = 10, TokenUsage? usage = null, bool cancelled = false)
    {
        _store.AppendTurn(id, "q", "r", calls, [], [], errors, 1, output, cancelled, model: model, usage: usage);
        _time.Advance(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void TheTurns_GroupByTheModelThatAnswered_NewestUsedFirst()
    {
        long a = _store.Begin("a", "qwen3")!.Value;
        Turn(a, null, calls: 4, errors: 1, output: 100, usage: Timed(100, 4));     // from before the column: the session's model
        Turn(a, "qwen3", calls: 2, errors: 0, output: 50, usage: Timed(50, 1));
        Turn(a, "/claude", output: 7);                                              // a side turn: its own row
        long b = _store.Begin("b", "gemma")!.Value;
        Turn(b, "gemma", calls: 0, errors: 1, output: 30, cancelled: true);         // a failed bot turn with no calls: no error rate
        Turn(b, "qwen3", output: 40, usage: new TokenUsage(1, 40, 41, 1, TimeSpan.Zero, TimeSpan.Zero));   // untimed: out of the speed

        var stats = _store.ModelStats();

        Assert.Equal(["qwen3", "gemma", "/claude"], stats.Select(s => s.Model));
        var qwen = stats[0];
        Assert.Equal((3, 2, 6L, 1L, 190L), (qwen.Turns, qwen.Sessions, qwen.ToolCalls, qwen.Errors, qwen.Output));
        Assert.Equal(1, qwen.Untagged);
        Assert.Equal(150.0 / 5, qwen.TokensPerSecond);   // the two timed turns: 150 tokens over 5 s
        Assert.Equal(1.0 / 6, qwen.ErrorRate);
        var gemma = stats[1];
        Assert.Null(gemma.ErrorRate);
        Assert.Equal(1.0, gemma.CancelledRate);
        Assert.Null(gemma.TokensPerSecond);
        Assert.Equal((1, 0), (stats[2].Turns, stats[2].Untagged));
    }

    [Fact]
    public void TheTab_ShowsARowAModel_FewTurnsDim_LongIdsCutInTheMiddleAndWrittenWhole_AndNoRowWraps()
    {
        string longId = "unsloth/Qwen3-Coder-30B-A3B-Instruct-GGUF:UD-Q4_K_XL";
        var stats = new List<ModelStat>
        {
            new(longId, 25, 3, 50, 5, 1, 2500, 2000, 40_000, DateTimeOffset.UnixEpoch, 0),
            new("gemma", 2, 1, 0, 0, 0, 20, 0, 0, DateTimeOffset.UnixEpoch, 2),
        };

        foreach (int width in new[] { 120, UsageText.ModelsModelMin + UsageText.FiguresWidth(stats) })   // the pane's narrowest the whole table fits
        {
            var rows = UsageText.ModelsRows(stats, logging: true, width);
            Assert.All(rows, r => Assert.True(TextCells.Width(r.Text) <= width, r.Text));   // every line fits (#65)
            int heading = rows.ToList().FindIndex(r => r.Text.Contains(UsageText.ModelsHeadings[0], StringComparison.Ordinal));
            Assert.Equal(0, heading);   // the caption is the Bench tab's, above its In use rule (2026-11-27)
            Assert.StartsWith(" ", rows[heading].Text);   // no Model column word (2026-11-30, the user's ask)
            Assert.DoesNotContain(rows, r => r.Text.Length > 0 && r.Text.All(c => c == ScreenPane.RuleGlyph));   // no rules (2026-11-30)
            var (longRow, longDim, _) = rows[heading + 1];   // the heading, then a row a model
            Assert.False(longDim);
            Assert.Contains("50.0", longRow);   // 2000 tokens over 40 s
            Assert.Contains("10%", longRow);    // 5 of 50 calls
            Assert.EndsWith("50.0", longRow);
            var (gemma, gemmaDim, _) = rows[heading + 2];
            Assert.StartsWith("gemma ", gemma);
            Assert.True(gemmaDim);
            Assert.EndsWith("—", gemma);        // no speed
            Assert.Equal("", rows[heading + 3].Text);   // one blank line before the notes
            string notes = string.Join(" ", rows.Skip(heading + 4).Select(r => r.Text));
            Assert.Contains(UsageText.ModelsUntaggedNote, notes);
            Assert.DoesNotContain("too few to judge", notes, StringComparison.Ordinal);   // the dim row explains itself since 2026-12-02 (the user's call)
            int modelWidth = Math.Max(UsageText.ModelsModelMin, width - UsageText.FiguresWidth(stats));
            Assert.Equal(width < 120 ? UsageText.CutMiddle(longId, modelWidth) : longId, longRow[..modelWidth].TrimEnd());
            Assert.Equal(width < 120, rows.Any(r => r.Text == "  " + longId && r.Dim) || (width < longId.Length + 2 && notes.Replace(" ", "").Contains(longId, StringComparison.Ordinal)));   // a cut id written whole, indented under its label
            Assert.Equal(width < 120, rows.Any(r => r.Text == UsageText.ModelsFullNamesLabel));
            Assert.Equal(width < 120, longRow.Contains('…'));
        }
    }

    [Fact]
    public void TheTab_WithNothingSaved_SaysWhereTheFiguresComeFrom_AndThatLoggingIsOff()
    {
        Assert.Equal([UsageText.ModelsEmpty], UsageText.ModelsRows([], logging: true, 120).Select(r => r.Text));
        Assert.Equal([UsageText.ModelsEmpty, UsageText.ModelsLoggingOff], UsageText.ModelsRows([], logging: false, 120).Select(r => r.Text));
        Assert.Null(ChatScreen.UsageTab("Models"));   // the Bench tab from 2026-11-27, Context at Models from 2026-11-29, gone since 2026-11-30
        Assert.Equal(UsageText.BenchTabIndex, ChatScreen.UsageTab("bench"));
        Assert.Equal("Qwen…K_XL", UsageText.CutMiddle("Qwen3-Coder-Q4_K_XL", 9));
        Assert.Equal("short", UsageText.CutMiddle("short", 9));
    }

    /// <summary>While private the note says so, under the 🕶️ (2026-11-30, the user's ask), on the table and the Context tab's copy alike.</summary>
    [Fact]
    public void WhilePrivate_TheNoteCarriesTheGlyph()
    {
        Assert.Equal([UsageText.ModelsEmpty, PrivateText.UsageNote], UsageText.ModelsRows([], logging: true, 120, isPrivate: true).Select(r => r.Text));
        Assert.StartsWith(PrivateText.Glyph, PrivateText.UsageNote, StringComparison.Ordinal);
        Assert.Contains(UsageText.ModelLines(new UsageText.ModelsFacts([], Logging: true, IsPrivate: true, Current: "m"), 120), l => l.TrimStart() == PrivateText.UsageNote);
    }

    /// <summary>
    /// The columns follow the figures (2026-11-22, the review's #94): 100,000 turns stay in line; and at 60 cells (#65) every line fits, the caption
    /// and notes wrapped, the right-most columns dropped so the model column keeps its narrowest.
    /// </summary>
    [Fact]
    public void TheColumns_AreAsWideAsTheirFigures_AndANarrowPane_DropsTheRightMost()
    {
        var stats = new List<ModelStat>
        {
            new("qwen3", 100_000, 4000, 300_000, 12, 3, 9_000_000, 8_000_000, 400_000_000, DateTimeOffset.UnixEpoch, 0),
            new("gemma", 25, 1, 10, 0, 0, 200, 100, 4_000, DateTimeOffset.UnixEpoch, 0),
        };

        var wide = UsageText.ModelsRows(stats, logging: true, 160);
        int heading = wide.ToList().FindIndex(r => r.Text.Contains(UsageText.ModelsHeadings[0], StringComparison.Ordinal));
        Assert.Contains("100,000", wide[heading + 1].Text);
        Assert.Equal(TextCells.Width(wide[heading].Text), TextCells.Width(wide[heading + 1].Text));   // the heading as wide as the row: columns in line
        Assert.Equal(TextCells.Width(wide[heading].Text), TextCells.Width(wide[heading + 2].Text));
        Assert.Equal(wide.Count, heading + 3);   // no notes, so no blank line at the end (2026-11-30)
        Assert.True(UsageText.FigureWidths(stats)[0] >= "100,000".Length);

        var narrow = UsageText.ModelsRows(stats, logging: false, 60);
        Assert.All(narrow, r => Assert.True(TextCells.Width(r.Text) <= 60, r.Text));
        int narrowHeading = narrow.ToList().FindIndex(r => r.Text.Contains(UsageText.ModelsHeadings[0], StringComparison.Ordinal));
        Assert.StartsWith("qwen3", narrow[narrowHeading + 1].Text);
        Assert.DoesNotContain("tok/s", narrow[narrowHeading].Text);   // dropped from the right
        Assert.Contains("Turns", narrow[narrowHeading].Text);
        Assert.Contains(UsageText.ModelsLoggingOff, string.Join(" ", narrow.Select(r => r.Text)));
        Assert.DoesNotContain("before this version", UsageText.ModelsUntaggedNote);
    }
    /// <summary>
    /// The turns a command answered (2026-11-23, the user's ask) leave the table for one note naming them in the table's order; the models go by
    /// turns, most first, then by last use.
    /// </summary>
    [Fact]
    public void TheTab_SideTurnsLeaveTheTable_WithNoNote_AndTheModelsGoByTurns()
    {
        var older = DateTimeOffset.UnixEpoch;
        var newer = older.AddDays(1);
        var stats = new List<ModelStat>
        {
            new("/cmd", 4, 2, 0, 0, 0, 0, 0, 0, newer, 0),
            new("small", 30, 2, 0, 0, 0, 0, 0, 0, newer, 0),
            new("big", 300, 9, 0, 0, 0, 0, 0, 0, older, 0),
            new("/advisor dev", 3, 1, 0, 0, 0, 0, 0, 0, older, 0),
            new("tie-new", 30, 1, 0, 0, 0, 0, 0, 0, newer.AddDays(1), 0),
        };

        var rows = UsageText.ModelsRows(stats, logging: true, 120);
        var texts = rows.Select(r => r.Text).ToList();

        Assert.DoesNotContain(texts, t => t.StartsWith("/cmd", StringComparison.Ordinal) || t.StartsWith("/advisor", StringComparison.Ordinal));
        int heading = texts.FindIndex(t => t.Contains(UsageText.ModelsHeadings[0], StringComparison.Ordinal));
        Assert.Equal(["big", "tie-new", "small"], texts.Skip(heading + 1).Take(3).Select(t => t.Split(' ')[0]));
        // No note for them since 2026-11-28 (Item #7 of the /usage cleanup, the user's ask): the docs and help say they're left out.
        Assert.DoesNotContain(texts, t => t.Contains("answered by a command", StringComparison.Ordinal));
    }

    /// <summary>
    /// A hidden command's few turns add no few-turns note (2026-11-28, Item #7 of the /usage cleanup): the note reads the shown rows, so with
    /// the commands' note gone nothing is left unexplained.
    /// </summary>
    [Fact]
    public void TheTab_AHiddenCommandsFewTurns_AddNoFewTurnsNote()
    {
        var stats = new List<ModelStat>
        {
            new("big", 300, 9, 0, 0, 0, 0, 0, 0, DateTimeOffset.UnixEpoch, 0),
            new("/cmd", 2, 1, 0, 0, 0, 0, 0, 0, DateTimeOffset.UnixEpoch, 0),
        };

        Assert.DoesNotContain(UsageText.ModelsRows(stats, logging: true, 120), r => r.Text.Contains("too few to judge", StringComparison.Ordinal));
    }

    /// <summary>Only side turns (2026-11-23): never "No saved turns yet", untrue with turns saved; alone since 2026-11-28. No turns at all still is.</summary>
    [Fact]
    public void TheTab_OnlySideTurns_SaysNoModelTurns()
    {
        var stats = new List<ModelStat> { new("/claude", 2, 1, 0, 0, 0, 0, 0, 0, DateTimeOffset.UnixEpoch, 0) };

        Assert.Equal([UsageText.ModelsNoModelTurns], UsageText.ModelsRows(stats, logging: true, 120).Select(r => r.Text));
        Assert.Equal([UsageText.ModelsEmpty], UsageText.ModelsRows([], logging: true, 120).Select(r => r.Text));
    }

    /// <summary>The model in use marks its row's shown name, by any case, and only that row (2026-11-30, the user's ask); null or an unlisted model marks none.</summary>
    [Fact]
    public void TheModelInUse_MarksItsRow_ByAnyCase_AndOnlyIt()
    {
        var stats = new List<ModelStat>
        {
            new("Qwen3", 300, 9, 0, 0, 0, 0, 0, 0, DateTimeOffset.UnixEpoch, 0),
            new("gemma", 30, 2, 0, 0, 0, 0, 0, 0, DateTimeOffset.UnixEpoch, 0),
        };

        var rows = UsageText.ModelsRows(stats, logging: true, 120, current: "qwen3");
        var marked = Assert.Single(rows, r => r.Marked is not null);
        Assert.Equal("Qwen3", marked.Marked);
        Assert.StartsWith("Qwen3 ", marked.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.ModelsRows(stats, logging: true, 120), r => r.Marked is not null);
        Assert.DoesNotContain(UsageText.ModelsRows(stats, logging: true, 120, current: "llama"), r => r.Marked is not null);
        Assert.Single(UsageText.ModelsRows([stats[0]], logging: true, 120, current: "QWEN3"), r => r.Marked is not null);   // marked even alone
    }

    /// <summary>The side-turn test (2026-11-23): only what SideTurnModel writes, never a model served under its path.</summary>
    [Fact]
    public void IsSideTurnModel_OnlyTheCommandsForms()
    {
        foreach (string side in new[] { "/cmd", "/claude", "/advisor", "/advisor dev", SessionText.SideTurnModel(SessionText.AdvisorSideTurn, "neo") })
        {
            Assert.True(SessionText.IsSideTurnModel(side), side);
        }

        foreach (string model in new[] { "/models/Qwen3-27B", "/advisors", "qwen3", "", "/cmd2", "/advisor dev x" })
        {
            Assert.False(SessionText.IsSideTurnModel(model), model);
        }
    }

    // ── Records' all-time bests (2026-11-27) ─────────────────────────────

    private void Best(long id, string? model, long output, double seconds, long? firstMs = null, long? context = null)
    {
        var usage = new TokenUsage(1, output, output + 1, 1, TimeSpan.FromMilliseconds(firstMs ?? 0), TimeSpan.FromSeconds(seconds));
        _store.AppendTurn(id, "q", "r", 0, [], [], 0, 1, output, false, model: model, usage: firstMs is null ? usage with { UnknownWaits = 1 } : usage, contextTokens: context);
        _time.Advance(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void ModelBests_PerModelAndOverall_TheSlowestStartWithItsOwnContext_AndASideTurnHoldsNone()
    {
        long a = _store.Begin("a", "qwen")!.Value;
        Best(a, "qwen", output: 100, seconds: 2, firstMs: 6_000, context: 4_000);    // 50 tok/s; the slower start, the smaller context
        Best(a, "qwen", output: 300, seconds: 2, firstMs: 1_000, context: 52_000);   // 150 tok/s
        Best(a, null, output: 20, seconds: 1);                                       // before the column: the session's model
        Best(a, "/claude", output: 900, seconds: 1);                                 // a side turn: 900 tok/s, but no record
        long b = _store.Begin("b", "gemma")!.Value;
        Best(b, "gemma", output: 400, seconds: 1, firstMs: 9_000, context: 1_000);   // 400 tok/s

        var bests = _store.ModelBests("QWEN");   // matched ignoring case
        var mine = bests.ThisModel!;
        Assert.Equal(150, mine.Speed!.Value, 3);
        Assert.Equal(300L, mine.LongestOutput);
        Assert.Equal((6_000L, 4_000L), (mine.SlowestStartMs, mine.SlowestStartContext));
        Assert.Equal(420L, mine.Written);
        Assert.Equal(("gemma", 400.0), (bests.Speed!.Value.Model, Math.Round(bests.Speed.Value.Value)));   // not /claude's 900
        Assert.Equal(("gemma", 400L), (bests.LongestOutput!.Value.Model, bests.LongestOutput.Value.Value));
        Assert.Equal(("gemma", 9_000L), (bests.SlowestStart!.Value.Model, bests.SlowestStart.Value.Ms));
        Assert.Null(_store.ModelBests("never").ThisModel);
    }

    [Fact]
    public void ReplyPointsOf_LeavesOutTheTurnsACommandAnswered_AndAnUnsetModelIsTheSessions()
    {
        long a = _store.Begin("a", "qwen")!.Value;
        Best(a, null, output: 10, seconds: 1);
        Best(a, "/advisor ops", output: 10, seconds: 1);
        Best(a, "qwen", output: 20, seconds: 1, firstMs: 500, context: 300);

        var points = ChatScreen.ReplyPointsOf(_store.Load(a)!).ToList();

        Assert.Equal(["qwen", "qwen"], points.Select(p => p.Model));   // no false model change for the turn before the column
        Assert.Equal((300L, 20.0), (points[1].Context!.Value, points[1].TokensPerSecond!.Value));
        Assert.Equal(TimeSpan.FromMilliseconds(500), points[1].FirstToken);
    }

    /// <summary>
    /// A restored session's earlier launches as one usage (2026-11-30, Item #10): its turns summed, one request a turn, the side turn left out,
    /// a turn with no wait an unknown one, no reasoning reported a null.
    /// </summary>
    [Fact]
    public void EarlierUsageOf_SumsTheTurns_LeavesOutTheSideTurn()
    {
        long a = _store.Begin("a", "qwen")!.Value;
        Best(a, "qwen", output: 100, seconds: 2, firstMs: 500);
        Best(a, "/advisor ops", output: 50, seconds: 1, firstMs: 300);
        Best(a, "qwen", output: 300, seconds: 2);   // no wait known
        Best(a, "qwen", output: 200, seconds: 4, firstMs: 1_500);

        var earlier = ChatScreen.EarlierUsageOf(_store.Load(a)!);

        Assert.Equal(3, earlier.Requests);
        Assert.Equal(600, earlier.Output);
        Assert.Equal(3, earlier.Input);
        Assert.Equal(603, earlier.Total);
        Assert.Equal(1, earlier.UnknownWaits);
        Assert.Equal(TimeSpan.FromSeconds(1), earlier.AverageToFirstToken);
        Assert.Equal(75, earlier.TokensPerSecond!.Value, 3);   // 600 over 8 s
        Assert.Null(earlier.Reasoning);
    }

    /// <summary>A restored speed past the plausible cap reads as none (2026-11-27, the last-3 review's #19), as the store's records leave it out.</summary>
    [Fact]
    public void ReplyPointsOf_LeavesOutAnImplausibleSpeed()
    {
        long a = _store.Begin("a", "qwen")!.Value;
        Best(a, "qwen", output: 20_000, seconds: 1);   // 20,000 tok/s
        Best(a, "qwen", output: 100, seconds: 1);

        var points = ChatScreen.ReplyPointsOf(_store.Load(a)!).ToList();

        Assert.Null(points[0].TokensPerSecond);
        Assert.Equal(20_000L, points[0].Output);
        Assert.Equal(100, points[1].TokensPerSecond!.Value, 3);
    }

    /// <summary>One model's turns under two spellings are one model's figures (2026-11-27, the last-3 review's #12): records and the In use rows.</summary>
    [Fact]
    public void AModelsName_GroupsWithoutRegardToCase()
    {
        long a = _store.Begin("a", "Qwen3")!.Value;
        Best(a, "Qwen3", output: 100, seconds: 1, firstMs: 500, context: 10);
        Best(a, "qwen3", output: 300, seconds: 1, firstMs: 2_000, context: 20);

        var best = Assert.Single(_store.ModelBestsByModel());
        Assert.Equal((300L, 400L, 2_000L, 20L), (best.LongestOutput!.Value, best.Written, best.SlowestStartMs!.Value, best.SlowestStartContext!.Value));
        var stat = Assert.Single(_store.ModelStats());
        Assert.Equal(2, stat.Turns);
        Assert.Equal(300, _store.ModelBests("QWEN3").ThisModel!.Speed!.Value, 3);
    }
}

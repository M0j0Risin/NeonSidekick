using NeonSidekick.App;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Xunit;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage</c> › Bench's Session database section (2026-11-29, the user's ask): the store's figures (file, counts, retention, the shares
/// measured, the turns a week by the local day, the biggest sessions) and the section's lines.
/// </summary>
public sealed class SessionDatabaseStatsTests : IDisposable
{
    private static readonly TimeZoneInfo Central = TimeZoneInfo.CreateCustomTimeZone("test-5", TimeSpan.FromHours(-5), "test-5", "test-5");
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly SessionStore _store;

    public SessionDatabaseStatsTests() => _store = new SessionStore(_dir, _time);

    public void Dispose()
    {
        _store.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void Turn(long id, string? model = null) => _store.AppendTurn(id, "q", "r", 0, [], [], 0, 1, 10, false, model: model);

    [Fact]
    public void AnEmptyStore_HasTheFile_AndNoTurns()
    {
        var stats = _store.DatabaseStats(_time.GetUtcNow(), 0, Central);

        Assert.NotNull(stats);
        Assert.True(stats.FileBytes > 0);
        Assert.Equal((0, 0, 0), (stats.Sessions, stats.Turns, stats.RetentionDue));
        Assert.Null(stats.Oldest);
        Assert.Empty(stats.Biggest);
        Assert.Equal(SessionStore.DatabaseWeeks, stats.Weeks.Count);
        Assert.All(stats.Weeks, w => Assert.Equal(0, w));
    }

    [Fact]
    public void Counts_Dates_Retention_AndTheShares()
    {
        var start = _time.GetUtcNow();
        long a = _store.Begin("old one", "qwen")!.Value;
        Turn(a, "qwen");
        Turn(a);
        _time.Advance(TimeSpan.FromDays(40));
        long b = _store.Begin("new one", "qwen")!.Value;
        Turn(b, "qwen");
        var now = _time.GetUtcNow();

        var stats = _store.DatabaseStats(now, 30, Central)!;

        Assert.Equal((2, 3), (stats.Sessions, stats.Turns));
        Assert.Equal(start, stats.Oldest);
        Assert.Equal(now, stats.Newest);
        Assert.Equal(1, stats.RetentionDue);   // the old one, last updated 40 days back
        Assert.Equal(0, _store.DatabaseStats(now, 0, Central)!.RetentionDue);   // forever
        Assert.Equal(2, stats.WithModel);
        Assert.Equal(0, stats.Timed);
        Assert.Equal(0, stats.WithContext);
        Assert.Equal(30, stats.RetentionDays);
    }

    [Fact]
    public void TheWeeks_EndToday_ByTheLocalDay()
    {
        // 23:30 local (UTC-5) on 2026-09-04 is 04:30 UTC on 2026-09-05: a week back by the local day, six days by UTC's.
        _time.UtcNow = new DateTimeOffset(2026, 9, 5, 4, 30, 0, TimeSpan.Zero);
        long a = _store.Begin("late", "m")!.Value;
        Turn(a);
        _time.UtcNow = new DateTimeOffset(2026, 8, 22, 15, 0, 0, TimeSpan.Zero);   // 20 days before the 11th
        Turn(a);
        _time.UtcNow = new DateTimeOffset(2026, 9, 11, 15, 0, 0, TimeSpan.Zero);   // 10:00 local
        Turn(a);

        var weeks = _store.DatabaseStats(_time.GetUtcNow(), 0, Central)!.Weeks;

        Assert.Equal(1, weeks[^1]);   // today
        Assert.Equal(1, weeks[^2]);   // the late turn, on its local day a week back
        Assert.Equal(1, weeks[^3]);   // 20 days back
        Assert.Equal(3, weeks.Sum());
    }

    [Fact]
    public void TheBiggest_ByTheirStoredHistory()
    {
        long small = _store.Begin("small", "m")!.Value;
        _store.SaveHistory(small, new string('x', 10));
        long big = _store.Begin("big", "m")!.Value;
        _store.SaveHistory(big, new string('x', 5000));
        Turn(big);
        long middle = _store.Begin("middle", "m")!.Value;
        _store.SaveHistory(middle, new string('x', 900));
        long tiny = _store.Begin("tiny", "m")!.Value;
        _store.SaveHistory(tiny, "x");

        var biggest = _store.DatabaseStats(_time.GetUtcNow(), 0, Central)!.Biggest;

        Assert.Equal(["big", "middle", "small"], biggest.Select(b => b.Title));
        Assert.Equal(5000, biggest[0].Bytes);
        Assert.Equal(1, biggest[0].Turns);
    }

    private static SessionDbStats Sample(int[]? weeks = null) => new(48_200_000, 1_100_000, 0, 412, 3906,
        new DateTimeOffset(2026, 8, 14, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero), 0, 3515, null, 1406,
        weeks ?? [0, 0, 1, 2, 3, 2, 5, 4, 6, 5, 7, 8, 6, 7],
        [new BigSession(388, "Long transcript story", 9_400_000, 212, new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero)),
         new BigSession(7, "ComfyUI workflow cleanup", 3_100_000, 96, new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero))])
    { Today = new DateOnly(2026, 11, 29), RetentionDays = 0, Logging = true };

    [Fact]
    public void TheValues_ArePinned()
    {
        var stats = Sample();

        Assert.Equal("48.2 MB + WAL 1.1 MB", UsageText.DbFileValue(stats));   // no reclaimable part at 0
        Assert.Equal("48.2 MB + WAL 1.1 MB · 6.3 MB reclaimable", UsageText.DbFileValue(stats with { FreeBytes = 6_300_000 }));
        Assert.Equal("48.2 MB", UsageText.DbFileValue(stats with { WalBytes = 0 }));
        Assert.StartsWith("412 sessions · 3906 turns · ", UsageText.DbHoldsValue(stats));
        Assert.Equal("0 sessions · 0 turns", UsageText.DbHoldsValue(stats with { Sessions = 0, Turns = 0, Oldest = null, Newest = null }));
        Assert.Equal("logging on · forever", UsageText.DbKeptValue(true, 0, 0));
        Assert.Equal("logging off · 30 days: 41 sessions go at the next start", UsageText.DbKeptValue(false, 30, 41));
        Assert.Equal("logging on · 1 day: none go at the next start", UsageText.DbKeptValue(true, 1, 0));
        Assert.Equal("model 90% · timing not recorded · context 36% of turns", UsageText.DbMeasuredValue(stats));
    }

    [Fact]
    public void TheWeeks_Scale_ToThePeak_AndFit()
    {
        var full = UsageText.DbWeeksValue(Sample(), 40)!.Value;
        Assert.Equal("▁▁▁▂▃▂▅▄▆▅▇█▆▇   (Aug → Nov, peak 8)", full.Plain);

        var narrow = UsageText.DbWeeksValue(Sample(), 4)!.Value;
        Assert.StartsWith("▇█▆▇   (Nov → Nov, peak 8)", narrow.Plain);   // the newest weeks kept, scaled to their own peak

        Assert.Null(UsageText.DbWeeksValue(Sample([0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3]), 40));   // under two weeks of turns
    }

    [Fact]
    public void TheBiggest_AreColumns_CutNarrow()
    {
        var rows = UsageText.DbBiggestRows(Sample().Biggest, 100);
        Assert.Equal(2, rows.Count);
        Assert.StartsWith("#388  Long transcript story", rows[0].Plain);
        Assert.StartsWith("  #7  ComfyUI workflow cleanup", rows[1].Plain);
        Assert.EndsWith("2026-11-27", rows[0].Plain);
        Assert.Contains("212 turns", rows[0].Plain);

        var narrow = UsageText.DbBiggestRows(Sample().Biggest, 40);
        Assert.DoesNotContain("2026-11-27", narrow[0].Plain);   // the date goes first
    }

    [Fact]
    public void TheSection_FollowsTheTab_WithItsStops_OrSaysItCantBeRead()
    {
        var lines = UsageText.BenchLines([], null, 120, database: Sample(), about: true).ToList();
        int heading = lines.IndexOf(SectionRule.Lead + " " + UsageText.BenchDatabaseHeading);
        Assert.True(heading > 0, string.Join("\n", lines));
        Assert.StartsWith("File        48.2 MB", lines[heading + 1]);
        Assert.StartsWith("Holds       412 sessions", lines[heading + 2]);
        Assert.StartsWith("Kept        logging on · forever", lines[heading + 3]);
        Assert.StartsWith("Measured    model 90%", lines[heading + 4]);
        Assert.Contains(lines, l => l.StartsWith("Turns/week  ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Biggest     #388", StringComparison.Ordinal));

        var layout = UsageText.BenchLayout([], null, 120, _ => 1, database: Sample());
        Assert.Equal([388L, 7L], layout.Targets.Where(t => t.SessionId is not null).Select(t => t.SessionId!.Value));   // About the tests' stops after them (2026-12-02)

        var unreadable = UsageText.BenchLines([], null, 120, database: SessionDbStats.Unreadable, about: true).ToList();
        Assert.Equal(UsageText.BenchDatabaseUnreadable, unreadable[AboutAt(unreadable) - 2]);   // the section's last line, then a blank, then About the tests
        Assert.DoesNotContain(UsageText.BenchDatabaseHeading, string.Join("\n", UsageText.BenchLines([], null, 120)));   // none given: left out
    }

    /// <summary>Where About the tests' heading is: the section after the database's since 2026-12-02.</summary>
    private static int AboutAt(List<string> lines) => lines.FindIndex(line => line.Contains(UsageText.BenchAboutHeading, StringComparison.Ordinal));

    [Fact]
    public void AnEmptyStore_ShowsFile_Holds_AndKept_Only()
    {
        var empty = new SessionDbStats(4096, 0, 0, 0, 0, null, null, 0, 0, 0, 0, new int[14], []) { Today = new DateOnly(2026, 11, 29) };
        var lines = UsageText.BenchLines([], null, 120, database: empty, about: true).ToList();
        int heading = lines.IndexOf(SectionRule.Lead + " " + UsageText.BenchDatabaseHeading);

        Assert.Equal(3, AboutAt(lines) - heading - 2);   // up to the blank before About the tests (2026-12-02)
        Assert.DoesNotContain(lines, l => l.StartsWith(UsageText.DbMeasuredLabel, StringComparison.Ordinal));
    }

    [Fact]
    public void ASessionStop_MatchesNoRun()
    {
        var stop = new UsageText.BenchStop("", null, null, 5);
        var run = new Bench.BenchRun { At = DateTimeOffset.UnixEpoch, Model = "" };
        Assert.False(stop.Matches(run));
    }

    /// <summary>
    /// A zone off the hour (2026-12-03, the review's #10/#26: +5:45): a turn at 18:30 UTC is 00:15 the next local day, so it falls in that day's
    /// week, where an hour's bucket put it at 23:45 the day before; and the figures carry their zone for the dates shown.
    /// </summary>
    [Fact]
    public void AZoneOffTheHour_PutsATurnOnItsLocalDay()
    {
        var nepal = TimeZoneInfo.CreateCustomTimeZone("test+545", TimeSpan.FromMinutes(345), "test+545", "test+545");
        _time.UtcNow = new DateTimeOffset(2026, 9, 4, 18, 30, 0, TimeSpan.Zero);   // 00:15 on the 5th, local
        long a = _store.Begin("late", "m")!.Value;
        Turn(a);
        _time.UtcNow = new DateTimeOffset(2026, 9, 11, 6, 0, 0, TimeSpan.Zero);   // 11:45 on the 11th, local: the 5th is six days back

        var stats = _store.DatabaseStats(_time.GetUtcNow(), 0, nepal)!;

        Assert.Equal(1, stats.Weeks[^1]);
        Assert.Equal(0, stats.Weeks[^2]);
        Assert.Same(nepal, stats.Zone);
        Assert.EndsWith("2026-09-05 → 2026-09-05", UsageText.DbHoldsValue(stats), StringComparison.Ordinal);
    }
}

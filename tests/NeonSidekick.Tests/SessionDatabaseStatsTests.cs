using NeonSidekick.App;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;
using Xunit;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage</c> › Database's Session database section (2026-11-29, the user's ask; Bench's, then Sessions', until 2026-12-06): the store's
/// figures (file, counts, retention, the shares measured, the turns a week by the local day) and the tab's lines, Models after them.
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

    private static SessionDbStats Sample(int[]? weeks = null) => new(48_200_000, 1_100_000, 0, 412, 3906,
        new DateTimeOffset(2026, 8, 14, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero), 0, 3515, null, 1406,
        weeks ?? [0, 0, 1, 2, 3, 2, 5, 4, 6, 5, 7, 8, 6, 7])
    { Today = new DateOnly(2026, 11, 29), RetentionDays = 0, Logging = true };

    private static readonly DateTimeOffset T0 = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Two models across the saved sessions, the second in use (Models moved here from Bench, 2026-12-06).</summary>
    private static readonly UsageText.ModelsFacts TwoModels = new(
    [
        new ModelStat("qwen", 300, 9, 0, 0, 0, 0, 0, 0, T0, 0),
        new ModelStat("gemma", 30, 2, 0, 0, 0, 0, 0, 0, T0, 0),
    ], Logging: true, IsPrivate: false, Current: "gemma");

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

    /// <summary>
    /// The Database tab (2026-12-06, the user's ask; the section the Sessions tab's from 2026-12-04, Bench's until then): the section's heading,
    /// File, Holds, Kept and Measured, the week, no Biggest rows (gone, "we don't need it here"), a blank line, then Models; the unreadable store
    /// says so and Models still follows; the Sessions tab is its list alone, Bench has neither.
    /// </summary>
    [Fact]
    public void TheTab_TheSectionThenModels_NoBiggest_OrSaysItCantBeRead()
    {
        var lines = UsageText.DatabaseLines(Sample(), TwoModels, 120).ToList();
        Assert.Equal(SectionRule.Lead + " " + UsageText.SessionsDatabaseHeading, lines[0]);
        Assert.StartsWith("File        48.2 MB", lines[1]);
        Assert.StartsWith("Holds       412 sessions", lines[2]);
        Assert.StartsWith("Kept        logging on · forever", lines[3]);
        Assert.StartsWith("Measured    model 90%", lines[4]);
        int weeks = lines.FindIndex(l => l.StartsWith("Turns/week  ", StringComparison.Ordinal));
        Assert.True(weeks > 4);
        Assert.DoesNotContain(lines, l => l.StartsWith("Biggest", StringComparison.Ordinal));
        Assert.Equal("", lines[weeks + 1]);
        Assert.Equal(SectionRule.Lead + " " + UsageText.ModelsHeading, lines[weeks + 2]);
        Assert.Contains(UsageText.ModelsHeadings[0], lines[weeks + 3], StringComparison.Ordinal);
        Assert.StartsWith("qwen ", lines[weeks + 4], StringComparison.Ordinal);
        Assert.StartsWith("gemma ", lines[weeks + 5], StringComparison.Ordinal);

        var layout = UsageText.SessionsLayout([], null, null, false, "", TimeZoneInfo.Utc, _ => 1);
        Assert.Empty(layout.Targets);   // the empty list's row is no stop, and nothing follows it
        Assert.Equal(0, layout.Kept);

        var unreadable = UsageText.DatabaseLines(SessionDbStats.Unreadable, TwoModels, 120).ToList();
        Assert.Equal([SectionRule.Lead + " " + UsageText.SessionsDatabaseHeading, UsageText.BenchDatabaseUnreadable, "", SectionRule.Lead + " " + UsageText.ModelsHeading], unreadable.Take(4));
        string bench = string.Join('\n', UsageText.BenchLines([], null, 120, about: true));
        Assert.DoesNotContain(UsageText.SessionsDatabaseHeading, bench);   // Bench's no more
        Assert.DoesNotContain(SectionRule.Lead + " " + UsageText.ModelsHeading, bench);
    }

    [Fact]
    public void AnEmptyStore_ShowsFile_Holds_AndKept_Only()
    {
        var empty = new SessionDbStats(4096, 0, 0, 0, 0, null, null, 0, 0, 0, 0, new int[14]) { Today = new DateOnly(2026, 11, 29) };
        var lines = UsageText.DatabaseLines(empty, TwoModels, 120).ToList();

        Assert.Equal(SectionRule.Lead + " " + UsageText.ModelsHeading, lines[5]);   // the heading, File, Holds, Kept, a blank, then Models
        Assert.Equal("", lines[4]);
        Assert.DoesNotContain(lines, l => l.StartsWith(UsageText.DbMeasuredLabel, StringComparison.Ordinal));
    }

    /// <summary>
    /// The model in use's row drawn bold in the accent, first figure to last (2026-12-19, the user's ask; its name alone from 2026-11-30), one of few
    /// turns as any other, and no other row.
    /// </summary>
    [Theory]
    [InlineData(30)]
    [InlineData(UsageText.ModelsFewTurns - 1)]   // a row dim otherwise
    public void TheTab_TheModelInUse_IsMarked_ItsWholeRow(int turns)
    {
        var models = TwoModels with { Stats = [.. TwoModels.Stats.Select(s => s.Model == "gemma" ? s with { Turns = turns } : s)] };
        var content = UsageText.DatabaseTab(Sample(), models, 100);
        using var console = new TestConsole();
        console.Profile.Width = 104;
        var lines = ScreenPane.RenderLines(content, console, 104);
        var gemma = lines.Single(l => string.Concat(l.Select(s => s.Text)).Contains("gemma", StringComparison.Ordinal)).Where(s => s.Text.Trim().Length > 0).ToList();
        Assert.Contains(turns.ToString(System.Globalization.CultureInfo.InvariantCulture), string.Concat(gemma.Select(s => s.Text)));
        Assert.All(gemma, s =>
        {
            Assert.Equal(Theme.Accent.Foreground, s.Style.Foreground);
            Assert.True(s.Style.Decoration.HasFlag(Decoration.Bold));
        });
        var qwen = lines.Single(l => string.Concat(l.Select(s => s.Text)).Contains("qwen", StringComparison.Ordinal));
        Assert.DoesNotContain(qwen, s => s.Style.Foreground == Theme.Accent.Foreground);
    }

    [Fact]
    public void TheTab_Constants_ArePinned()
    {
        Assert.Equal("Database", UsageText.DatabaseTabTitle);
        Assert.Equal("database", UsageText.DatabaseWord);
        Assert.Equal((1, 2, 3, 4), (UsageText.SessionsTabIndex, UsageText.DatabaseTabIndex, UsageText.BenchTabIndex, UsageText.PromptTabIndex));
        Assert.Equal("the stored conversations", UsageText.SessionsWordNote);
        Assert.Equal("each model's /bench results", UsageText.BenchWordNote);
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

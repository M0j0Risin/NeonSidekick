using NeonSidekick.App;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console.Rendering;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/sessions here</c> and the "this folder" mark (2026-11-21, feature idea #4), and since 2026-12-04 the <c>/usage</c> Sessions tab's
/// layout (<see cref="UsageText.SessionsLayout"/>): the list the picker drew, its filter, and the Session database section after it.
/// </summary>
public partial class SessionsMenuTests
{
    private long SeedIn(string title, string? folder)
    {
        long id = _store.Begin(title, "llama", folder)!.Value;
        _store.AppendTurn(id, "q", "r", 0, [], [], 0, 1, 1, false, cwd: folder);
        _time.Advance(TimeSpan.FromMinutes(1));
        return id;
    }

    /// <summary>The tab's text as drawn at 100 columns, one string.</summary>
    private string Drawn(IRenderable content)
    {
        _console.Write(content);
        return _console.Output;
    }

    private UsageText.SessionsLayoutResult Layout(IReadOnlyList<SessionSummary> sessions, string filter = "", bool here = false, string? root = null, SessionDbStats? database = null) =>
        UsageText.SessionsLayout(sessions, _current, root, here, filter, ManualTimeProvider.DefaultZone, database, 96, _ => 1);

    [Fact]
    public void ARowOfThisFolder_IsMarked_AndTheFooterNamesTheFolder()
    {
        var zone = TimeZoneInfo.Utc;
        string folder = Path.Combine(_dir, "repo");
        var session = _store.Summary(SeedIn("t", folder))!;

        Assert.EndsWith(Theme.DimMarkup("· " + SessionText.HereMark), SessionsMenu.RowMarkup(session, false, zone, here: true));
        Assert.DoesNotContain(SessionText.HereMark, SessionsMenu.RowMarkup(session, false, zone));
        var footer = SessionsMenu.Footer(session, false, zone);
        Assert.True(footer.KeepLines);
        Assert.Equal("t\n" + SessionText.FolderFooter(folder), footer.Text);
        Assert.False(SessionsMenu.Footer(session with { Cwd = null }, false, zone).KeepLines);
        Assert.Equal("Sessions · this folder", SessionsMenu.HereTitle[(SessionsMenu.HereTitle.IndexOf("Sessions", StringComparison.Ordinal))..]);
        Assert.Equal(SessionsMenu.Title + " · " + folder, SessionsMenu.HereTitleFor(folder));
        Assert.Equal(SessionsMenu.HereTitle, SessionsMenu.HereTitleFor(null));
    }

    /// <summary>The list newest first, a stop a row standing for its session; the conversation on screen marked; the columns padded alike.</summary>
    [Fact]
    public void Layout_ListsTheSessions_AStopEach_TheCurrentMarked()
    {
        long a = Seed("first", 3);
        long b = Seed("second");
        _current = b;

        var layout = Layout(_store.List(0));

        Assert.Equal([b, a], layout.Targets);
        Assert.Equal([0, 1], layout.Stops);
        Assert.Equal((2, 2), (layout.Kept, layout.Total));
        string drawn = Drawn(layout.Content);
        Assert.Contains("#" + b + "  2026-09-11 14:06  1 turn   second  " + SessionsMenu.CurrentNote, drawn);
        Assert.Contains("#" + a + "  2026-09-11 14:05  3 turns  first", drawn);
    }

    /// <summary>The filter keeps the rows whose title or model holds it; one that keeps nothing leaves the dim no-match row, no stop.</summary>
    [Fact]
    public void Layout_TheFilterNarrows_AndOneThatKeepsNothing_SaysSo()
    {
        Seed("first", 3);
        long b = Seed("second");

        var narrowed = Layout(_store.List(0), "sec");
        Assert.Equal([b], narrowed.Targets);
        Assert.Equal((1, 2), (narrowed.Kept, narrowed.Total));

        var none = Layout(_store.List(0), "zzz");
        Assert.Empty(none.Targets);
        Assert.Contains(MenuFilter.NoMatchLine("zzz"), Drawn(none.Content));
    }

    [Fact]
    public void Layout_Empty_IsItsOneDimRow_HereItsOwn()
    {
        Assert.Contains(SessionsMenu.EmptyNotice, Drawn(Layout([]).Content));
        Assert.Contains(SessionText.NoneHere, Drawn(Layout([], here: true).Content));
        Assert.Empty(Layout([]).Targets);
    }

    /// <summary>The here view's rows carry no mark (2026-11-22, the review's #110): every row is this folder's; the whole list marks them.</summary>
    [Fact]
    public void Layout_Here_MarksNoRow_TheWholeListDoes()
    {
        string here = Path.Combine(_dir, "repo");
        long mine = SeedIn("from here", here);
        SeedIn("from elsewhere", Path.Combine(_dir, "other"));
        var all = _store.List(0);

        string whole = Drawn(Layout(all, root: here).Content);
        Assert.Contains("· " + SessionText.HereMark, whole);

        string heres = Drawn(Layout([.. all.Where(s => s.Id == mine)], here: true, root: here).Content)[whole.Length..];
        Assert.Contains("from here", heres);
        Assert.DoesNotContain("· " + SessionText.HereMark, heres);
    }

    /// <summary>
    /// The Session database section (Bench's until 2026-12-04) follows the list after a blank row, its biggest sessions stops for their own
    /// sessions; a filter typed hides it; the unreadable store says so; with no pane its lines print under its heading.
    /// </summary>
    [Fact]
    public void Layout_TheDatabaseFollowsTheList_ABiggestSessionAStop_AndAFilterHidesIt()
    {
        long a = Seed("first", 3);
        var stats = _store.DatabaseStats(_time.GetUtcNow(), 0, ManualTimeProvider.DefaultZone)!;

        var layout = Layout(_store.List(0), database: stats);
        string drawn = Drawn(layout.Content);
        Assert.Contains(UsageText.SessionsDatabaseHeading, drawn);
        Assert.True(drawn.IndexOf(UsageText.SessionsDatabaseHeading, StringComparison.Ordinal) > drawn.IndexOf("first", StringComparison.Ordinal));
        Assert.Equal(a, layout.Targets[0]);   // the row first, then any biggest-session row, standing for the same session
        Assert.All(layout.Targets, t => Assert.Equal(a, t));
        Assert.Equal(layout.Targets.Count, layout.Stops.Count);

        var filtered = Layout(_store.List(0), "fir", database: stats);
        Assert.Equal([a], filtered.Targets);
        Assert.DoesNotContain(UsageText.SessionsDatabaseHeading, Drawn(filtered.Content)[drawn.Length..]);

        Assert.Contains(UsageText.BenchDatabaseUnreadable, UsageText.SessionsDatabaseLines(SessionDbStats.Unreadable, 96));
        Assert.Equal(SectionRule.Lead + " " + UsageText.SessionsDatabaseHeading, UsageText.SessionsDatabaseLines(stats, 96).First());
    }
}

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
        return MenuLayout.Rows(_console.Output);
    }

    private UsageText.SessionsLayoutResult Layout(IReadOnlyList<SessionSummary> sessions, string filter = "", bool here = false, string? root = null) =>
        UsageText.SessionsLayout(sessions, _current, root, here, filter, ManualTimeProvider.DefaultZone, _ => 1);

    [Fact]
    public void ARowOfAnotherFolder_IsMarked_AndTheFooterNamesTheFolder()
    {
        var zone = TimeZoneInfo.Utc;
        string folder = Path.Combine(_dir, "repo");
        var session = _store.Summary(SeedIn("t", folder))!;

        Assert.EndsWith(Theme.DimMarkup("· " + NeonSidekick.Memory.MemoryText.OtherFolderMark), SessionsMenu.RowMarkup(session, false, zone, elsewhere: true));
        Assert.DoesNotContain(NeonSidekick.Memory.MemoryText.OtherFolderMark, SessionsMenu.RowMarkup(session, false, zone));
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
        Assert.Contains(SessionsMenu.EmptyRow, Drawn(Layout([]).Content));
        Assert.Contains(SessionText.NoneHere, Drawn(Layout([], here: true).Content));
        Assert.Empty(Layout([]).Targets);
    }

    /// <summary>The whole list marks another folder's rows alone (2026-12-20; this folder's until then); the here view's, all this folder's, carry no mark.</summary>
    [Fact]
    public void Layout_Here_MarksNoRow_TheWholeListMarksAnotherFolders()
    {
        string here = Path.Combine(_dir, "repo");
        long mine = SeedIn("from here", here);
        SeedIn("from elsewhere", Path.Combine(_dir, "other"));
        var all = _store.List(0);

        string whole = Drawn(Layout(all, root: here).Content);
        Assert.Contains("from elsewhere", whole.Split('\n').Single(l => l.Contains("· " + NeonSidekick.Memory.MemoryText.OtherFolderMark, StringComparison.Ordinal)));
        Assert.DoesNotContain("· " + SessionText.HereMark, whole);

        string heres = Drawn(Layout([.. all.Where(s => s.Id == mine)], here: true, root: here).Content)[whole.Length..];
        Assert.Contains("from here", heres);
        Assert.DoesNotContain("· " + NeonSidekick.Memory.MemoryText.OtherFolderMark, heres);
    }

    /// <summary>
    /// The tab is the list alone since 2026-12-06 (the user's ask): the Session database section, after it from 2026-12-04, is the Database
    /// tab's, so the stops are the rows alone, filtered or not.
    /// </summary>
    [Fact]
    public void Layout_IsTheListAlone()
    {
        long a = Seed("first", 3);

        var layout = Layout(_store.List(0));
        string drawn = Drawn(layout.Content);
        Assert.Contains("first", drawn);
        Assert.DoesNotContain(UsageText.SessionsDatabaseHeading, drawn);
        Assert.Equal([a], layout.Targets);
        Assert.Equal(layout.Targets.Count, layout.Stops.Count);
        Assert.Equal([a], Layout(_store.List(0), "fir").Targets);
    }
}

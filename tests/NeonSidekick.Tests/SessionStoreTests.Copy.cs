using Microsoft.Data.Sqlite;
using NeonSidekick.Llm;
using NeonSidekick.Sessions;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// <see cref="SessionStore.CopySession"/> (2026-12-20, <c>/tangent</c>): a session copied whole as one of its own, the original untouched, and every figure
/// that counts replies counting each once.
/// </summary>
public partial class SessionStoreTests
{
    private string StoreFile => Path.Combine(_dir, SessionStore.FolderName, SessionStore.FileName);

    // Every turn of a session as its columns' text, ordinal order, the copied mark and the row and session ids left out: how a copy is compared whole.
    private List<string> TurnColumns(long session)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = StoreFile, Pooling = false }.ToString());
        connection.Open();
        var names = new List<string>();
        using (var info = connection.CreateCommand())
        {
            info.CommandText = "SELECT name FROM pragma_table_info('turns') WHERE name NOT IN ('id', 'session_id', 'copied') ORDER BY cid";
            using var reader = info.ExecuteReader();
            while (reader.Read())
            {
                names.Add(reader.GetString(0));
            }
        }

        using var rows = connection.CreateCommand();
        rows.CommandText = "SELECT " + string.Join(", ", names.Select(n => "quote(" + n + ")")) + " FROM turns WHERE session_id = $id ORDER BY ordinal";
        rows.Parameters.AddWithValue("$id", session);
        using var read = rows.ExecuteReader();
        var all = new List<string>();
        while (read.Read())
        {
            all.Add(string.Join(" | ", Enumerable.Range(0, names.Count).Select(i => names[i] + "=" + read.GetString(i))));
        }

        return all;
    }

    private List<object?> CopiedMarks(long session)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = StoreFile, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT copied FROM turns WHERE session_id = $id ORDER BY ordinal";
        command.Parameters.AddWithValue("$id", session);
        using var reader = command.ExecuteReader();
        var marks = new List<object?>();
        while (reader.Read())
        {
            marks.Add(reader.IsDBNull(0) ? null : reader.GetInt64(0));
        }

        return marks;
    }

    private long SessionWithTwoTurns()
    {
        long id = Begin("Trip plan");
        var usage = new TokenUsage(100, 40, 140, 1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        _store.AppendTurn(id, "where to?", "Lisbon.", 1, ["web_search"], ["travel"], 0, 100, 40, false,
            [new WebSource(WebSourceKind.Page, "https://example.com/lisbon", "Lisbon")], model: "qwen", usage: usage, cwd: _dir, contextTokens: 90);
        _time.Advance(TimeSpan.FromMinutes(1));
        _store.AppendTurn(id, "and food?", "Pastéis.", 0, [], [], 1, 120, 30, false, model: "qwen", usage: usage, cwd: _dir, contextTokens: 120);
        _store.SaveHistory(id, "[\"original\"]");
        return id;
    }

    [Fact]
    public void CopySession_CopiesTheRowTurnsAndSources_AndLeavesTheOriginal()
    {
        long id = SessionWithTwoTurns();
        var before = _store.Load(id)!;
        var originalTurns = TurnColumns(id);
        _time.Advance(TimeSpan.FromMinutes(5));
        long version = _store.Version;

        long? copy = _store.CopySession(id, "Trip plan (tangent)", "[\"copy\"]");

        Assert.NotNull(copy);
        Assert.NotEqual(id, copy);
        Assert.True(_store.Version > version);   // the page's Sessions tab reads its list again
        var copied = _store.Load(copy!.Value)!;
        Assert.Equal("Trip plan (tangent)", copied.Summary.Title);
        Assert.Equal(TitleSource.User, copied.Summary.TitleSource);   // typed: the model never renames it
        Assert.Equal(before.Summary.StartedAt, copied.Summary.StartedAt);
        Assert.True(copied.Summary.UpdatedAt > before.Summary.UpdatedAt);
        Assert.Equal(before.Summary.Turns, copied.Summary.Turns);
        Assert.Equal(before.Summary.Cwd, copied.Summary.Cwd);
        Assert.Equal("[\"copy\"]", copied.HistoryJson);
        Assert.Equal(originalTurns, TurnColumns(copy.Value));   // every column, one added later too
        Assert.Equal([1L, 1L], CopiedMarks(copy.Value));
        Assert.Equal([null, null], CopiedMarks(id));
        Assert.Equal(before.Turns.Select(t => t.SourceList), copied.Turns.Select(t => t.SourceList));

        var after = _store.Load(id)!;   // the original as it was
        Assert.Equal(before.Summary, after.Summary);
        Assert.Equal(before.HistoryJson, after.HistoryJson);
        Assert.Equal(originalTurns, TurnColumns(id));
        Assert.Equal(2, _store.Search("Lisbon", 10).Count);   // a shared turn is found in both
    }

    [Fact]
    public void CopySession_OfASessionThatIsGone_IsNull_AndWritesNothing()
    {
        int sessions = _store.List(0).Count;
        Assert.Null(_store.CopySession(999, "x", "[]"));
        Assert.Equal(sessions, _store.List(0).Count);
    }

    [Fact]
    public void PurgingEither_LeavesTheOtherWhole()
    {
        long id = SessionWithTwoTurns();
        long copy = _store.CopySession(id, "copy", "[]")!.Value;
        long other = _store.CopySession(id, "other", "[]")!.Value;

        Assert.True(_store.Purge(id));
        Assert.Equal(2, _store.Load(copy)!.Turns.Count);
        Assert.Single(_store.Load(copy)!.Turns[0].SourceList);

        Assert.True(_store.Purge(copy));
        Assert.Equal(2, _store.Load(other)!.Turns.Count);
    }

    /// <summary>The reply figures, records, weekly bars and skill counts are the same after a copy and a copy of the copy; a turn the copy answers counts.</summary>
    [Fact]
    public void TheFigures_CountACopysTurnsOnce_AndItsOwnTurns()
    {
        long id = SessionWithTwoTurns();
        var zone = TimeZoneInfo.Utc;
        string Figures() => string.Join("\n",
            string.Join(";", _store.ModelStats()),
            string.Join(";", _store.ModelBestsByModel()),
            string.Join(",", _store.DatabaseStats(_time.GetUtcNow(), 0, zone)!.Weeks),
            _store.SkillUsageOf("travel")?.ToString() ?? "none",
            string.Join(";", _store.SkillLoads().Select(l => l.SessionId + ":" + string.Join("+", l.Skills))));
        string before = Figures();

        long copy = _store.CopySession(id, "copy", "[]")!.Value;
        Assert.Equal(before, Figures());
        long copyOfCopy = _store.CopySession(copy, "copy of copy", "[]")!.Value;
        Assert.Equal(before, Figures());
        Assert.Equal(6, _store.DatabaseStats(_time.GetUtcNow(), 0, zone)!.Turns);   // the file holds every row

        var usage = new TokenUsage(10, 5, 15, 1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        Assert.Equal(3, _store.AppendTurn(copyOfCopy, "and then?", "Porto.", 0, [], ["travel"], 0, 10, 5, false, model: "qwen", usage: usage));
        Assert.Equal(3, _store.ModelStats().Single(m => m.Model == "qwen").Turns);
        Assert.Equal(2, _store.SkillUsageOf("travel")!.Turns);
    }
}

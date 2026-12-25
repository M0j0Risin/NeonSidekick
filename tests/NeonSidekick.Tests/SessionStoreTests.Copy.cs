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

    private List<long> TurnIds(long session)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = StoreFile, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM turns WHERE session_id = $id ORDER BY ordinal";
        command.Parameters.AddWithValue("$id", session);
        using var reader = command.ExecuteReader();
        var ids = new List<long>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt64(0));
        }

        return ids;
    }

    // The figures that count replies, without the session ids a skill load names (a handed-on turn is the copy's session's then). A store reopened
    // over the same folder (the copied marks' repair runs at the open) is passed in.
    private string ReplyFigures(SessionStore? store = null)
    {
        store ??= _store;
        return string.Join("\n",
            string.Join(";", store.ModelStats()),
            string.Join(";", store.ModelBestsByModel()),
            string.Join(",", store.DatabaseStats(_time.GetUtcNow(), 0, TimeZoneInfo.Utc)!.Weeks),
            store.SkillUsageOf("travel")?.ToString() ?? "none",
            string.Join(";", store.SkillLoads().Select(l => string.Join("+", l.Skills))));
    }

    // Raw SQL on the store's file, foreign keys on (a session's delete takes its turns, as the store's own do): how an older build's rows are made.
    private void RawSql(string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = StoreFile, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON; " + sql;
        command.ExecuteNonQuery();
    }

    private long? MetaValue(string key)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = StoreFile, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM meta WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as long?;
    }

    // The first /tangent build's marks (121b1da1): every copied turn carried 1, and its repair not yet run on the file.
    private void MakeFirstBuildMarks() => RawSql("UPDATE turns SET copied = 1 WHERE copied IS NOT NULL; DELETE FROM meta WHERE key = 'copied_marks';");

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
        var originalIds = TurnIds(id);
        Assert.Equal(originalIds.Cast<object?>(), CopiedMarks(copy.Value));   // each names the turn first answered (the review series' #4)
        Assert.Equal([null, null], CopiedMarks(id));
        long copyOfCopy = _store.CopySession(copy.Value, "again", "[]")!.Value;
        Assert.Equal(originalIds.Cast<object?>(), CopiedMarks(copyOfCopy));   // a copy's copy names the same turns, not the copy's
        Assert.Equal(before.Turns.Select(t => t.SourceList), copied.Turns.Select(t => t.SourceList));

        var after = _store.Load(id)!;   // the original as it was
        Assert.Equal(before.Summary, after.Summary);
        Assert.Equal(before.HistoryJson, after.HistoryJson);
        Assert.Equal(originalTurns, TurnColumns(id));
        Assert.Equal(id, Assert.Single(_store.Search("Lisbon", 10)).Session.Id);   // a shared turn is one hit, the session it was answered in (2026-12-24)
    }

    /// <summary>
    /// A search names each shared turn's session once (2026-12-24, the review's #8: copies filled the results), plain and marked, however many shared
    /// turns match; a tangent is found by its own turns, and with the original left out its shared turns are too.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Search_NamesASharedTurnOnce_AndATangentByItsOwnTurns(bool marked)
    {
        long id = SessionWithTwoTurns();
        _store.AppendTurn(id, "Lisbon again?", "Lisbon, yes.", 0, [], [], 1, 10, 10, false);
        long copy = _store.CopySession(id, "Trip plan (tangent)", "[]")!.Value;
        long second = _store.CopySession(copy, "Trip plan (tangent 2)", "[]")!.Value;
        _store.AppendTurn(second, "and Porto?", "Porto too.", 0, [], [], 1, 10, 10, false);
        (string, string)? marks = marked ? ("<", ">") : null;
        List<long> Found(string query, long? exclude = null) => _store.Search(query, 10, exclude, marks).Select(h => h.Session.Id).ToList();

        Assert.Equal([id], Found("Lisbon"));
        Assert.Equal([second], Found("Porto"));
        Assert.Empty(Found("Lisbon", exclude: id));    // the session on screen holds those turns
        Assert.Empty(Found("Lisbon", exclude: copy));
        Assert.Equal([second], Found("Porto", exclude: id));
    }

    /// <summary>Copies of a long session's turns don't push another one out of the search (2026-12-25, the review's #24): each shared turn counts once, one left out not at all.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Search_CountsSharedTurnsOnce(bool marked)
    {
        long id = SessionWithTwoTurns();
        for (int i = 0; i < SessionStore.SearchScan / 2 + 10; i++)
        {
            _store.AppendTurn(id, "zebra zebra", "zebra", 0, [], [], 1, 10, 10, false);
        }

        long copy = _store.CopySession(id, "Trip plan (tangent)", "[]")!.Value;
        long other = SessionWithTwoTurns();
        _store.AppendTurn(other, "one zebra among " + string.Join(' ', Enumerable.Repeat("many other words", 40)), "Yes.", 0, [], [], 1, 10, 10, false);
        (string, string)? marks = marked ? ("<", ">") : null;

        Assert.Equal([id, other], _store.Search("zebra", 10, null, marks).Select(h => h.Session.Id));
        Assert.Equal([other], _store.Search("zebra", 10, copy, marks).Select(h => h.Session.Id));
        Assert.Contains("zebra", _store.Search("zebra", 10, copy, marks)[0].Snippet, StringComparison.Ordinal);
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

    /// <summary>
    /// The original's turns deleted every way (2026-12-20, the review series' #4): purged, rewound, deleted for a private conversation; the copy's shared
    /// turns are counted from then on, so the figures stay as they were before the copy.
    /// </summary>
    [Theory]
    [InlineData("purge")]
    [InlineData("rewind")]
    [InlineData("private")]
    public void TheFigures_KeepACopysSharedTurns_WhenTheOriginalsGo(string how)
    {
        long id = SessionWithTwoTurns();
        string before = ReplyFigures();
        long copy = _store.CopySession(id, "copy", "[]")!.Value;

        switch (how)
        {
            case "purge":
                Assert.True(_store.Purge(id));
                break;
            case "rewind":
                Assert.Equal(2, _store.TruncateTurns(id, 0));
                break;
            default:
                Assert.Equal(PrivateDeleteOutcome.Deleted, _store.DeleteForPrivate(id, []));
                break;
        }

        Assert.Equal(before, ReplyFigures());
        Assert.Equal([null, null], CopiedMarks(copy));
    }

    /// <summary>A copy and a copy of the copy, the first two purged: the last counts each shared turn once; the middle one purged first, the same.</summary>
    [Fact]
    public void TheFigures_CountOnce_WhenACopysCopyIsAllThatIsLeft()
    {
        long id = SessionWithTwoTurns();
        string before = ReplyFigures();
        long copy = _store.CopySession(id, "copy", "[]")!.Value;
        long copyOfCopy = _store.CopySession(copy, "copy of copy", "[]")!.Value;

        Assert.True(_store.Purge(id));
        Assert.Equal(before, ReplyFigures());
        Assert.Equal([null, null], CopiedMarks(copy));   // the lowest id inherits
        Assert.Equal(TurnIds(copy).Cast<object?>(), CopiedMarks(copyOfCopy));
        Assert.True(_store.Purge(copy));
        Assert.Equal(before, ReplyFigures());
        Assert.Equal([null, null], CopiedMarks(copyOfCopy));
    }

    /// <summary>The retention sweep takes the older original and keeps the newer copy: the copy's shared turns are counted from then on.</summary>
    [Fact]
    public void TheFigures_KeepACopysSharedTurns_WhenRetentionTakesTheOriginal()
    {
        long id = SessionWithTwoTurns();
        string before = ReplyFigures();
        _time.Advance(TimeSpan.FromDays(2));
        long copy = _store.CopySession(id, "copy", "[]")!.Value;

        Assert.Equal(1, _store.PurgeOlderThan(_time.GetUtcNow() - TimeSpan.FromDays(1)));

        Assert.Null(_store.Load(id));
        Assert.Equal(2, _store.Load(copy)!.Turns.Count);
        Assert.Equal(before, ReplyFigures());
    }

    /// <summary>
    /// The first build's marks (2026-12-21, the review series' #2): every copy said 1, so a purge of turn 1's session repointed them and a purge of their
    /// real originals promoted none. At the next open each names its first answer again, a copy's copy too; then turn 1's session goes with nothing
    /// handed on, and the real original's purge hands its replies to the copy, the figures unchanged.
    /// </summary>
    [Fact]
    public void FirstBuildMarks_AreRepairedAtOpen_EachToItsFirstAnswer()
    {
        long first = Begin("Hello");
        var usage = new TokenUsage(10, 5, 15, 1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        Assert.Equal(1, _store.AppendTurn(first, "hello", "Hi.", 0, [], [], 0, 10, 5, false, model: "qwen", usage: usage));
        Assert.Equal([1L], TurnIds(first));   // turn 1 is another session's
        long id = SessionWithTwoTurns();
        var originalIds = TurnIds(id);
        long copy = _store.CopySession(id, "copy", "[]")!.Value;
        long copyOfCopy = _store.CopySession(copy, "copy of copy", "[]")!.Value;
        MakeFirstBuildMarks();
        Assert.Equal([1L, 1L], CopiedMarks(copy));
        _store.Dispose();

        using var reopened = new SessionStore(_dir, _time);
        Assert.True(reopened.Available);   // the open, where the repair runs

        Assert.Equal(originalIds.Cast<object?>(), CopiedMarks(copy));
        Assert.Equal(originalIds.Cast<object?>(), CopiedMarks(copyOfCopy));
        Assert.Equal(2L, MetaValue("copied_marks"));
        Assert.True(reopened.Purge(first));
        Assert.Equal(originalIds.Cast<object?>(), CopiedMarks(copy));   // nothing handed on: none was turn 1's copy
        string before = ReplyFigures(reopened);
        Assert.True(reopened.Purge(id));
        Assert.Equal(before, ReplyFigures(reopened));
        Assert.Equal([null, null], CopiedMarks(copy));
        Assert.Equal(TurnIds(copy).Cast<object?>(), CopiedMarks(copyOfCopy));
    }

    /// <summary>A first-build copy whose original went before the handing on existed: the repair makes it the counted one, so its replies count again.</summary>
    [Fact]
    public void AFirstBuildCopy_WhoseOriginalIsGone_IsCountedAfterTheRepair()
    {
        long id = SessionWithTwoTurns();
        string before = ReplyFigures();
        long copy = _store.CopySession(id, "copy", "[]")!.Value;
        MakeFirstBuildMarks();
        RawSql("DELETE FROM sessions WHERE id = " + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";");   // that build's purge: no hand-on
        _store.Dispose();

        using var reopened = new SessionStore(_dir, _time);
        Assert.True(reopened.Available);

        Assert.Equal([null, null], CopiedMarks(copy));
        Assert.Equal(before, ReplyFigures(reopened));
    }

    /// <summary>A genuine copy of turn 1 keeps its mark through the repair; once the file is marked done, an open doesn't scan again.</summary>
    [Fact]
    public void ACopyOfTurnOne_KeepsItsMark_AndAMarkedFileIsNotScannedAgain()
    {
        long id = SessionWithTwoTurns();
        long copy = _store.CopySession(id, "copy", "[]")!.Value;
        Assert.Equal([1L, 2L], CopiedMarks(copy).Cast<long>());
        RawSql("DELETE FROM meta WHERE key = 'copied_marks';");
        _store.Dispose();

        using (var reopened = new SessionStore(_dir, _time))
        {
            Assert.True(reopened.Available);
            Assert.Equal([1L, 2L], CopiedMarks(copy).Cast<long>());
            Assert.Equal(2L, MetaValue("copied_marks"));
        }

        RawSql("UPDATE turns SET copied = 1 WHERE copied IS NOT NULL;");   // marked done: left as they are
        using var again = new SessionStore(_dir, _time);
        Assert.True(again.Available);
        Assert.Equal([1L, 1L], CopiedMarks(copy).Cast<long>());
    }

    /// <summary>
    /// <see cref="SessionStore.SharingTurns"/> (2026-12-21, the review series' #3): a copy, its original and a copy's copy each name the other two; an
    /// unrelated session none and is named by none; once the original is purged, the copies still share.
    /// </summary>
    [Fact]
    public void SharingTurns_NamesTheCopiesAndTheOriginal_FromEitherEnd()
    {
        long unrelated = Begin("Other");
        var usage = new TokenUsage(10, 5, 15, 1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        _store.AppendTurn(unrelated, "hello", "Hi.", 0, [], [], 0, 10, 5, false, model: "qwen", usage: usage);
        long id = SessionWithTwoTurns();
        long copy = _store.CopySession(id, "copy", "[]")!.Value;
        long copyOfCopy = _store.CopySession(copy, "copy of copy", "[]")!.Value;

        Assert.Equal([copy, copyOfCopy], _store.SharingTurns(id));
        Assert.Equal([id, copyOfCopy], _store.SharingTurns(copy));
        Assert.Equal([id, copy], _store.SharingTurns(copyOfCopy));
        Assert.Empty(_store.SharingTurns(unrelated));
        Assert.True(_store.Purge(id));
        Assert.Equal([copyOfCopy], _store.SharingTurns(copy));
        Assert.Equal([copy], _store.SharingTurns(copyOfCopy));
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

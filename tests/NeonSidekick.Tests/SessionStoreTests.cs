using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

public partial class SessionStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly SessionStore _store;

    public SessionStoreTests()
    {
        _store = new SessionStore(_dir, _time);
    }

    public void Dispose()
    {
        _store.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private long Begin(string title = "How do I wire the Vosk model?", string model = "llama")
    {
        long? id = _store.Begin(title, model);
        Assert.NotNull(id);
        return id.Value;
    }

    /// <summary>
    /// A queued history (2026-12-02, the startup-hangs plan's #4): written behind the line, and any read before that writes it first, so a load
    /// never sees an older row; a later save of the same row replaces a queued one; the close writes what's left.
    /// </summary>
    [Fact]
    public void QueueHistory_IsWrittenBehindTheLine_ReadsSeeIt_AndTheCloseWritesWhatsLeft()
    {
        long id = Begin();
        _store.QueueHistory(id, "[1]");
        _store.QueueHistory(id, "[2]");
        Assert.Equal("[2]", _store.Load(id)!.HistoryJson);   // the read wrote the queue first, the later save in place of the earlier

        // Behind the line, read through another store (2026-12-03, the review's #35): this store's own read would flush the queue itself, and
        // waiting on HistoryQueued raced the write, which empties the queue before its UPDATE runs.
        _store.QueueHistory(id, "[4]");
        Assert.True(SpinWait.SpinUntil(() =>
        {
            using var other = new SessionStore(_dir, _time);
            return other.Load(id)?.HistoryJson == "[4]";
        }, TimeSpan.FromSeconds(5)));
        _store.QueueHistory(id, "[3]");
        _store.Dispose();
        using var reopened = new SessionStore(_dir, _time);
        Assert.Equal("[3]", reopened.Load(id)!.HistoryJson);
    }

    [Fact]
    public void Begin_CreatesTheFile_AndTheRow_WithTheFirstLineAsItsTitle()
    {
        long id = Begin();

        Assert.True(File.Exists(Path.Combine(_dir, SessionStore.FolderName, SessionStore.FileName)));
        Assert.True(_store.Available);
        Assert.Equal(1, _store.Count);
        var summary = Assert.Single(_store.List(0));
        Assert.Equal(id, summary.Id);
        Assert.Equal("How do I wire the Vosk model?", summary.Title);
        Assert.Equal(TitleSource.FirstLine, summary.TitleSource);
        Assert.Equal("llama", summary.Model);
        Assert.Equal(0, summary.Turns);
        Assert.Equal(_time.GetUtcNow(), summary.StartedAt);
        Assert.Equal(_time.GetUtcNow(), summary.UpdatedAt);
        // The light read for the rule above the input row (2026-09-18): the same row, no turns loaded; null for a missing id.
        Assert.Equal(summary, _store.Summary(id));
        Assert.Null(_store.Summary(id + 1));
        Assert.True(_store.SetTitle(id, "vosk-model-wiring", TitleSource.Model));
        Assert.Equal(("vosk-model-wiring", TitleSource.Model), _store.Summary(id) is { } titled ? (titled.Title, titled.TitleSource) : default);
    }

    [Fact]
    public void CommandHistory_AppendsInOrder_ClearsAndCounts()
    {
        // Interface › Message history (2026-09-25): the table beside the sessions, the schema number untouched.
        // A read with no file yet never makes one (every profile is read at each load).
        Assert.Empty(_store.CommandHistory());
        Assert.Equal(0, _store.CommandHistoryCount);
        Assert.Equal(0, _store.ClearCommandHistory());
        Assert.False(File.Exists(Path.Combine(_dir, SessionStore.FolderName, SessionStore.FileName)));
        _store.AppendCommand("first");
        _store.AppendCommand("second");
        _store.AppendCommand("second");   // the input line de-duplicates; the store does too at the seam

        Assert.Equal(new[] { "first", "second" }, _store.CommandHistory());
        Assert.Equal(2, _store.CommandHistoryCount);
        Assert.Equal(SessionStore.SchemaVersion, _store.SchemaStored());
        Assert.Equal(3, SessionStore.SchemaVersion);
        Assert.True(_store.HasColumn("command_history", "text"));
        Assert.Equal(2, _store.ClearCommandHistory());
        Assert.Empty(_store.CommandHistory());
        Assert.Equal(0, _store.ClearCommandHistory());
    }

    [Fact]
    public void CommandHistory_KeepsTheNewestCapLines()
    {
        Assert.Equal(100, SessionStore.CommandHistoryCap);   // 1,000 until 2026-10-17
        var lines = Enumerable.Range(0, SessionStore.CommandHistoryCap + 5).Select(i => "line " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(lines.Count, _store.AddCommandHistory(lines, overwrite: false));
        _store.AppendCommand("last");

        var kept = _store.CommandHistory();
        Assert.Equal(SessionStore.CommandHistoryCap, kept.Count);
        Assert.Equal("line 6", kept[0]);
        Assert.Equal("last", kept[^1]);
    }

    /// <summary>A file from before the cap went to 100 (2026-10-17) holds more: cut at the next open, so its counts and reads see the cap at once.</summary>
    [Fact]
    public void CommandHistory_AnOlderLongerHistory_IsCutToTheCapAtOpen()
    {
        _store.AppendCommand("line 0");
        _store.Dispose();
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = Path.Combine(_dir, SessionStore.FolderName, SessionStore.FileName), Pooling = false }.ToString()))
        {
            connection.Open();
            using var insert = connection.CreateCommand();
            insert.CommandText = "INSERT INTO command_history(at, text) VALUES ('2026-10-01T00:00:00.0000000Z', $text)";
            var text = insert.Parameters.Add("$text", Microsoft.Data.Sqlite.SqliteType.Text);
            for (int i = 1; i <= SessionStore.CommandHistoryCap + 20; i++)
            {
                text.Value = "line " + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                insert.ExecuteNonQuery();
            }
        }

        using var again = new SessionStore(_dir, _time);
        Assert.Equal(SessionStore.CommandHistoryCap, again.CommandHistoryCount);
        var kept = again.CommandHistory();
        Assert.Equal(SessionStore.CommandHistoryCap, kept.Count);
        Assert.Equal("line 21", kept[0]);
        Assert.Equal("line " + (SessionStore.CommandHistoryCap + 20).ToString(System.Globalization.CultureInfo.InvariantCulture), kept[^1]);
    }

    [Fact]
    public void AddCommandHistory_AppendsOrReplaces_SkippingARepeatAtTheSeam()
    {
        _store.AppendCommand("mine");
        _store.AppendCommand("shared");

        Assert.Equal(2, _store.AddCommandHistory(["shared", "a", "a", "b"], overwrite: false));
        Assert.Equal(new[] { "mine", "shared", "a", "b" }, _store.CommandHistory());

        Assert.Equal(2, _store.AddCommandHistory(["x", "y"], overwrite: true));
        Assert.Equal(new[] { "x", "y" }, _store.CommandHistory());
    }

    [Fact]
    public void CommandHistory_SurvivesAReopen()
    {
        _store.AppendCommand("kept");
        _store.Dispose();
        using var again = new SessionStore(_dir, _time);
        Assert.Equal(new[] { "kept" }, again.CommandHistory());
    }

    [Fact]
    public void AppendTurn_NumbersTheTurns_BumpsTheCount_AndMovesUpdatedAt()
    {
        long id = Begin();
        _store.AppendTurn(id, "hello", "Hello there.", 0, [], [], 0, 10, 5, false);
        _time.Advance(TimeSpan.FromMinutes(3));
        _store.AppendTurn(id, "and then", "And then.", 2, [], [], 0, 20, 8, true);

        var record = _store.Load(id);
        Assert.NotNull(record);
        Assert.Equal(2, record.Summary.Turns);
        Assert.Equal(_time.GetUtcNow(), record.Summary.UpdatedAt);
        Assert.Equal(new[] { 1, 2 }, record.Turns.Select(t => t.Ordinal));
        Assert.Equal("hello", record.Turns[0].UserText);
        Assert.Equal("Hello there.", record.Turns[0].ReplyText);
        Assert.Equal(0, record.Turns[0].ToolCalls);
        Assert.False(record.Turns[0].Cancelled);
        Assert.Equal(2, record.Turns[1].ToolCalls);
        Assert.Equal(20, record.Turns[1].InputTokens);
        Assert.Equal(8, record.Turns[1].OutputTokens);
        Assert.True(record.Turns[1].Cancelled);
        Assert.Equal(_time.GetUtcNow(), record.Turns[1].At);
        Assert.Equal("", record.HistoryJson);   // nothing saved yet
    }

    [Fact]
    public void SaveHistory_ReplacesTheDocument()
    {
        long id = Begin();
        string first = SessionHistory.ToJson([new ChatMessage(ChatRole.User, "hello")]);
        string second = SessionHistory.ToJson([new ChatMessage(ChatRole.User, "hello"), new ChatMessage(ChatRole.Assistant, "hi")]);
        _store.SaveHistory(id, first);
        _store.SaveHistory(id, second);

        var record = _store.Load(id)!;
        Assert.Equal(second, record.HistoryJson);
        Assert.Equal(2, SessionHistory.FromJson(record.HistoryJson).Count);
    }

    [Fact]
    public void List_IsNewestUpdatedFirst_AndTheMaxCuts()
    {
        long a = Begin("a");
        _time.Advance(TimeSpan.FromMinutes(1));
        long b = Begin("b");
        _time.Advance(TimeSpan.FromMinutes(1));
        long c = Begin("c");
        _time.Advance(TimeSpan.FromMinutes(1));
        _store.AppendTurn(a, "x", "y", 0, [], [], 0, 0, 0, false);   // a is the newest again

        Assert.Equal(new[] { a, c, b }, _store.List(0).Select(s => s.Id));
        Assert.Equal(new[] { a, c }, _store.List(2).Select(s => s.Id));
    }

    [Fact]
    public void Load_OfAMissingId_IsNull()
    {
        Assert.Null(_store.Load(42));
        Assert.Equal(0, _store.Count);
        Assert.Empty(_store.List(0));
    }

    [Fact]
    public void SetTitle_TheModelsLandsOnAFirstLineTitleOnly_TheUsersAlways()
    {
        long id = Begin("first line");
        Assert.True(_store.SetTitle(id, "Vosk wiring", TitleSource.Model));
        Assert.Equal(("Vosk wiring", TitleSource.Model), (_store.Load(id)!.Summary.Title, _store.Load(id)!.Summary.TitleSource));
        Assert.False(_store.SetTitle(id, "Later answer", TitleSource.Model));   // no longer the first line
        Assert.Equal("Vosk wiring", _store.Load(id)!.Summary.Title);
        Assert.True(_store.SetTitle(id, "My notes", TitleSource.User));
        Assert.Equal(("My notes", TitleSource.User), (_store.Load(id)!.Summary.Title, _store.Load(id)!.Summary.TitleSource));
        Assert.False(_store.SetTitle(id, "Overwrite", TitleSource.Model));   // never over the user's
        Assert.Equal("My notes", _store.Load(id)!.Summary.Title);
        Assert.False(_store.SetTitle(999, "x", TitleSource.User));
    }

    [Fact]
    public void Search_FindsTheSessionsWhoseTurnsHoldEveryWord_BestTurnPerSession_WithASnippet()
    {
        long a = Begin("a");
        _store.AppendTurn(a, "How do I wire the Vosk model into the wake word?", "You pass the model's folder to the detector.", 0, [], [], 0, 0, 0, false);
        _store.AppendTurn(a, "and the vosk grammar?", "The grammar is a JSON list of phrases the Vosk recognizer accepts.", 1, [], [], 0, 0, 0, false);
        long b = Begin("b");
        _store.AppendTurn(b, "What is for dinner?", "Pasta, since the pantry has nothing else.", 0, [], [], 0, 0, 0, false);
        long c = Begin("c");
        _store.AppendTurn(c, "vosk again", "The Vosk model again.", 0, [], [], 0, 0, 0, false);

        var hits = _store.Search("vosk", 10);
        Assert.Equal(2, hits.Count);
        Assert.All(hits, hit => Assert.Contains(hit.Session.Id, new[] { a, c }));
        var forA = Assert.Single(hits, hit => hit.Session.Id == a);
        Assert.InRange(forA.Turn, 1, 2);
        Assert.Contains("Vosk", forA.Snippet, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("a", forA.Session.Title);
        // Every word must occur: "vosk grammar" is turn 2 of a alone.
        var grammar = Assert.Single(_store.Search("vosk grammar", 10));
        Assert.Equal((a, 2), (grammar.Session.Id, grammar.Turn));
        // The max cuts sessions, not turns; the excluded session is left out.
        Assert.Single(_store.Search("vosk", 1));
        Assert.Equal(c, Assert.Single(_store.Search("vosk", 10, exclude: a)).Session.Id);
        Assert.Empty(_store.Search("nothing-here", 10));
        Assert.Empty(_store.Search("   ", 10));
        Assert.Empty(_store.Search("vosk", 0));
    }

    /// <summary>
    /// The Web UI's marked search (2026-11-16, #40): with a pair, the snippet is the matching column's whole text with each match between it
    /// (the reply's when the user's line has none); without one, FTS5's own snippet, unmarked, as before.
    /// </summary>
    [Fact]
    public void Search_WithMarks_GivesTheWholeColumnMarked_AndWithoutThemTheSnippetAsBefore()
    {
        long a = Begin("a");
        _store.AppendTurn(a, "Where did I put the tax forms?", "In the drawer.", 0, [], [], 0, 0, 0, false);
        long b = Begin("b");
        _store.AppendTurn(b, "Something else entirely", "The tax office closes at five.", 0, [], [], 0, 0, 0, false);

        var marked = _store.Search("tax", 10, marks: ("<", ">"));
        Assert.Equal("Where did I put the <tax> forms?", Assert.Single(marked, h => h.Session.Id == a).Snippet);
        Assert.Equal("The <tax> office closes at five.", Assert.Single(marked, h => h.Session.Id == b).Snippet);

        var plain = _store.Search("tax", 10);
        Assert.All(plain, h => Assert.DoesNotContain("<", h.Snippet, StringComparison.Ordinal));
        Assert.Contains("tax", Assert.Single(plain, h => h.Session.Id == a).Snippet, StringComparison.Ordinal);
    }

    /// <summary>
    /// A column the caller rejects never stands for its session (the review's #8 and #21): the reply's match is taken over the user's, and a
    /// session's lower turn over its top one; a session none of whose turns pass is left out.
    /// </summary>
    [Fact]
    public void Search_WithAnAccept_TakesTheFirstColumnAndTurnItPasses()
    {
        long a = Begin("a");
        _store.AppendTurn(a, "look at secret tax", "The tax is due in May.", 0, [], [], 0, 0, 0, false);
        long b = Begin("b");
        _store.AppendTurn(b, "secret tax tax tax", "nothing here", 0, [], [], 0, 0, 0, false);
        _store.AppendTurn(b, "later", "Your tax refund came.", 0, [], [], 0, 0, 0, false);
        long c = Begin("c");
        _store.AppendTurn(c, "secret tax", "no", 0, [], [], 0, 0, 0, false);

        // Reject any column whose first match is the word after "secret", as a match inside a saved path would be.
        static bool Accept(string marked) => marked.Contains('<', StringComparison.Ordinal) && !marked.Contains("secret <tax>", StringComparison.Ordinal);
        var hits = _store.Search("tax", 10, marks: ("<", ">"), accept: Accept);

        Assert.Equal("The <tax> is due in May.", Assert.Single(hits, h => h.Session.Id == a).Snippet);
        var forB = Assert.Single(hits, h => h.Session.Id == b);
        Assert.Equal((2, "Your <tax> refund came."), (forB.Turn, forB.Snippet));
        Assert.DoesNotContain(hits, h => h.Session.Id == c);
    }

    /// <summary>The store's version moves with each write to the sessions (the review's #15), never with a read.</summary>
    [Fact]
    public void Version_MovesWithEachWrite()
    {
        long v0 = _store.Version;
        long a = Begin("a");
        long v1 = _store.Version;
        _store.AppendTurn(a, "hi", "hello", 0, [], [], 0, 0, 0, false);
        long v2 = _store.Version;
        _store.SetTitle(a, "renamed", TitleSource.User);
        long v3 = _store.Version;
        _store.List(0);
        _store.Search("hello", 5);
        Assert.Equal(v3, _store.Version);
        _store.Purge(a);
        Assert.True(v0 < v1 && v1 < v2 && v2 < v3 && v3 < _store.Version);
    }

    [Fact]
    public void Search_NeverTripsOnFts5Syntax()
    {
        long a = Begin("a");
        _store.AppendTurn(a, "a \"quoted\" NOT question*", "reply", 0, [], [], 0, 0, 0, false);

        Assert.Single(_store.Search("\"quoted\"", 10));
        Assert.Single(_store.Search("question*", 10));   // the star is a character, not a prefix operator
        Assert.Empty(_store.Search("quest*", 10));
        Assert.Single(_store.Search("NOT", 10));
        Assert.NotNull(_store.Search("- ( ) OR", 10));   // operators alone: no throw, whatever it matches
    }

    [Theory]
    [InlineData("vosk model", "\"vosk\" \"model\"")]
    [InlineData("  spaced   out ", "\"spaced\" \"out\"")]
    [InlineData("say \"hi\"", "\"say\" \"hi\"")]
    [InlineData("it's", "\"it's\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    [InlineData("\"\"", "")]
    [InlineData("", "")]
    public void FtsQuery_IsPinned(string text, string expected) => Assert.Equal(expected, SessionStore.FtsQuery(text));

    [Fact]
    public void Purge_RemovesOneSession_AndItsTurns_TheOthersStay()
    {
        long a = Begin("a");
        _store.AppendTurn(a, "vosk", "one", 0, [], [], 0, 0, 0, false);
        long b = Begin("b");
        _store.AppendTurn(b, "vosk", "two", 0, [], [], 0, 0, 0, false);

        Assert.True(_store.Purge(a));
        Assert.False(_store.Purge(a));
        Assert.Null(_store.Load(a));
        Assert.Equal(1, _store.Count);
        Assert.Equal(b, Assert.Single(_store.Search("vosk", 10)).Session.Id);   // the index followed
    }

    [Fact]
    public void PurgeOlderThan_GoesByTheLastTurn_AndPurgeAll_TakesEverything()
    {
        long old = Begin("old");
        _store.AppendTurn(old, "x", "y", 0, [], [], 0, 0, 0, false);
        _time.Advance(TimeSpan.FromDays(10));
        long recent = Begin("recent");
        _store.AppendTurn(recent, "x", "y", 0, [], [], 0, 0, 0, false);
        long touched = Begin("touched");
        _time.Advance(TimeSpan.FromDays(1));

        Assert.Equal(1, _store.PurgeOlderThan(_time.GetUtcNow().AddDays(-5)));
        Assert.Equal(new[] { touched, recent }, _store.List(0).Select(s => s.Id));
        Assert.Equal(0, _store.PurgeOlderThan(_time.GetUtcNow().AddDays(-5)));
        Assert.Equal(2, _store.PurgeAll());
        Assert.Equal(0, _store.Count);
        Assert.Empty(_store.Search("x", 10));
        Assert.Equal(0, _store.PurgeAll());
    }

    /// <summary>Every purge names the sessions it took (2026-10-28, the checkpoints plan: their file checkpoints' refs go too); none, no event.</summary>
    [Fact]
    public void EveryPurge_RaisesPurged_WithTheSessionsItTook()
    {
        var raised = new List<IReadOnlyList<long>>();
        _store.Purged += raised.Add;
        long one = Begin("one");
        long old = Begin("old");
        _store.AppendTurn(old, "x", "y", 0, [], [], 0, 0, 0, false);
        _time.Advance(TimeSpan.FromDays(10));
        long two = Begin("two");
        long three = Begin("three");
        _store.AppendTurn(two, "x", "y", 0, [], [], 0, 0, 0, false);
        _store.AppendTurn(three, "x", "y", 0, [], [], 0, 0, 0, false);

        Assert.True(_store.Purge(one));
        Assert.False(_store.Purge(one));
        Assert.Equal(1, _store.PurgeOlderThan(_time.GetUtcNow().AddDays(-5)));
        Assert.Equal(2, _store.PurgeAll());
        Assert.Equal(0, _store.PurgeAll());

        Assert.Equal(3, raised.Count);
        Assert.Equal([one], raised[0]);
        Assert.Equal([old], raised[1]);
        Assert.Equal(new[] { two, three }.Order(), raised[2].Order());
    }

    [Fact]
    public void AFileThatIsNotADatabase_IsOneWarning_AndAnEmptyStoreThatIgnoresWrites()
    {
        Directory.CreateDirectory(Path.Combine(_dir, SessionStore.FolderName));
        File.WriteAllText(Path.Combine(_dir, SessionStore.FolderName, SessionStore.FileName), "not a database at all, and long enough to have a header the library reads");
        var warnings = new List<DiagnosticEvent>();
        Action<DiagnosticEvent> capture = e => { if (e.Category == "Sessions") { warnings.Add(e); } };
        DiagnosticLog.Emitted += capture;
        try
        {
            using var store = new SessionStore(_dir, _time);
            Assert.Null(store.Begin("x", "m"));
            Assert.False(store.Available);
            store.AppendTurn(1, "x", "y", 0, [], [], 0, 0, 0, false);
            store.SaveHistory(1, "{}");
            Assert.Empty(store.List(0));
            Assert.Null(store.Load(1));
            Assert.Empty(store.Search("x", 5));
            Assert.Equal(0, store.Count);
            Assert.False(store.Purge(1));
            Assert.Equal(0, store.PurgeAll());
        }
        finally
        {
            DiagnosticLog.Emitted -= capture;
        }

        var warning = Assert.Single(warnings);
        Assert.Equal(DiagnosticLevel.Warning, warning.Level);
        Assert.StartsWith("Could not open sessions.db; sessions are off: ", warning.Message);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(2)]   // an older file is refused as well since the migrations went (2026-09-24)
    public void AnotherSchema_IsRefused_AsUnavailable_WithOneWarning(long stored)
    {
        long id = Begin();
        _store.Dispose();
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = Path.Combine(_dir, SessionStore.FolderName, SessionStore.FileName), Pooling = false }.ToString()))
        {
            connection.Open();
            using var bump = connection.CreateCommand();
            bump.CommandText = "UPDATE meta SET value = $v WHERE key = 'schema'";
            bump.Parameters.AddWithValue("$v", stored);
            bump.ExecuteNonQuery();
        }

        var warnings = new List<DiagnosticEvent>();
        Action<DiagnosticEvent> capture = e => { if (e.Category == "Sessions" && e.Level >= DiagnosticLevel.Warning) { warnings.Add(e); } };
        DiagnosticLog.Emitted += capture;
        try
        {
            using var other = new SessionStore(_dir, _time);
            Assert.False(other.Available);
            Assert.Null(other.Load(id));
        }
        finally
        {
            DiagnosticLog.Emitted -= capture;
        }

        Assert.Equal(SessionStore.SchemaMismatchWarning(stored), Assert.Single(warnings).Message);
        Assert.Equal("sessions.db is at schema 2, this version reads 3; sessions are off until it is moved away.", SessionStore.SchemaMismatchWarning(2));
    }

    [Fact]
    public void AFreshStore_HasTheTelemetryColumns_NoSkillCallsColumn_AndSchemaThree()
    {
        Begin();
        Assert.False(_store.HasColumn("sessions", "skill_calls"));
        Assert.True(_store.HasColumn("sessions", "history_json"));
        Assert.True(_store.HasColumn("turns", "tool_names"));
        Assert.True(_store.HasColumn("reflections", "skill"));
        Assert.False(_store.HasColumn("nothing", "id"));
        Assert.Equal(3, _store.SchemaStored());
    }

    [Fact]
    public void AppendTurn_KeepsTheToolNames_TheSkillsLoaded_AndTheErrors_AndSkillUsageAddsThemUp()
    {
        // Schema 3 (2026-09-19): the reflection's telemetry per turn, and the per-skill sum the reflection's catalog carries.
        long a = Begin("first");
        _store.AppendTurn(a, "deploy", "done", 3, ["read_file", "edit_file"], ["docker-deploy"], 1, 10, 5, false);
        _store.AppendTurn(a, "again", "done", 1, ["read_file"], [], 0, 10, 5, false);
        _time.Advance(TimeSpan.FromMinutes(5));
        long b = Begin("second");
        _store.AppendTurn(b, "deploy again", "done", 2, ["edit_file"], ["docker-deploy", "git-push"], 0, 10, 5, false);

        var record = _store.Load(a);
        Assert.NotNull(record);
        Assert.Equal(["read_file", "edit_file"], record.Turns[0].ToolNames);
        Assert.Equal(["docker-deploy"], record.Turns[0].SkillsLoaded);
        Assert.Equal(1, record.Turns[0].Errors);
        Assert.Equal([], record.Turns[1].SkillsLoaded);

        var usage = _store.SkillUsageOf("docker-deploy");
        Assert.NotNull(usage);
        Assert.Equal((2, 2, 1), (usage.Turns, usage.Sessions, usage.WithErrors));
        Assert.Equal(_time.GetUtcNow(), usage.LastAt);
        Assert.Equal((1, 1, 0), _store.SkillUsageOf("git-push") is { } git ? (git.Turns, git.Sessions, git.WithErrors) : default);
        // A name that is a prefix or a suffix of another never matches (the cell is fenced by the separator; instr, not LIKE).
        Assert.Null(_store.SkillUsageOf("docker"));
        Assert.Null(_store.SkillUsageOf("deploy"));
        Assert.Null(_store.SkillUsageOf("git_push"));   // an underscore is a LIKE wildcard; instr reads it as itself
        Assert.Equal("read_file,edit_file", SessionStore.JoinNames(["read_file", "edit_file"]));
        Assert.Equal("", SessionStore.JoinNames([]));
        Assert.Equal(["a", "b"], SessionStore.SplitNames("a,b"));
        Assert.Empty(SessionStore.SplitNames(""));
    }

    [Fact]
    public void RecordReflection_KeepsTheRow_AndTheMarksReadTheNewestWrite()
    {
        long id = Begin();
        _store.AppendTurn(id, "deploy", "done", 4, ["read_file"], [], 0, 1, 1, false);
        var events = new List<DiagnosticEvent>();
        Action<DiagnosticEvent> capture = e => { if (e.Category == "Sessions") { events.Add(e); } };
        DiagnosticLog.Emitted += capture;
        try
        {
            Assert.Null(_store.LastReflectionWrite());
            _store.RecordReflection(new ReflectionRow(id, 1, false, ReflectionRow.NothingOutcome, "", "", 1, 100, 10));
            Assert.Null(_store.LastReflectionWrite());   // nothing written yet
            _time.Advance(TimeSpan.FromMinutes(1));
            _store.RecordReflection(new ReflectionRow(id, 1, false, ReflectionRow.Learned, "docker-deploy", ReflectionRow.Created, 2, 200, 20));
            _time.Advance(TimeSpan.FromMinutes(1));
            _store.RecordReflection(new ReflectionRow(null, 0, true, ReflectionRow.Learned, "docker-deploy", ReflectionRow.Updated, 3, 300, 30));   // a /learn sessions pass
            _time.Advance(TimeSpan.FromMinutes(1));
            _store.RecordReflection(new ReflectionRow(id, 1, true, ReflectionRow.Learned, "git-push", ReflectionRow.Created, 1, 50, 5));
        }
        finally
        {
            DiagnosticLog.Emitted -= capture;
        }

        var newest = _store.LastReflectionWrite();
        Assert.NotNull(newest);
        Assert.Equal(("git-push", ReflectionRow.Created, _time.GetUtcNow()), (newest.Skill, newest.Action, newest.At));
        var docker = _store.LastReflectionOf("docker-deploy");
        Assert.NotNull(docker);
        Assert.Equal((ReflectionRow.Updated, _time.GetUtcNow() - TimeSpan.FromMinutes(1)), (docker.Action, docker.At));
        Assert.Equal(2, _store.ReflectionWrites("docker-deploy"));
        Assert.Equal(0, _store.ReflectionWrites("nothing"));
        Assert.Null(_store.LastReflectionOf("nothing"));
        Assert.Equal([
            "Reflection recorded: nothing on session 1 turn 1",
            "Reflection recorded: learned docker-deploy (created) on session 1 turn 1",
            "Reflection recorded: learned docker-deploy (updated) on a /learn sessions pass",
            "Reflection recorded: learned git-push (created) on session 1 turn 1",
        ], events.Where(e => e.Level == DiagnosticLevel.Info).Select(e => e.Message));

        // A purge takes the session's reflections with it; the pass's row (no session) goes with an older-than purge past its time, or purge all.
        Assert.True(_store.Purge(id));
        var pass = _store.LastReflectionWrite();
        Assert.NotNull(pass);
        Assert.Equal(("docker-deploy", ReflectionRow.Updated), (pass.Skill, pass.Action));
        Assert.Equal(0, _store.PurgeOlderThan(_time.GetUtcNow() - TimeSpan.FromMinutes(5)));
        Assert.NotNull(_store.LastReflectionWrite());
        _store.PurgeOlderThan(_time.GetUtcNow());
        Assert.Null(_store.LastReflectionWrite());
    }

    [Fact]
    public void SearchAny_FindsASessionSharingAnyWord_TheMostSharedFirst()
    {
        long a = Begin("a");
        _store.AppendTurn(a, "How do I wire the Vosk model into the wake word?", "You pass the model's folder to the detector.", 0, [], [], 0, 0, 0, false);
        long b = Begin("b");
        _store.AppendTurn(b, "What is for dinner?", "Pasta.", 0, [], [], 0, 0, 0, false);
        long c = Begin("c");
        _store.AppendTurn(c, "the wake word again", "The wake word.", 0, [], [], 0, 0, 0, false);

        var hits = _store.SearchAny(["vosk", "wake"], 5);
        Assert.Equal([a, c], hits.Select(h => h.Session.Id));   // a shares both words
        Assert.Equal([c], _store.SearchAny(["vosk", "wake"], 5, exclude: a).Select(h => h.Session.Id));
        Assert.Empty(_store.SearchAny(["dinner"], 5, exclude: b));
        Assert.Empty(_store.SearchAny([], 5));
        Assert.Equal("\"vosk\" OR \"wake\"", SessionStore.FtsQueryAny(["vosk", "wake"]));
        Assert.Equal("\"a\"\"b\"", SessionStore.FtsQueryAny(["a\"b"]));
        Assert.Equal("", SessionStore.FtsQueryAny(["", " "]));
    }

    [Fact]
    public void AFreshStoreOverTheSameFile_ReadsWhatTheOldOneWrote()
    {
        long id = Begin("kept");
        _store.AppendTurn(id, "hello", "hi", 0, [], [], 0, 1, 1, false);
        _store.Dispose();

        using var again = new SessionStore(_dir, _time);
        var record = again.Load(id);
        Assert.NotNull(record);
        Assert.Equal("kept", record.Summary.Title);
        Assert.Equal("hello", Assert.Single(record.Turns).UserText);
    }

    [Fact]
    public void Dispose_ClosesTheFile_SoTheFolderCanGo()
    {
        Begin();
        _store.Dispose();
        Directory.Delete(_dir, recursive: true);
        Assert.False(Directory.Exists(_dir));
    }

    [Fact]
    public void Words_AndStamps_ArePinned()
    {
        Assert.Equal("first-line", SessionStore.Word(TitleSource.FirstLine));
        Assert.Equal("model", SessionStore.Word(TitleSource.Model));
        Assert.Equal("user", SessionStore.Word(TitleSource.User));
        Assert.Equal("2026-09-11T21:05:30.0000000Z", SessionStore.Stamp(_time.GetUtcNow()));
        Assert.Equal("sessions.db", SessionStore.FileName);
        Assert.Equal(3, SessionStore.SchemaVersion);   // 1 until later on 2026-09-18, 2 until 2026-09-19
        Assert.Equal(Path.Combine("db", "sessions"), SessionStore.FolderName);   // the profile's root until 2026-10-10
        Assert.Equal(Path.Combine(Path.GetFullPath(_dir), "db", "sessions", "sessions.db"), _store.FilePath);
    }

    /// <summary>
    /// The review of 2026-10-11: a store an older build left at the profile's root moves into db\sessions at the open, its history with it;
    /// a file already in the folder is never overwritten.
    /// </summary>
    [Fact]
    public void AnOldRootFile_MovesIntoTheFolder_WithItsHistory()
    {
        string home = Path.Combine(_dir, "old-profile");
        long id;
        using (var older = new SessionStore(Path.Combine(_dir, "seed"), _time))
        {
            id = older.Begin("from before the move", "llama")!.Value;
        }

        Directory.CreateDirectory(home);
        foreach (string file in Directory.GetFiles(Path.Combine(_dir, "seed", SessionStore.FolderName)))
        {
            File.Move(file, Path.Combine(home, Path.GetFileName(file)));   // the layout before 2026-10-10: the file at the root
        }

        using (var store = new SessionStore(home, _time))
        {
            Assert.Equal(Path.Combine(Path.GetFullPath(home), SessionStore.FolderName, SessionStore.FileName), store.FilePath);
            Assert.False(File.Exists(Path.Combine(home, SessionStore.FileName)));
            Assert.Equal("from before the move", Assert.Single(store.List(0)).Title);
            Assert.Equal(id, store.List(0)[0].Id);
        }

        File.WriteAllText(Path.Combine(home, SessionStore.FileName), "a stray copy");
        Assert.Equal(Path.Combine(home, SessionStore.FolderName, SessionStore.FileName), LegacyStoreMove.Resolve(Path.Combine(home, SessionStore.FileName), Path.Combine(home, SessionStore.FolderName, SessionStore.FileName), "Sessions"));
        Assert.Equal("a stray copy", File.ReadAllText(Path.Combine(home, SessionStore.FileName)));   // both there: neither touched
    }

    [Fact]
    public void TheMovesLogLines_ArePinned()
    {
        Assert.Equal("moved a to b, its folder since 2026-10-10", LegacyStoreMove.MovedLogLine("a", "b"));
        Assert.Equal("could not move a to b (busy); reading it where it is, and trying again at the next start", LegacyStoreMove.NotMovedLogLine("a", "b", "busy"));
    }

    [Fact]
    public void SessionLogLines_ArePinned()
    {
        Assert.Equal("Session 12 begun: \"first line\"", SessionStore.BegunLogLine(12, "first line\nmore"));
        Assert.Equal("Session 12: turn appended", SessionStore.AppendedLogLine(12, false));
        Assert.Equal("Session 12: turn appended (canceled)", SessionStore.AppendedLogLine(12, true));
        Assert.Equal("Session 12: history saved (24,000 chars)", SessionStore.HistorySavedLogLine(12, 24000));
        Assert.Equal("Session 12 titled by the model: \"a-slug\"", SessionStore.TitledLogLine(12, "a-slug", TitleSource.Model));
        Assert.Equal("Session 12 titled by the user: \"My chat\"", SessionStore.TitledLogLine(12, "My chat", TitleSource.User));
        Assert.Equal("Purged session 12", SessionStore.PurgedLogLine(12));
        Assert.Equal("Purged 4 sessions last updated before 2026-08-20 21:05:00 UTC", SessionStore.PurgedOlderLogLine(4, new DateTimeOffset(2026, 8, 20, 14, 5, 0, TimeSpan.FromHours(-7))));
        Assert.Equal("Purged all sessions (9)", SessionStore.PurgedAllLogLine(9));
    }
    /// <summary>
    /// <c>/rewind</c>'s cut (2026-09-30): the rows past the ordinal go, search forgets them through the trigger, the count
    /// follows so the next turn carries on from there, and the reflections stay (their skills were really written).
    /// </summary>
    [Fact]
    public void TruncateTurns_DropsTheLaterRows_AndTheNextAppendCarriesOn()
    {
        long id = Begin();
        Assert.Equal(1, _store.AppendTurn(id, "how do I wire vosk", "like so", 0, [], [], 0, 1, 1, false));
        Assert.Equal(2, _store.AppendTurn(id, "and the grammar", "a list", 0, [], [], 0, 1, 1, false));
        Assert.Equal(3, _store.AppendTurn(id, "what about kokoro", "it speaks", 0, [], [], 0, 1, 1, false));
        _store.RecordReflection(new ReflectionRow(id, 3, false, ReflectionRow.Learned, "voices", "created", 1, 1, 1));
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(2, _store.TruncateTurns(id, 1));

        var record = _store.Load(id)!;
        Assert.Equal(["how do I wire vosk"], record.Turns.Select(t => t.UserText));
        Assert.Equal(1, record.Summary.Turns);
        Assert.Equal(_time.GetUtcNow(), record.Summary.UpdatedAt);
        Assert.Empty(_store.Search("kokoro", 10));
        Assert.Single(_store.Search("vosk", 10));
        Assert.Equal(1, _store.ReflectionWrites("voices"));
        Assert.Equal(2, _store.AppendTurn(id, "and piper", "too", 0, [], [], 0, 1, 1, false));
        Assert.Equal(0, _store.TruncateTurns(id, 5));   // past the end: nothing goes
        Assert.Equal(2, _store.Summary(id)!.Turns);
        Assert.Equal(2, _store.TruncateTurns(id, 0));
        Assert.Equal(0, _store.Summary(id)!.Turns);
        Assert.Equal(1, _store.AppendTurn(id, "again", "yes", 0, [], [], 0, 1, 1, false));
    }
}

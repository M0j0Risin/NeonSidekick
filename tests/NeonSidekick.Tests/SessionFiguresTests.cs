using Microsoft.Data.Sqlite;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Office;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary><c>/usage</c> › Database's 📗 export and 🧹 reclaim (2026-12-31): the figures read, the workbook, no message in it, and the file made smaller.</summary>
public sealed class SessionFiguresTests : IDisposable
{
    private const string Marker = "zanzibarquux";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();   // UTC-07:00
    private SessionStore _store;

    public SessionFiguresTests() => _store = new SessionStore(_dir, _time);

    public void Dispose()
    {
        _store.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string FilePath => Path.Combine(_dir, SessionStore.FolderName, SessionStore.FileName);

    private SqliteConnection Another()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = FilePath, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static List<string[]> Rows(byte[] book, string sheet) =>
        [.. OfficeWriterTests.Read(book, new OfficeRequest(Sheet: sheet)).Split('\n').Where(l => l.StartsWith("| ", StringComparison.Ordinal) && char.IsAsciiDigit(l[2]))
            .Select(l => l.Split(" | ").Select(c => c.Trim(' ', '|')).Skip(1).ToArray())];

    private static string Cell(List<string[]> rows, int row, string column) => rows[row][Array.IndexOf(rows[0], column)];

    /// <summary>Two sessions: one with a timed turn, a turn from before the model column and a side turn; one whose title could pass for a formula.</summary>
    private (long First, long Second) Seed()
    {
        long first = _store.Begin("Trip plan", "Qwen", _dir)!.Value;
        var usage = new TokenUsage(100, 40, 140, 1, TimeSpan.FromSeconds(1.25), TimeSpan.FromSeconds(2), Reasoning: 12);
        _store.AppendTurn(first, Marker + " asked", Marker + " answered", 3, ["read_file", "web_fetch"], [], 5, 100, 40, false, model: "qwen", usage: usage, cwd: _dir, contextTokens: 900);
        _store.AppendTurn(first, Marker, Marker, 0, [], [], 0, 10, 20, true);
        _store.SaveHistory(first, "[{\"m\":\"" + Marker + "\"}]");
        _store.AppendCommand(Marker + " typed");
        _time.Advance(TimeSpan.FromHours(1));
        long second = _store.Begin("=1+1", "gemma")!.Value;
        _store.AppendTurn(second, Marker, Marker, 0, [], [], 0, 1, 2, false, model: "/claude");
        _store.AppendTurn(second, Marker, Marker, 0, [], [], 0, 1, 2, false, model: "gemma");
        return (first, second);
    }

    private byte[] Workbook()
    {
        var (figures, error) = _store.Figures();
        Assert.Null(error);
        return SessionFiguresExport.Workbook(figures!, _time);
    }

    [Fact]
    public void TheWorkbook_HasThreeValidSheets_ItsModelsTheTabs()
    {
        var (first, second) = Seed();
        byte[] book = Workbook();

        OfficeSchema.ValidWorkbook(book);
        var models = Rows(book, SessionFiguresText.ModelsSheet);
        var sessions = Rows(book, SessionFiguresText.SessionsSheet);
        var turns = Rows(book, SessionFiguresText.TurnsSheet);
        Assert.Equal(SessionFiguresText.ModelsColumns, models[0]);
        Assert.Equal(SessionFiguresText.SessionsColumns, sessions[0]);
        Assert.Equal(SessionFiguresText.TurnsColumns, turns[0]);

        // The tab's rows in its order, the side turn's model left out as there; "Qwen" and "qwen" one model.
        var shown = UsageText.ModelsShown(_store.ModelStats());
        Assert.Equal(shown.Select(m => m.Model), models.Skip(1).Select(r => r[0]));
        Assert.Equal(2, shown.Count);
        Assert.Equal(("2", "1", "1.5", "100", "50", "30", "20", "1"),
            (Cell(models, 1, "Turns"), Cell(models, 1, "Sessions"), Cell(models, 1, "Calls/turn"), Cell(models, 1, "Errors %"), Cell(models, 1, "Canceled %"),
                Cell(models, 1, "Output/turn"), Cell(models, 1, "Output tok/s"), Cell(models, 1, "Turns timed")));
        Assert.Equal(("0", ""), (Cell(models, 2, "Turns timed"), Cell(models, 2, "Output tok/s")));

        // Newest first; a title is text, never a formula; the errors capped at a turn's calls, as the tab counts them; local times.
        Assert.Equal([second.ToString(), first.ToString()], sessions.Skip(1).Select(r => r[0]));
        Assert.Equal("=1+1", Cell(sessions, 1, "Title"));
        Assert.DoesNotContain("<f>", OfficeWriterTests.Part(book, "xl/worksheets/sheet2.xml"), StringComparison.Ordinal);
        Assert.Equal(("Trip plan", _dir, "2", "3", "3", "1", "110", "60", "20"),
            (Cell(sessions, 2, "Title"), Cell(sessions, 2, "Folder").Replace(@"\\", @"\", StringComparison.Ordinal), Cell(sessions, 2, "Turns"), Cell(sessions, 2, "Tool calls"), Cell(sessions, 2, "Errors"),
                Cell(sessions, 2, "Canceled"), Cell(sessions, 2, "Input tokens"), Cell(sessions, 2, "Output tokens"), Cell(sessions, 2, "Output tok/s")));
        var local = _time.GetUtcNow().ToOffset(TimeSpan.FromHours(-7));
        Assert.StartsWith(local.ToString("yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture), Cell(sessions, 1, "Started"));

        Assert.Equal(5, turns.Count);
        int timed = turns.FindIndex(r => r[Array.IndexOf(turns[0], "Tool calls")] == "3");
        Assert.Equal((first.ToString(), "1", "qwen", "read_file, web_fetch", "3", "100", "40", "12", "900", "1.25", "2", "20"),
            (Cell(turns, timed, "Session"), Cell(turns, timed, "Turn"), Cell(turns, timed, "Model"), Cell(turns, timed, "Tools used"), Cell(turns, timed, "Errors"),
                Cell(turns, timed, "Input tokens"), Cell(turns, timed, "Output tokens"), Cell(turns, timed, "Thinking tokens"), Cell(turns, timed, "Context tokens"),
                Cell(turns, timed, "First token (s)"), Cell(turns, timed, "Output time (s)"), Cell(turns, timed, "Output tok/s")));
        int untagged = turns.FindIndex(r => r[1] == "2" && r[0] == first.ToString());
        Assert.Equal(("Qwen", _dir, "", ""), (Cell(turns, untagged, "Model"), Cell(turns, untagged, "Folder").Replace(@"\\", @"\", StringComparison.Ordinal), Cell(turns, untagged, "First token (s)"), Cell(turns, untagged, "Output tok/s")));   // its session's
    }

    /// <summary>The user's pick: figures and titles, never what they or the model wrote.</summary>
    [Fact]
    public void NoMessageIsInTheFile()
    {
        Seed();
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(Workbook()));
        Assert.All(zip.Entries, entry =>
        {
            using var reader = new StreamReader(entry.Open());
            Assert.DoesNotContain(Marker, reader.ReadToEnd(), StringComparison.OrdinalIgnoreCase);
        });
    }

    /// <summary>A <c>/tangent</c> copy's carried turns count once; a session left with none of its own still has its row.</summary>
    [Fact]
    public void ACopysTurns_CountOnce()
    {
        var (first, _) = Seed();
        long copy = _store.CopySession(first, "Trip plan (tangent)", "[]")!.Value;

        var figures = _store.Figures().Figures!;

        Assert.Equal(4, figures.Turns.Count);
        Assert.Equal(3, figures.Sessions.Count);
        Assert.Equal((0, 0L, 0L), figures.Sessions.Where(s => s.Id == copy).Select(s => (s.Turns, s.Input, s.TimedOutput)).Single());
        Assert.Equal(figures.Turns.Count, figures.Models.Sum(m => m.Turns));
        Assert.Equal(figures.Turns.Count, figures.Sessions.Sum(s => s.Turns));
    }

    /// <summary>An older file whose columns can't be added now: what isn't there reads blank, the rest as ever.</summary>
    [Fact]
    public void MissingColumns_ReadBlank()
    {
        Seed();
        _store.Dispose();
        using (var raw = Another())
        {
            Run(raw, "ALTER TABLE sessions DROP COLUMN cwd; ALTER TABLE turns DROP COLUMN model; ALTER TABLE turns DROP COLUMN output_ms; ALTER TABLE turns DROP COLUMN timed_output; ALTER TABLE turns DROP COLUMN cwd;"
                + " ALTER TABLE turns DROP COLUMN context_tokens; ALTER TABLE turns DROP COLUMN first_token_ms; ALTER TABLE turns DROP COLUMN reasoning_tokens; ALTER TABLE turns DROP COLUMN copied;");
        }

        _store = new SessionStore(_dir, _time) { BeforeColumnAdds = () => throw new SqliteException("database is locked", 5) };
        var (figures, error) = _store.Figures();

        Assert.Null(error);
        Assert.Equal((2, 4), (figures!.Sessions.Count, figures.Turns.Count));
        Assert.All(figures.Turns, t => Assert.Equal((null, null, null, null, null, null), (t.Folder, t.Reasoning, t.Context, t.FirstTokenMs, t.TimedOutput, t.OutputMs)));
        Assert.All(figures.Sessions, s => Assert.Null(s.Folder));
        OfficeSchema.ValidWorkbook(SessionFiguresExport.Workbook(figures, _time));
    }

    [Fact]
    public void Write_AStoreThatCantBeRead_IsAnError_AndMakesNoFile()
    {
        string work = Path.Combine(_dir, "work");
        Directory.CreateDirectory(work);
        var files = new WorkingDirectory(() => work, _time);
        var (target, refusal) = SessionFiguresExport.Plan(files, _time);
        var planned = _time.GetLocalNow();
        Assert.Null(refusal);
        Assert.Equal((SessionFiguresText.NoneSaved, false), SessionFiguresExport.Write(target!, _store, _time));

        Seed();
        _store.Dispose();
        var (line, failed) = SessionFiguresExport.Write(target!, _store, _time);
        Assert.Equal((SessionFiguresText.Unread(SessionStore.Unavailable), true), (line, failed));
        Assert.Empty(Directory.GetFiles(work));

        _store = new SessionStore(_dir, _time);
        File.WriteAllText(target!.Full, "mine");   // taken since the plan: the next name, never over it
        var (said, bad) = SessionFiguresExport.Write(target, _store, _time);
        Assert.False(bad, said);
        Assert.Equal(SessionFiguresText.Exported(2, SessionFiguresText.FileName(planned, 2)), said);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(work, SessionFiguresText.FileName(planned, 1))));
    }

    // ── Reclaim ─────────────────────────────────────────────────────────────

    /// <summary>A kept session and one deleted, big enough to leave free pages, its words a marker's.</summary>
    private long Deleted()
    {
        long kept = _store.Begin("kept", "llama")!.Value;
        _store.AppendTurn(kept, "the lighthouse", "stands", 0, [], [], 0, 1, 1, false);
        long gone = _store.Begin("gone", "llama")!.Value;
        for (int i = 0; i < 40; i++)
        {
            _store.AppendTurn(gone, Marker + i + " " + new string('x', 20_000), Marker, 0, [], [], 0, 1, 1, false);
        }

        _store.SaveHistory(gone, "[\"" + string.Concat(Enumerable.Repeat(Marker + " ", 60_000)) + "\"]");
        Assert.NotNull(_store.Load(gone));   // the queued history written
        Assert.True(_store.Purge(gone));
        return kept;
    }

    private long Free() => _store.DatabaseStats(_time.GetUtcNow(), 0)!.FreeBytes;

    private string FileText()
    {
        using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, System.Text.Encoding.Latin1);
        return reader.ReadToEnd();
    }

    [Fact]
    public void Reclaim_ShrinksTheFile_KeepsEverySession_AndTheDeletedWordsAreGone()
    {
        long kept = Deleted();
        Assert.True(Free() >= UsageText.ReclaimMinBytes);
        _store.AppendCommand("a line of history");

        var done = _store.Reclaim();

        Assert.Equal((TidyOutcome.Done, (string?)null), (done.Outcome, done.Error));
        Assert.True(done.After < done.Before - UsageText.ReclaimMinBytes, $"{done.Before} to {done.After}");
        Assert.Equal(0, Free());
        Assert.False(_store.PrivateTidyOwed);
        Assert.DoesNotContain(Marker, FileText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(kept, Assert.Single(_store.List(0)).Id);
        Assert.Single(_store.Load(kept)!.Turns);
        Assert.Single(_store.Search("lighthouse", 5));
        Assert.Empty(_store.Search(Marker + "1", 5));
        Assert.Contains("a line of history", _store.CommandHistory());
    }

    /// <summary>Another window writing: within the bounded wait, a sentence and nothing lost; it works once that window is done.</summary>
    [Fact]
    public void Reclaim_WhileAnotherWindowWrites_IsBusy_ThenWorks()
    {
        Deleted();
        long before = Free();
        using (var other = Another())
        {
            Run(other, "BEGIN IMMEDIATE");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var done = _store.Reclaim();
            Assert.Equal(TidyOutcome.Busy, done.Outcome);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), clock.Elapsed.ToString());
            Run(other, "ROLLBACK");
        }

        Assert.Equal(before, Free());
        Assert.Single(_store.List(0));
        Assert.Equal(TidyOutcome.Done, _store.Reclaim().Outcome);
    }

    /// <summary>Another window reading holds back only the checkpoint: the space is freed, and the file shrinks at the store's close once that window lets go.</summary>
    [Fact]
    public void Reclaim_WhileAnotherWindowReads_IsHeld_AndTheCloseFinishesIt()
    {
        Deleted();
        long big = new FileInfo(FilePath).Length;
        using (var other = Another())
        {
            Run(other, "BEGIN");
            using (var read = other.CreateCommand())
            {
                read.CommandText = "SELECT count(*) FROM sessions";
                read.ExecuteScalar();
            }

            var done = _store.Reclaim();
            Assert.Equal(TidyOutcome.Held, done.Outcome);
            Assert.True(_store.PrivateTidyOwed);
            Assert.Equal(0, Free());
            Run(other, "ROLLBACK");
        }

        _store.Dispose();
        Assert.True(new FileInfo(FilePath).Length < big - UsageText.ReclaimMinBytes);
        Assert.DoesNotContain(Marker, FileText(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A private delete's cleanup still owed when a reclaim is held up too keeps its own words (2027-01-01, the last-10 review's second series, its #30):
    /// the next try says the deleted text may still be there, never that only space is.
    /// </summary>
    [Fact]
    public void AReclaimHeldUp_KeepsAPrivateDeletesWords()
    {
        long id = _store.Begin("Secret", "Qwen", _dir)!.Value;
        _store.AppendTurn(id, Marker, Marker, 0, [], [], 0, 1, 2, false);
        var warned = new List<string>();
        void Keep(Diagnostics.DiagnosticEvent entry) => warned.Add(entry.Message);
        using (var other = Another())
        {
            Run(other, "BEGIN");
            using (var read = other.CreateCommand())
            {
                read.CommandText = "SELECT count(*) FROM sessions";
                read.ExecuteScalar();
            }

            Assert.Equal(PrivateDeleteOutcome.Deleted, _store.DeleteForPrivate(id, []));
            Assert.True(_store.PrivateTidyOwed);
            Assert.Equal(TidyOutcome.Held, _store.Reclaim().Outcome);
            Diagnostics.DiagnosticLog.Emitted += Keep;
            try
            {
                _store.RetryPrivateTidy();
            }
            finally
            {
                Diagnostics.DiagnosticLog.Emitted -= Keep;
            }

            Run(other, "ROLLBACK");
        }

        Assert.Contains(SessionStore.TidyFailedWarning("another window holds the file"), warned);
    }

    [Fact]
    public void TheWords_NameTheSizes_TheCountAndTheReason()
    {
        Assert.Equal(("(reclaimed 16.6 MB · the session database is now 93.8 MB)", false), SessionFiguresText.Reclaimed(new SessionReclaim(TidyOutcome.Done, 110_400_000, 93_800_000)));
        Assert.All(new[] { TidyOutcome.Busy, TidyOutcome.Full, TidyOutcome.Failed }, o => Assert.True(SessionFiguresText.Reclaimed(new SessionReclaim(o, 1, 1, "bad")).Failed));
        Assert.False(SessionFiguresText.Reclaimed(new SessionReclaim(TidyOutcome.Held, 1, 1)).Failed);
        Assert.Contains("disk space", SessionFiguresText.Reclaimed(new SessionReclaim(TidyOutcome.Full, 1, 1)).Line, StringComparison.Ordinal);
        Assert.Contains(": bad.", SessionFiguresText.Reclaimed(new SessionReclaim(TidyOutcome.Failed, 1, 1, "bad")).Line, StringComparison.Ordinal);
        Assert.StartsWith("Export the figures of 412 saved sessions to a spreadsheet? It holds titles and folders, but no messages.\nC:", SessionFiguresText.Question(412, "C:\\x"));
        Assert.StartsWith("Export the saved session's figures to a spreadsheet?", SessionFiguresText.Question(1, "x"));
        Assert.Equal("neon-sessions-2026-12-31-1504.xlsx", SessionFiguresText.FileName(new DateTimeOffset(2026, 12, 31, 15, 4, 0, TimeSpan.Zero), 1));
        Assert.Equal("(wrote the figures of 1 session to a.xlsx)", SessionFiguresText.Exported(1, "a.xlsx"));
    }
}

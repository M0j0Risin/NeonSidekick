using System.Text;
using NeonSidekick.App;
using NeonSidekick.Claude;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// Private conversations' pure parts (2026-11-25, the private-conversations plan): the store's delete leaves no trace in the file or its WAL, the
/// input lines' ids, the rule's 🕶️, Claude's command lines, the hidden log line and crash entry, the result lines' counts.
/// </summary>
public sealed class PrivateConversationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();

    public void Dispose()
    {
        PrivateMode.HideLog = false;
        PrivateMode.HidAtExit = false;
        PrivateMode.Active = false;
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static bool FileHolds(string path, string marker)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        byte[] bytes = File.ReadAllBytes(path);
        return Holds(bytes, Encoding.UTF8.GetBytes(marker)) || Holds(bytes, Encoding.UTF8.GetBytes(marker.ToLowerInvariant()));
    }

    private static bool Holds(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;

    /// <summary>
    /// The switch's delete (the plan's proof of 2026-11-25): a session rewritten over several turns, then shrunk, then deleted with its input lines; no
    /// copy of the marker is left in the database file or its WAL, the FTS index's lower-cased terms included, and the other session stays.
    /// </summary>
    [Fact]
    public void DeleteForPrivate_LeavesTheMarkerNowhere_InTheFileOrItsWal_AndKeepsTheRest()
    {
        const string Marker = "ZebraQuartzMarker";
        long keep;
        CommandRow? line;
        using (var store = new SessionStore(_dir, _time))
        {
            keep = store.Begin("kept session", "llama")!.Value;
            store.AppendTurn(keep, "an ordinary line", "an ordinary reply", 0, [], [], 0, 1, 1, false);
            long id = store.Begin("private " + Marker, "llama")!.Value;
            var history = new StringBuilder();
            for (int turn = 0; turn < 6; turn++)
            {
                store.AppendTurn(id, "say " + Marker + " " + turn, "heard " + Marker, 0, [], [], 0, 1, 1, false);
                history.Append(Marker).Append(' ', 400);
                store.SaveHistory(id, "[{\"role\":\"user\",\"text\":\"" + history + "\"}]");
            }

            store.SaveHistory(id, "[]");   // shrunk: the earlier copies sit in free pages
            line = store.AppendCommand("typed " + Marker);
            Assert.NotNull(line);
            Assert.Null(store.AppendCommand("typed " + Marker));   // a repeat inserts nothing and names no row

            Assert.Equal(PrivateDeleteOutcome.Deleted, store.DeleteForPrivate(id, [line.Value]));
            Assert.Null(store.Summary(id));
            Assert.NotNull(store.Summary(keep));
            Assert.DoesNotContain(store.CommandHistory(), l => l.Contains(Marker, StringComparison.Ordinal));
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        string db = Path.Combine(_dir, SessionStore.FolderName, SessionStore.FileName);
        Assert.True(File.Exists(db));
        Assert.False(FileHolds(db, Marker), "the database file still holds the marker");
        Assert.False(FileHolds(db + "-wal", Marker), "the WAL still holds the marker");
        Assert.True(FileHolds(db, "kept session"));
    }

    /// <summary>
    /// Another window reading the file makes the tidy busy: the delete still returns within the tidy's bound and the tidy is owed (2026-11-26, the
    /// review's #22), and a store's close tries it once more (#74).
    /// </summary>
    [Fact]
    public void DeleteForPrivate_WithAReaderHoldingTheFile_IsBounded_AndOwesTheTidy()
    {
        using var store = new SessionStore(_dir, _time);
        long id = store.Begin("private words", "llama")!.Value;
        store.AppendTurn(id, "say it", "said", 0, [], [], 0, 1, 1, false);
        string db = Path.Combine(_dir, SessionStore.FolderName, SessionStore.FileName);
        using var reader = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + db + ";Pooling=False");
        reader.Open();
        using var transaction = reader.BeginTransaction(deferred: true);
        using (var read = reader.CreateCommand())
        {
            read.Transaction = transaction;
            read.CommandText = "SELECT COUNT(*) FROM sessions";
            read.ExecuteScalar();
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(PrivateDeleteOutcome.Deleted, store.DeleteForPrivate(id, []));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), clock.Elapsed.ToString());
        Assert.True(store.PrivateTidyOwed);
    }

    /// <summary>A row another window already deleted is gone, not a failure: the switch goes on.</summary>
    [Fact]
    public void DeleteForPrivate_ARowAlreadyGone_IsGone()
    {
        using var store = new SessionStore(_dir, _time);
        Assert.Equal(PrivateDeleteOutcome.Gone, store.DeleteForPrivate(9_999, []));
    }

    /// <summary>
    /// 🕶️ leads the status bar's Status icons while private (2026-12-03, the user's call: off the upper rule), ahead of 📝: alone on an empty strip,
    /// else one separator before the rest; not private, the strip as it was.
    /// </summary>
    [Fact]
    public void PrivateStrip_LeadsTheStatusIcons_AheadOfPlanMode()
    {
        Assert.Equal("🔊", ChatScreen.PrivateStrip(false, "🔊"));
        Assert.Equal("", ChatScreen.PrivateStrip(false, ""));
        Assert.Equal(PrivateText.Glyph, ChatScreen.PrivateStrip(true, ""));
        Assert.Equal(PrivateText.Glyph + ChatScreen.GlyphSeparator + "🔊", ChatScreen.PrivateStrip(true, "🔊"));
        Assert.Equal(PrivateText.Glyph + ChatScreen.GlyphSeparator + Plans.PlanText.Glyph + ChatScreen.GlyphSeparator + "🔊",
            ChatScreen.PrivateStrip(true, ChatScreen.PlanStrip(true, "🔊")));
    }

    /// <summary>
    /// The upper rule carries no private mark (2026-12-03: 🕶️ is one of the Status icons now; it followed ⤡ and 🎞️ there from 2026-11-25) nor the
    /// shell-isolation mark (2026-12-02, the toolbar's isolation item): ⤡ 🎞️ and the title, their columns as before 2026-11-25.
    /// </summary>
    [Fact]
    public void UpperRule_HasNoPrivateMark_NorIsolationMark()
    {
        var all = ScreenPane.UpperRule("title", folds: true, 60, "🎞️");
        Assert.StartsWith("─ ⤡ 🎞️ ─", all.Text, StringComparison.Ordinal);
        Assert.Equal(2, all.FoldColumn);
        Assert.Equal(4, all.StripColumn);
        Assert.DoesNotContain(PrivateText.Glyph, all.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(ScreenPane.IsolationGlyph, all.Text, StringComparison.Ordinal);
        Assert.Equal(60, TextCells.Width(all.Text));
        Assert.EndsWith(" title ─", all.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A private <c>/claude</c> and server keep no transcript and never resume (the CLI proof of 2026-11-25), and since 2026-12-17 start
    /// with auto memory off, so Claude Code makes no project folder for the working folder either.
    /// </summary>
    [Fact]
    public void Claude_APrivateRequest_KeepsNoSession_AndNeverResumes()
    {
        var request = new ClaudeRequest("hi", "id-1", Resume: true, "C:\\work", ClaudePermissionLevel.ReadOnly, Private: true);
        var arguments = ClaudeArguments.Build(request);
        Assert.Contains("--no-session-persistence", arguments);
        Assert.Equal(ClaudeArguments.PrivateSettings, arguments[arguments.ToList().IndexOf("--settings") + 1]);
        Assert.DoesNotContain("--resume", arguments);
        Assert.Equal("id-1", arguments[arguments.ToList().IndexOf("--session-id") + 1]);
        Assert.DoesNotContain("--no-session-persistence", ClaudeArguments.Build(request with { Private = false }));
        Assert.DoesNotContain("--settings", ClaudeArguments.Build(request with { Private = false }));
        Assert.Contains("--resume", ClaudeArguments.Build(request with { Private = false }));

        var launch = new ClaudeServerLaunch("claude", "s-1", "sonnet", null, "C:\\work", "prompt", "", Private: true);
        var server = ClaudeArguments.BuildServer(launch, resume: true, "p.txt", "{}");
        Assert.Contains("--no-session-persistence", server);
        Assert.Equal(ClaudeArguments.PrivateSettings, server[server.ToList().IndexOf("--settings") + 1]);
        Assert.DoesNotContain("--settings", ClaudeArguments.BuildServer(launch with { Private = false }, resume: true, "p.txt", "{}"));
        Assert.DoesNotContain("--resume", server);
        Assert.NotEqual(launch, launch with { Private = false });   // a switch restarts the server's child
        Assert.Equal("CLAUDE_CODE_SKIP_PROMPT_HISTORY", ClaudeProcess.SkipPromptHistoryVariable);
        Assert.Equal("CLAUDE_CODE_FORCE_SESSION_PERSISTENCE", ClaudeProcess.ForceSessionPersistenceVariable);
    }

    /// <summary>
    /// <c>Private log text</c> is retired (2026-12-18): a profile that said <c>keep</c> loads, hides from now on and saves without the key. The hide
    /// outlasts the conversation until its jobs have stopped, and a conversation private again before then stays hidden.
    /// </summary>
    [Fact]
    public async Task TheLogIsAlwaysHidden_WhateverAnOldProfileSaid()
    {
        string file = NeonSidekick.Settings.Profiles.ProfileFile(_dir, NeonSidekick.Settings.Profiles.DefaultName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{ "PrivateLogText": "keep", "PrivatePictures": "keep" }""");
        var conversation = new PrivateConversation();
        using (var settings = new NeonSidekick.Settings.AppSettings(_dir))
        {
            Assert.Equal("keep", settings.Current.PrivatePictures);   // the rest of the file is read
            conversation.Enter(PrivateReason.Command, settings.Current);
            Assert.True(PrivateMode.HideLog);
            settings.Update(d => d.PrivatePictures = "delete");
            await settings.FlushAsync();
        }

        Assert.DoesNotContain("PrivateLogText", File.ReadAllText(file), StringComparison.Ordinal);

        conversation.Leave();
        Assert.True(PrivateMode.HideLog);   // its jobs may still write
        conversation.Enter(PrivateReason.Command, new NeonSidekick.Settings.AppSettingsData());
        conversation.ReleaseLog();
        Assert.True(PrivateMode.HideLog);   // another private one is on
        conversation.Leave();
        conversation.ReleaseLog();
        Assert.False(PrivateMode.HideLog);
    }

    /// <summary>In a private conversation the <c>--log</c> file keeps each line's time, level and category, never its words; an audit line stays whole.</summary>
    [Fact]
    public void TheLogFile_HidesWhatIsSaid_AndKeepsAuditLinesWhole()
    {
        string path = Path.Combine(_dir, "neon.log");
        string category = "PrivateTest-" + Guid.NewGuid().ToString("N");
        bool echo = DiagnosticLog.EchoToConsole;
        DiagnosticLog.EchoToConsole = false;
        try
        {
            using (DiagnosticFileSink.Open(path))
            {
                DiagnosticLog.Info(category, "before ZebraQuartz");
                PrivateMode.HideLog = true;
                DiagnosticLog.Info(category, "the secret ZebraQuartz");
                DiagnosticLog.Warn(category, "failed ZebraQuartz", new InvalidOperationException("ZebraQuartz inside"));
                DiagnosticLog.Audit(category, "audit: deleted table t");
                PrivateMode.HideLog = false;
                PrivateMode.HidAtExit = false;
                DiagnosticLog.Info(category, "after");
            }

            string[] lines = File.ReadAllLines(path).Where(l => l.Contains(category, StringComparison.Ordinal)).ToArray();
            Assert.EndsWith($"[Info] {category}: before ZebraQuartz", lines[0], StringComparison.Ordinal);
            Assert.EndsWith($"[Info] {category}: [private]", lines[1], StringComparison.Ordinal);
            Assert.EndsWith($"[Warning] {category}: [private] (InvalidOperationException)", lines[2], StringComparison.Ordinal);
            Assert.EndsWith($"[Info] {category}: audit: deleted table t", lines[3], StringComparison.Ordinal);
            Assert.EndsWith($"[Info] {category}: after", lines[4], StringComparison.Ordinal);
            Assert.Equal(1, lines.Count(l => l.Contains("ZebraQuartz", StringComparison.Ordinal)));
        }
        finally
        {
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
            DiagnosticLog.EchoToConsole = echo;
        }
    }

    /// <summary>In a private conversation a crash entry keeps the types and the stacks, never a message (inner ones too).</summary>
    [Fact]
    public void ACrashEntry_UnderHide_HasNoMessage()
    {
        Exception thrown;
        try
        {
            throw new InvalidOperationException("outer ZebraQuartz", new ArgumentException("inner ZebraQuartz"));
        }
        catch (Exception ex)
        {
            thrown = ex;
        }

        string hidden = CrashReport.Entry(thrown, new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc), hide: true);
        Assert.DoesNotContain("ZebraQuartz", hidden, StringComparison.Ordinal);
        Assert.Contains(nameof(InvalidOperationException), hidden, StringComparison.Ordinal);
        Assert.Contains(nameof(ArgumentException), hidden, StringComparison.Ordinal);
        Assert.Contains("ZebraQuartz", CrashReport.Entry(thrown, new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc)), StringComparison.Ordinal);
    }

    /// <summary>The pictures question's words, each mix counted apart (the user's pick).</summary>
    [Fact]
    public void ThePicturesWords_CountEachKindApart()
    {
        Assert.Equal("(🕶️ kept the picture)", PrivateText.KeptLine(1, 0));
        Assert.Equal("(🕶️ kept the picture and the PDF)", PrivateText.KeptLine(1, 1));
        Assert.Equal("(🕶️ kept 3 pictures and 2 PDFs)", PrivateText.KeptLine(3, 2));
        Assert.Equal("(🕶️ kept 2 PDFs)", PrivateText.KeptLine(0, 2));
        Assert.Equal("(🕶️ deleted the picture and the PDF)", PrivateText.DeletedLine(1, 1, [], []));
        Assert.StartsWith("(🕶️ deleted nothing; kept photo-2.png", PrivateText.DeletedLine(0, 0, [Path.Combine(_dir, "photo-2.png")], []), StringComparison.Ordinal);
        Assert.Contains("Keep the 3 pictures and the 2 PDFs this conversation made, including any from before it went private?", PrivateText.PicturesQuestion(3, 2), StringComparison.Ordinal);
        Assert.Contains("the " + FileText.RecycleBinName, PrivateText.PicturesCaption(2), StringComparison.Ordinal);
        Assert.Contains("and 2 more (open elsewhere)", PrivateText.LeftAtExitLine(["a.png", "b.png", "c.png", "d.png", "e.png"], [])!, StringComparison.Ordinal);
        Assert.Null(PrivateText.LeftAtExitLine([], []));
    }

    /// <summary>
    /// The sessions a <c>/tangent</c> shares turns with (2026-12-21, the review series' #3): one, joined as names are, and at most three named; the
    /// switch's question carries the line only when there are any.
    /// </summary>
    [Fact]
    public void TheSharedTurnsLine_NamesUpToThree_AndTheQuestionCarriesIt()
    {
        Assert.Equal("Session #12 keeps the turns it shares (a /tangent); delete it in /sessions.", PrivateText.SharedTurnsLine([12]));
        Assert.StartsWith("Sessions #12 and #14 keep the turns they share", PrivateText.SharedTurnsLine([12, 14]), StringComparison.Ordinal);
        Assert.StartsWith("Sessions #12, #14 and #15 keep", PrivateText.SharedTurnsLine([12, 14, 15]), StringComparison.Ordinal);
        Assert.StartsWith("Sessions #12, #14, #15 and 2 more keep", PrivateText.SharedTurnsLine([12, 14, 15, 16, 17]), StringComparison.Ordinal);
        Assert.EndsWith("delete them in /sessions.", PrivateText.SharedTurnsLine([12, 14]), StringComparison.Ordinal);
        Assert.True(PrivateText.SharedTurnsLine([1001, 1002, 1003, 1004, 1005]).Length < 119);   // one row of the pane

        var started = new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
        Assert.Equal(2, PrivateText.SwitchQuestion(7, 3, started, []).Split('\n').Length);
        string asked = PrivateText.SwitchQuestion(7, 3, started, [12]);
        Assert.Equal(3, asked.Split('\n').Length);
        Assert.EndsWith("\n" + PrivateText.SharedTurnsLine([12]), asked, StringComparison.Ordinal);
    }

    /// <summary>The end's and <c>/clear</c>'s rows say "it" for one file and "them" for more; their questions count each kind (2026-11-30).</summary>
    [Fact]
    public void TheEndRows_SayItOrThem_AndTheQuestionsCount()
    {
        foreach (var row in new Func<int, string>[] { PrivateText.EndKeepRow, PrivateText.EndDeleteRow, PrivateText.ClearKeepRow, PrivateText.ClearDeleteRow })
        {
            Assert.EndsWith(" it", row(1), StringComparison.Ordinal);
            Assert.EndsWith(" them", row(2), StringComparison.Ordinal);
        }

        Assert.Contains(PrivateText.Count(3, 2), PrivateText.EndPicturesQuestion(3, 2), StringComparison.Ordinal);
        Assert.Contains(PrivateText.Count(3, 2), PrivateText.ClearPicturesQuestion(3, 2), StringComparison.Ordinal);
        Assert.StartsWith(PrivateText.Glyph, PrivateText.UsageNote, StringComparison.Ordinal);
    }

    /// <summary>Count names each kind by its own form (2026-11-26, the review's #79); without "the" it counts both.</summary>
    [Fact]
    public void Count_NamesEachSideByItsOwnForm()
    {
        Assert.Equal("the picture and the 2 PDFs", PrivateText.Count(1, 2));
        Assert.Equal("the 3 pictures and the PDF", PrivateText.Count(3, 1));
        Assert.Equal("1 picture and 2 PDFs", PrivateText.Count(1, 2, the: false));
        Assert.Equal("the PDF", PrivateText.Count(0, 1));
    }

    /// <summary>A failed delete (a spill log, a temp copy) is said apart from an open picture, on screen and at the exit (2026-11-26, the review's #98).</summary>
    [Fact]
    public void FailedDeletes_AreSaidApartFromOpenOnes()
    {
        Assert.Equal("(🕶️ couldn't delete 1.log, tried again at the exit)", PrivateText.DeletedLine(0, 0, [], [Path.Combine(_dir, "1.log")]));
        Assert.Equal("(🕶️ deleted the picture; kept a.png, which is open; couldn't delete 1.log, tried again at the exit)",
            PrivateText.DeletedLine(1, 0, [Path.Combine(_dir, "a.png")], [Path.Combine(_dir, "1.log")]));
        Assert.Equal("🕶️ Left from the private conversation: a.png (open elsewhere); 1.log (couldn't be deleted)", PrivateText.LeftAtExitLine(["a.png"], ["1.log"]));
    }

    /// <summary>The conversation's lists: a picture tracked once, deleted for good under Delete, kept (and still listed) under Keep; spill logs always go.</summary>
    [Fact]
    public void DeleteFiles_TakesThePicturesOnlyWhenAsked_AndTheSpillLogsAlways()
    {
        Directory.CreateDirectory(_dir);
        string picture = Path.Combine(_dir, "photo.png");
        string pdf = Path.Combine(_dir, "phone-1.pdf");
        string spill = Path.Combine(_dir, "spill.log");
        File.WriteAllText(picture, "x");
        File.WriteAllText(pdf, "x");
        File.WriteAllText(spill, "x");
        var conversation = new PrivateConversation();
        conversation.Enter(PrivateReason.Command, new AppSettingsData());
        try
        {
            conversation.TrackPicture(picture);
            conversation.TrackPicture(picture);
            conversation.TrackPicture(pdf);
            conversation.TrackSpill(spill);
            Assert.Equal((1, 1), conversation.CountFiles());

            var kept = conversation.DeleteFiles(deletePictures: false);
            Assert.Equal((0, 0), (kept.Pictures, kept.Pdfs));
            Assert.True(File.Exists(picture));
            Assert.False(File.Exists(spill));

            var deleted = conversation.DeleteFiles(deletePictures: true, isOpen: path => path == pdf);
            Assert.Equal(1, deleted.Pictures);
            Assert.False(File.Exists(picture));
            Assert.True(File.Exists(pdf));
            Assert.Equal([pdf], deleted.Open);
        }
        finally
        {
            conversation.Leave();
            conversation.ReleaseLog();
        }
    }

    /// <summary>An owed file survives a reset and is deleted by the next try; a missing one is no failure (2026-11-26, the review's #98, #5).</summary>
    [Fact]
    public void OwedFiles_SurviveAReset_AndGoAtTheNextTry()
    {
        Directory.CreateDirectory(_dir);
        string late = Path.Combine(_dir, "late.png");
        File.WriteAllText(late, "x");
        var conversation = new PrivateConversation();
        conversation.Owe(late);
        conversation.Owe(late);
        conversation.Owe(Path.Combine(_dir, "gone.log"));
        conversation.Reset();
        Assert.Empty(conversation.DeleteOwed());
        Assert.False(File.Exists(late));
        Assert.Empty(conversation.DeleteOwed());
    }

    /// <summary>A picture-menu edit of a tracked picture is tracked (Tracks, 2026-11-26, the review's #24); an untracked one isn't.</summary>
    [Fact]
    public void Tracks_KnowsTheConversationsPictures_WhateverTheCase()
    {
        var conversation = new PrivateConversation();
        string picture = Path.Combine(_dir, "Photo.png");
        conversation.TrackPicture(picture);
        Assert.True(conversation.Tracks(picture.ToUpperInvariant()));
        Assert.False(conversation.Tracks(Path.Combine(_dir, "other.png")));
    }

    /// <summary>The checkpoint ids made while private are taken once, and a reset drops them (2026-11-26, the review's #31).</summary>
    [Fact]
    public void Checkpoints_AreTakenOnce()
    {
        var conversation = new PrivateConversation();
        conversation.TrackCheckpoint("a");
        conversation.TrackCheckpoint("b");
        Assert.Equal(["a", "b"], conversation.TakeCheckpoints());
        Assert.Empty(conversation.TakeCheckpoints());
        conversation.TrackCheckpoint("c");
        conversation.Reset();
        Assert.Empty(conversation.TakeCheckpoints());
    }
}

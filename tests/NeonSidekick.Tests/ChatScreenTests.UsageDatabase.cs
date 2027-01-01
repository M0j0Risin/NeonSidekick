using NeonSidekick.UI;
using NeonSidekick.App;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary><c>/usage</c> › Database's two buttons (2026-12-31, the user's asks): 📗 export, as Bench's, and 🧹 reclaim.</summary>
public partial class ChatScreenTests
{
    /// <summary>A kept session and, with <paramref name="free"/>, a deleted one that leaves over 1 MB of free pages.</summary>
    private void DatabaseSeed(bool free)
    {
        using var store = OpenSessions();
        long kept = store.Begin("kept title", "llama")!.Value;
        store.AppendTurn(kept, "secret words", "secret reply", 0, [], [], 0, 1, 1, false);
        if (free)
        {
            long gone = store.Begin("gone", "llama")!.Value;
            store.AppendTurn(gone, "q", "r", 0, [], [], 0, 1, 1, false);
            store.SaveHistory(gone, "[\"" + new string('x', 2_000_000) + "\"]");   // what a long session's history leaves behind
            Assert.NotNull(store.Load(gone));
            Assert.True(store.Purge(gone));
        }
    }

    [Fact]
    public async Task DatabaseTab_Export_AsksThenWrites_AndComesBack()
    {
        BenchPane();
        string folder = BenchExportFolder();
        DatabaseSeed(free: false);
        StepsWhenIdle(Line("/usage database"), Key(Keys.Alt(UsageText.DatabaseExportKey)), Key(Keys.Char('y')), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        string name = SessionFiguresText.FileName(_time.GetLocalNow(), 1);
        Assert.Contains(UsageText.DatabaseHint(export: true, reclaim: false)!, output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.DatabaseReclaimButton, output, StringComparison.Ordinal);   // under 1 MB
        Assert.Contains("Export the saved session's figures to a spreadsheet?", output, StringComparison.Ordinal);
        int wrote = output.IndexOf(SessionFiguresText.Exported(1, name), StringComparison.Ordinal);
        Assert.True(wrote >= 0, output);
        Assert.Contains(UsageText.DatabaseHint(export: true, reclaim: false)!, output[wrote..], StringComparison.Ordinal);   // back on Database, saying so
        Assert.Equal([name], Directory.GetFiles(folder).Select(Path.GetFileName));
        string sheet = OfficeWriterTests.Read(File.ReadAllBytes(Path.Combine(folder, name)), new Office.OfficeRequest(Sheet: SessionFiguresText.SessionsSheet));
        Assert.Contains("kept title", sheet, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", sheet, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DatabaseTab_ExportThenNo_WritesNothing()
    {
        BenchPane();
        string folder = BenchExportFolder();
        DatabaseSeed(free: false);
        StepsWhenIdle(Line("/usage database"), Key(Keys.Alt(UsageText.DatabaseExportKey)), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("Export the saved session's figures to a spreadsheet?", output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder));
        Assert.DoesNotContain("(wrote ", output, StringComparison.Ordinal);
    }

    /// <summary>Nothing saved: neither button, and no hint of one.</summary>
    [Fact]
    public async Task DatabaseTab_WithNoSession_HasNoButtons()
    {
        BenchPane();
        _settings.Update(d => d.SessionLogging = false);
        StepsWhenIdle(Line("/usage database"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain(UsageText.DatabaseExportButton, output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.DatabaseReclaimButton, output, StringComparison.Ordinal);
        Assert.DoesNotContain("e export", output, StringComparison.Ordinal);
    }

    /// <summary>🧹 reclaim beside 📗 export, no question: the file shrinks, the line says by how much, and the tab comes back without the button.</summary>
    [Fact]
    public async Task DatabaseTab_Reclaim_ShrinksTheFile_SaysSo_AndTheButtonGoes()
    {
        BenchPane();
        DatabaseSeed(free: true);
        string db = Path.Combine(_settings.ProfileDirectory, SessionStore.FolderName, SessionStore.FileName);
        long before = new FileInfo(db).Length;
        StepsWhenIdle(Line("/usage database"), Key(Keys.Alt(UsageText.DatabaseReclaimKey)), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(UsageText.DatabaseHint(export: true, reclaim: true)!, output, StringComparison.Ordinal);
        int export = output.IndexOf(UsageText.DatabaseExportButton, StringComparison.Ordinal);
        Assert.True(output.IndexOf(UsageText.DatabaseReclaimButton, StringComparison.Ordinal) > export && export >= 0);
        int said = output.IndexOf("(reclaimed ", StringComparison.Ordinal);
        Assert.True(said >= 0, output);
        Assert.Contains(" · the session database is now ", output[said..], StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.DatabaseReclaimButton, output[said..], StringComparison.Ordinal);   // fresh figures: nothing left to reclaim
        Assert.DoesNotContain("reclaimable", output[said..], StringComparison.Ordinal);
        Assert.True(new FileInfo(db).Length < before - UsageText.ReclaimMinBytes);
        using var store = OpenSessions();
        Assert.Single(store.List(0), s => s.Title == "kept title");
    }

    /// <summary>Under a reply the reclaim waits, saying so, and the export works.</summary>
    [Fact]
    public async Task MidTurn_DatabaseTab_TheReclaimWaits_TheExportWorks()
    {
        string folder = BenchExportFolder();
        DatabaseSeed(free: true);
        long freed = 0;
        MidTurnHeldFixture(async ct =>
        {
            Scripted().Push(Keys.CtrlU, Keys.Right, Keys.Right);   // Context, Sessions, Database
            Scripted().Push(Keys.Alt(UsageText.DatabaseReclaimKey));
            Scripted().Push(Keys.Alt(UsageText.DatabaseExportKey), Keys.Char('y'), Keys.Enter);
            for (int wait = 0; wait < 1000 && Directory.GetFiles(folder).Length == 0 && !ct.IsCancellationRequested; wait++)
            {
                await Task.Delay(10, CancellationToken.None);
            }

            using (var store = OpenSessions())
            {
                freed = store.DatabaseStats(_time.GetUtcNow(), 0)!.FreeBytes;
            }

            Scripted().Push(Keys.Escape);
            await UntilAsync(() => Scripted().Queued == 0, ct);
        });

        string output = await RunAsync();

        Assert.Contains(SettingsMenu.NotWhileReplyRunsNotice, output, StringComparison.Ordinal);
        Assert.DoesNotContain("(reclaimed ", output, StringComparison.Ordinal);
        Assert.True(freed >= UsageText.ReclaimMinBytes);
        Assert.Single(Directory.GetFiles(folder));
        Assert.Contains("three.", output, StringComparison.Ordinal);   // the reply went on
    }
}

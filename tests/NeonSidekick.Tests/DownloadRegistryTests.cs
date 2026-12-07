using NeonSidekick.Downloads;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>The downloads registry (2026-12-07, the /downloads plan): rows, nesting, stops, the queue's states, disk room and waits.</summary>
public sealed class DownloadRegistryTests
{
    private readonly ManualTimeProvider _time = new();

    [Fact]
    public void ARow_RunsReportsAndEndsDone_WithItsTotal()
    {
        var registry = new DownloadRegistry(_time);
        var row = registry.Begin("whisper", DownloadKind.Voice, @"C:\m\w.bin", 1000, resumable: true, "huggingface.co");
        var progress = row.Wrap((IProgress<(long, long?)>?)null);
        progress.Report((400, 1000));

        var running = Assert.Single(registry.Snapshot());
        Assert.Equal(DownloadState.Running, running.State);
        Assert.Equal(400, running.Received);
        Assert.Equal(0.4, running.Fraction);
        Assert.Equal("huggingface.co", running.Host);

        row.End(true, null);
        var done = Assert.Single(registry.Snapshot());
        Assert.Equal(DownloadState.Done, done.State);
        Assert.Equal(1000, done.Received);
        Assert.True(done.Finished);
    }

    [Fact]
    public void TheRate_IsTheBytesOverTheLastSeconds_AndTheEtaFollows()
    {
        var registry = new DownloadRegistry(_time);
        var progress = registry.Begin("model", DownloadKind.Model, @"C:\m\x", 10_000, resumable: true).Wrap((IProgress<(long, long?)>?)null);
        progress.Report((0, 10_000));
        _time.Advance(TimeSpan.FromSeconds(2));
        progress.Report((2_000, 10_000));

        var entry = Assert.Single(registry.Snapshot());
        Assert.Equal(1_000, entry.Rate, 3);
        Assert.Equal(TimeSpan.FromSeconds(8), entry.Eta);
    }

    [Fact]
    public void UnderAParent_ACallMakesNoRow_AndItsBytesAddToTheParents()
    {
        var registry = new DownloadRegistry(_time);
        using var scope = DownloadRegistry.Use(registry);
        var parent = registry.Begin("Gemma 4", DownloadKind.Model, @"C:\m\llm\gemma", 300, resumable: true, files: 2);
        var outer = DownloadRegistry.Parent;
        DownloadRegistry.Parent = parent;
        try
        {
            var weights = registry.Begin("weights", DownloadKind.Model, @"C:\m\llm\gemma\w.gguf", 200, resumable: true);
            Assert.True(weights.IsChild);
            weights.Wrap((IProgress<(long, long?)>?)null).Report((150, 200));
            Assert.Equal(150, Assert.Single(registry.Snapshot()).Received);
            weights.End(true, null);

            var projector = registry.Begin("mmproj", DownloadKind.Shared, @"C:\m\llm\_shared\p.gguf", 100, resumable: true);
            projector.Wrap((IProgress<(long, long?)>?)null).Report((50, 100));
            var entry = Assert.Single(registry.Snapshot());
            Assert.Equal(200 + 50, entry.Received);
            Assert.Equal(DownloadText.FileOf(2, 2, "mmproj"), entry.Detail);
        }
        finally
        {
            DownloadRegistry.Parent = outer;
        }
    }

    [Fact]
    public void Pause_GoesToTheOwner_AndTheEndReadsPaused_CancelReadsCancelled()
    {
        var registry = new DownloadRegistry(_time);
        int stops = 0;
        var paused = registry.Begin("a", DownloadKind.Model, @"C:\a", 10, resumable: true, owner: () => stops++);
        Assert.True(registry.Pause(paused.Id));
        Assert.True(Assert.Single(registry.Snapshot()).Stopping);
        paused.End(DownloadState.Cancelled);   // the work's own stop reads as what was asked
        Assert.Equal(DownloadState.Paused, registry.Snapshot()[0].State);

        var cancelled = registry.Begin("b", DownloadKind.Model, @"C:\b", 10, resumable: true, owner: () => stops++);
        Assert.True(registry.Cancel(cancelled.Id));
        Assert.True(cancelled.DeletesPartial);
        cancelled.End(DownloadState.Paused);
        Assert.Equal(DownloadState.Cancelled, registry.Find(cancelled.Id)!.Entry().State);
        Assert.Equal(2, stops);
    }

    [Fact]
    public void ACancelOnlyRow_NeverPauses_AndOneWithNoOwnerHasNoStop()
    {
        var registry = new DownloadRegistry(_time);
        var update = registry.Begin(DownloadText.UpdateRow("0.6.0"), DownloadKind.Update, @"C:\app\.update\staging", 10, resumable: true,
            cancelOnly: true, owner: () => { }, deletesOnCancel: false);
        Assert.False(update.Entry().CanPause);
        Assert.False(registry.Pause(update.Id));
        Assert.True(registry.Cancel(update.Id));
        Assert.False(update.DeletesPartial);   // the update's cancel drops its own parts
        Assert.Equal("update v0.6.0", update.Name);

        var orphan = registry.Begin("x", DownloadKind.File, "x", null, resumable: false);
        Assert.False(orphan.Entry().CanCancel);
        Assert.False(registry.Cancel(orphan.Id));
    }

    [Fact]
    public void AQueuedRow_WaitsUntilStarted_AndNeverNests()
    {
        var registry = new DownloadRegistry(_time);
        using var scope = DownloadRegistry.Use(registry);
        var running = registry.Begin("first", DownloadKind.Model, @"C:\m\1", 10, resumable: true);
        DownloadRegistry.Parent = running;
        var queued = registry.Begin("second", DownloadKind.Model, @"C:\m\2", 10, resumable: true, queued: true);
        DownloadRegistry.Parent = null;
        Assert.False(queued.IsChild);
        Assert.Equal(DownloadState.Queued, queued.Entry().State);
        queued.Start(() => { });
        Assert.Equal(DownloadState.Running, queued.Entry().State);
        Assert.Equal(2, registry.Snapshot().Count);
    }

    [Fact]
    public void ClearFinished_TakesOnlyTheEndedRows_AndChangedIsRaised()
    {
        var registry = new DownloadRegistry(_time);
        int changes = 0;
        registry.Changed += () => Interlocked.Increment(ref changes);
        registry.Begin("done", DownloadKind.Voice, "a", 1, resumable: false).End(true, null);
        registry.Begin("failed", DownloadKind.Voice, "b", 1, resumable: false).End(false, "no");
        registry.Begin("running", DownloadKind.Voice, "c", 1, resumable: false);
        Assert.True(changes > 0);

        Assert.Equal(2, registry.ClearFinished());
        Assert.Equal("running", Assert.Single(registry.Snapshot()).Name);
        Assert.Equal(DownloadText.Cleared(2), DownloadText.Cleared(2));
    }

    [Fact]
    public void PendingBytesOn_SumsWhatTheOthersOnTheVolumeStillWrite()
    {
        var registry = new DownloadRegistry(_time);
        var first = registry.Begin("big", DownloadKind.Model, Path.Combine(Path.GetTempPath(), "a.gguf"), 1000, resumable: true);
        first.Wrap((IProgress<(long, long?)>?)null).Report((400, 1000));
        var second = registry.Begin("bigger", DownloadKind.Model, Path.Combine(Path.GetTempPath(), "b.gguf"), 500, resumable: true);

        Assert.Equal(600 + 500, registry.PendingBytesOn(Path.GetTempPath()));
        Assert.Equal(500, registry.PendingBytesOn(Path.GetTempPath(), except: first));
        Assert.Equal("bigger", registry.OtherOn(Path.GetTempPath(), except: first));
        first.End(true, null);
        Assert.Equal(500, registry.PendingBytesOn(Path.GetTempPath()));
    }

    [Fact]
    public void IsRunning_CoversTheTargetsFolderAndItsPartials()
    {
        var registry = new DownloadRegistry(_time);
        registry.Begin("model", DownloadKind.Model, @"C:\m\llm\gemma", 1, resumable: true);
        Assert.True(registry.IsRunning(@"C:\m\llm\gemma\w.gguf.partial"));
        Assert.True(registry.IsRunning(@"C:\m\llm\gemma.parts"));
        Assert.False(registry.IsRunning(@"C:\m\llm\gemma2\w.gguf"));
    }

    [Fact]
    public void AWaitOnTheSameFile_IsCountedOnTheWritersRow_UntilDisposed()
    {
        var registry = new DownloadRegistry(_time);
        var writer = registry.Begin("drafter", DownloadKind.Shared, @"C:\m\llm\_shared\d.gguf", 10, resumable: true);
        using (registry.Waiting(@"C:\m\llm\_shared\d.gguf", "drafter"))
        {
            Assert.Equal(1, writer.Entry().Waiting);
            Assert.Contains(DownloadText.WaitingCount(1), DownloadText.Footer(writer.Entry()));
        }

        Assert.Equal(0, writer.Entry().Waiting);
    }

    [Fact]
    public void Use_SwapsTheCurrentRegistry_AndPutsTheOldOneBack()
    {
        var before = DownloadRegistry.Current;
        var mine = new DownloadRegistry(_time);
        using (DownloadRegistry.Use(mine))
        {
            Assert.Same(mine, DownloadRegistry.Current);
        }

        Assert.Same(before, DownloadRegistry.Current);
    }

    [Fact]
    public void TheRows_ReadAsPinned()
    {
        var entry = new DownloadEntry(1, "Gemma 4 E4B", DownloadKind.Model, DownloadState.Running) { Received = 420, Total = 1000 };
        string row = DownloadText.Row(entry, 12);
        Assert.StartsWith(DownloadText.Glyph(DownloadKind.Model) + " Gemma 4 E4B ", row);
        Assert.Contains("████░░░░░░  42%", row);
        Assert.Equal("1:40", DownloadText.Clock(TimeSpan.FromSeconds(100)));
        Assert.Equal("1:02:03", DownloadText.Clock(new TimeSpan(1, 2, 3)));
        Assert.EndsWith("queued", DownloadText.Row(entry with { State = DownloadState.Queued }, 12));
        Assert.EndsWith("paused", DownloadText.Row(entry with { State = DownloadState.Paused }, 12));
        Assert.Equal(["No downloads yet."], DownloadText.Lines([]));
        Assert.Equal(["Running:", "  " + DownloadText.Row(entry, DownloadText.NameCells([entry]))], DownloadText.Lines([entry]));
    }
}

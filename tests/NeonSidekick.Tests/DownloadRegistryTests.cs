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

    /// <summary>What the drive row says is to come (2026-12-29): the queued ones too, which the disk checks leave out; an ended, paused or unsized one adds nothing.</summary>
    [Fact]
    public void BytesToComeOn_CountsTheQueued_TheDiskChecksDoNot()
    {
        var registry = new DownloadRegistry(_time);
        DownloadHandle Begin(string name, long? total, bool queued = false) =>
            registry.Begin(name, DownloadKind.Model, Path.Combine(Path.GetTempPath(), name), total, resumable: true, owner: () => { }, queued: queued);
        Begin("running", 1000).Wrap((IProgress<(long, long?)>?)null).Report((400, 1000));
        Begin("queued", 500, queued: true);
        Begin("unsized", null, queued: true);
        Begin("paused", 70).End(DownloadState.Paused);

        Assert.Equal(600 + 500, registry.BytesToComeOn(Path.GetTempPath()));
        Assert.Equal(600, registry.PendingBytesOn(Path.GetTempPath()));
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
        Assert.EndsWith(" · canceled", DownloadText.Row(entry with { State = DownloadState.Cancelled }, 12));   // American spelling (review #30)
    }

    /// <summary>Review #3 (2026-12-08): a queued row given an owner offers ✕, and the ✕ runs that owner (the screen's unqueue).</summary>
    [Fact]
    public void AQueuedRow_WithAnOwner_CanBeCancelled_ThroughIt()
    {
        var registry = new DownloadRegistry(_time);
        var queued = registry.Begin("second", DownloadKind.Model, @"C:\m\2", 10, resumable: true, queued: true);
        Assert.False(queued.Entry().CanCancel);
        int unqueued = 0;
        queued.SetOwner(() => unqueued++);

        Assert.True(queued.Entry().CanCancel);
        Assert.False(queued.Entry().CanPause);
        Assert.True(registry.Cancel(queued.Id));
        Assert.Equal(1, unqueued);
    }

    /// <summary>Reviews #21 and #138 (2026-12-08): a folder holding the file under way counts as running (the runtime's <c>.parts</c> under an install).</summary>
    [Fact]
    public void IsRunning_CoversAFolderHoldingTheFileUnderWay()
    {
        var registry = new DownloadRegistry(_time);
        using var scope = DownloadRegistry.Use(registry);
        var install = registry.Begin("Gemma", DownloadKind.Model, @"C:\m\llm\gemma", 100, resumable: true);
        var outer = DownloadRegistry.Parent;
        DownloadRegistry.Parent = install;
        try
        {
            registry.Begin("a.zip", DownloadKind.Runtime, @"C:\m\llama\b1-cuda.parts\a.zip", 10, resumable: true);
            Assert.True(registry.IsRunning(@"C:\m\llama\b1-cuda.parts"));
            Assert.True(registry.IsRunning(@"C:\m\llama\b1-cuda.parts\a.zip.partial"));
            Assert.False(registry.IsRunning(@"C:\m\llama\b1-vulkan.parts"));
        }
        finally
        {
            DownloadRegistry.Parent = outer;
        }
    }

    /// <summary>Review #57 (2026-12-08): a crawl's time left past <see cref="DownloadEntry.MaxEta"/> reads as none, never an overflow.</summary>
    [Fact]
    public void TheEta_PastItsCap_IsNone()
    {
        var crawl = new DownloadEntry(1, "big", DownloadKind.Model, DownloadState.Running) { Received = 0, Total = long.MaxValue, Rate = 0.001 };
        Assert.Null(crawl.Eta);
        Assert.DoesNotContain("ETA", DownloadText.Row(crawl, 12));
        var slow = crawl with { Total = 86_400, Rate = 1 };
        Assert.Equal(TimeSpan.FromDays(1), slow.Eta);
    }

    /// <summary>Review #59 (2026-12-08): a download that stops sending reads no speed once the rate window has gone by.</summary>
    [Fact]
    public void TheRate_ReadsZero_OnceNoBytesCameForTheWindow()
    {
        var registry = new DownloadRegistry(_time);
        var row = registry.Begin("model", DownloadKind.Model, @"C:\m\x", 10_000, resumable: true);
        var progress = row.Wrap((IProgress<(long, long?)>?)null);
        progress.Report((0, 10_000));
        _time.Advance(TimeSpan.FromSeconds(2));
        progress.Report((2_000, 10_000));
        Assert.True(row.Entry().Rate > 0);

        _time.Advance(DownloadRegistry.RateWindow + TimeSpan.FromSeconds(1));
        Assert.Equal(0, row.Entry().Rate);
        Assert.Null(row.Entry().Eta);
    }

    /// <summary>Review #114 (2026-12-08): an owner that throws stops nothing; the row is as it was, and ⏸ and ✕ work again.</summary>
    [Fact]
    public void AStopWhoseOwnerThrows_LeavesTheRowAsItWas()
    {
        var registry = new DownloadRegistry(_time);
        bool fail = true;
        var row = registry.Begin("a", DownloadKind.Model, @"C:\a", 10, resumable: true, owner: () =>
        {
            if (fail)
            {
                throw new InvalidOperationException("gone");
            }
        });

        Assert.False(registry.Pause(row.Id));
        var entry = row.Entry();
        Assert.False(entry.Stopping);
        Assert.True(entry.CanPause);
        Assert.False(row.PauseAsked);
        Assert.False(row.CancelAsked);

        fail = false;
        Assert.True(registry.Cancel(row.Id));
        Assert.True(row.CancelAsked);
    }

    /// <summary>
    /// Reviews #125 and #107 (2026-12-08): an archive set nested under an install adds its parts to the install's file count, and a part already
    /// on disk is credited (its bytes, a file begun), so the next part reads "file 2 of 2" and the bytes after it.
    /// </summary>
    [Fact]
    public void ANestedSet_AddsItsFiles_AndAPartOnDiskIsCredited()
    {
        var registry = new DownloadRegistry(_time);
        using var scope = DownloadRegistry.Use(registry);
        var install = registry.Begin("Gemma", DownloadKind.Model, @"C:\m\llm\gemma", 1_000, resumable: true);
        var outer = DownloadRegistry.Parent;
        DownloadRegistry.Parent = install;
        try
        {
            var set = registry.Begin("llama.cpp", DownloadKind.Runtime, @"C:\m\llama\b1-cuda", 300, resumable: true, files: 2);
            Assert.True(set.IsChild);
            DownloadRegistry.Parent = set;
            set.AddDone(100);   // the first archive, whole on disk
            var second = registry.Begin("b.zip", DownloadKind.Runtime, @"C:\m\llama\b1-cuda.parts\b.zip", 200, resumable: true);
            second.Wrap((IProgress<(long, long?)>?)null).Report((50, 200));

            var entry = Assert.Single(registry.Snapshot());
            Assert.Equal(DownloadText.FileOf(2, 2, "b.zip"), entry.Detail);
            Assert.Equal(100 + 50, entry.Received);
        }
        finally
        {
            DownloadRegistry.Parent = outer;
        }
    }

    /// <summary>Review #74 (2026-12-08): the same detail again raises nothing.</summary>
    [Fact]
    public void SetDetail_TheSameWord_RaisesNothing()
    {
        var registry = new DownloadRegistry(_time);
        var row = registry.Begin("img", DownloadKind.Image, "", null, resumable: false);
        int changes = 0;
        registry.Changed += () => changes++;
        row.SetDetail(DownloadText.Layers(1, 3));
        row.SetDetail(DownloadText.Layers(1, 3));
        Assert.Equal(1, changes);
        row.SetDetail(DownloadText.Layers(2, 3));
        Assert.Equal(2, changes);
    }

    /// <summary>Review #108 (2026-12-08): the lines without the pane hold the queue's order and the finished newest first, as the pane does.</summary>
    [Fact]
    public void TheLines_FollowTheQueuesOrder_AndListTheFinishedNewestFirst()
    {
        var a = new DownloadEntry(1, "a", DownloadKind.Model, DownloadState.Queued);
        var b = new DownloadEntry(2, "b", DownloadKind.Model, DownloadState.Queued);
        var old = new DownloadEntry(3, "old", DownloadKind.Voice, DownloadState.Done);
        var recent = new DownloadEntry(4, "recent", DownloadKind.Voice, DownloadState.Done);

        var sections = DownloadText.Sections([a, b, old, recent], [2, 1]);

        Assert.Equal(["b", "a"], sections[0].Rows.Select(e => e.Name));
        Assert.Equal(["recent", "old"], sections[1].Rows.Select(e => e.Name));
        var lines = DownloadText.Lines([a, b, old, recent], [2, 1]);
        Assert.True(lines.ToList().FindIndex(l => l.Contains(" b ", StringComparison.Ordinal)) < lines.ToList().FindIndex(l => l.Contains(" a ", StringComparison.Ordinal)));
    }

    /// <summary>Reviews #121 and #22 (2026-12-08): RemoveWhere takes the rows it answers true for, and only those.</summary>
    [Fact]
    public void RemoveWhere_TakesTheRowsItNames()
    {
        var registry = new DownloadRegistry(_time);
        var paused = registry.Begin("a", DownloadKind.Model, @"C:\m\a", 10, resumable: true);
        paused.End(DownloadState.Paused);
        registry.Begin("b", DownloadKind.Model, @"C:\m\b", 10, resumable: true);

        Assert.Equal(1, registry.RemoveWhere(e => e.State == DownloadState.Paused));
        Assert.Equal("b", Assert.Single(registry.Snapshot()).Name);
    }
}

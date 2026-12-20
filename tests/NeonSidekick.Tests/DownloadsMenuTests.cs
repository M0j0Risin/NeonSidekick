using NeonSidekick.App;
using NeonSidekick.Downloads;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The <c>/downloads</c> pane (2026-12-07, the user's ask): its sections, each row's buttons, the acts going to the registry or the screen's host,
/// and the partials scan it lists (<see cref="DownloadPartials"/>).
/// </summary>
public sealed class DownloadsMenuTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly TestConsole _console = new();
    private readonly ManualTimeProvider _time = new();
    private readonly DownloadRegistry _registry;
    private readonly List<string> _acts = [];
    private IReadOnlyList<PartialFile> _partials = [];
    private IReadOnlyList<int> _queued = [];

    public DownloadsMenuTests()
    {
        Directory.CreateDirectory(_dir);
        _console.Interactive();
        _console.Profile.Width = 140;
        _console.Profile.Height = 40;
        _registry = new DownloadRegistry(_time);
    }

    public void Dispose()
    {
        _console.Dispose();
        GitAccessTests.DeleteTree(_dir);
    }

    private DownloadsHost Host() => new(
        () => _partials,
        () => 412_000_000_000L,
        () => _queued,
        (_, partial) => partial is null || !partial.Orphan,
        (entry, _, _) => { _acts.Add("resume " + entry.Name); return Task.CompletedTask; },
        id => { _acts.Add("unqueue " + id); return true; },
        (id, by) => { _acts.Add("move " + id + " " + by); return true; },
        (id, _) => { _acts.Add("start " + id); return Task.FromResult(true); },
        partial => { _acts.Add("delete " + partial.Name); return null; });

    private (DownloadsMenu Menu, ScreenPane Pane, ScriptedInput Input) PaneMenu()
    {
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var keys = new KeySource(input, TimeSpan.FromMilliseconds(1));
        var menu = new DownloadsMenu(_registry, Host(), new TranscriptRenderer(pane), new MenuPane(pane, keys), _time);
        pane.Show();
        return (menu, pane, input);
    }

    private static PartialFile Partial(string name, bool orphan = false) =>
        new(name, @"C:\m\" + name + ".gguf", 400, orphan ? null : 1000, orphan ? DownloadText.OrphanNote : null,
            orphan ? null : EmbeddedLlm.EmbeddedModelCatalog.Models[0], false, [@"C:\m\" + name + ".gguf.partial"]);

    [Fact]
    public void Strings_ArePinned()
    {
        Assert.Equal("📥 Downloads", DownloadText.Title);
        Assert.Equal("/downloads", DownloadText.Word);
        Assert.Equal("p = pause/resume · x = cancel · s = start now · Shift+↑/↓ = move · d = delete · o = purge · c = clear · Esc = close", DownloadText.Keys);
        Assert.Equal("models drive 412 GB free · 3 partials hold 18.2 GB", DownloadText.DiskLine(412_000_000_000L, 3, 18_200_000_000L));
        Assert.Equal("update v0.6.0", DownloadText.UpdateRow("v0.6.0"));
        Assert.Equal("📥 Gemma queued behind Qwen; /downloads lists the line", DownloadText.Queued("Gemma", "Qwen"));
        Assert.Equal("📥 Gemma: download canceled; its partial deleted", DownloadText.Cancelled("Gemma"));
        Assert.Equal("📥 Gemma: download canceled", DownloadText.CancelledKept("Gemma"));   // review #82
        Assert.Equal("canceling…", DownloadText.Cancelling);   // review #30
        Assert.Equal("Error: the download was canceled by the user in /downloads.", DownloadText.CancelledByUser);
        Assert.Equal("canceled in /downloads", DownloadText.PullCancelledAudit);
        Assert.Equal("it is downloading now", DownloadText.DownloadingNow);   // review #68
        Assert.Equal("📥 Gemma starts when the reply ends", DownloadText.AfterTheReply("Gemma"));   // review #95
        Assert.Equal("📥 llama.cpp (cuda) is downloading or queued already", DownloadText.AlreadyInLine(DownloadText.RuntimeName("cuda")));   // review #75
        Assert.Equal("drafter · 40%", DownloadText.PartOf(DownloadText.DrafterWord, 0.4));
        Assert.Equal("projector", DownloadText.ProjectorWord);
        Assert.Equal("layers 2/5", DownloadText.Layers(2, 5));
        Assert.True(DownloadText.Keys.Length <= 119);
    }

    /// <summary>
    /// The delete and purge questions say where the files go (2026-12-08, review #72): the bin by its own name with <c>File deletes to Recycle
    /// bin</c> on, "deleted for good" with it off.
    /// </summary>
    /// <summary>
    /// Review #45 (2026-12-08): the cursor follows its row by key; else the same download in its new shape (a fresh id, same kind and target);
    /// else the nearest row that isn't a heading at the old place.
    /// </summary>
    [Fact]
    public void TheCursor_FollowsTheRow_ThenTheSameDownload_ThenTheNearestRow()
    {
        var a = new DownloadEntry(1, "A", DownloadKind.Model, DownloadState.Running) { Target = "C:/models/a" };
        var b = new DownloadEntry(2, "B", DownloadKind.Model, DownloadState.Queued) { Target = "C:/models/b" };
        var lines = new List<DownloadsMenu.Line> { new("Running", null, null), new(null, a, null), new("Queued", null, null), new(null, b, null) };

        Assert.Equal(3, DownloadsMenu.CursorOf(lines, "r:2"));
        var oldB = new DownloadsMenu.Line(null, b with { Id = 7, State = DownloadState.Paused }, null);
        Assert.Equal(3, DownloadsMenu.CursorOf(lines, oldB.Key, oldB, lastRow: 1));   // id 7 is gone; B by its kind and target
        var gone = new DownloadsMenu.Line(null, new DownloadEntry(9, "C", DownloadKind.Voice, DownloadState.Done) { Target = "C:/voices" }, null);
        Assert.Equal(3, DownloadsMenu.CursorOf(lines, gone.Key, gone, lastRow: 2));   // the heading at 2: the nearest row after it
        Assert.Equal(1, DownloadsMenu.CursorOf(lines, gone.Key, gone, lastRow: 0));
    }

    [Fact]
    public void TheDeleteQuestions_SayWhereTheFilesGo()
    {
        string bin = Files.FileText.RecycleBinName;
        Assert.Equal("Delete Muse (400 B)? It goes to the " + bin + ".", DownloadText.DeletePrompt("Muse", 400, toBin: true));
        Assert.Equal("Delete Muse (400 B)? It is deleted for good.", DownloadText.DeletePrompt("Muse", 400, toBin: false));
        Assert.Equal("Delete 2 orphaned partials (800 B)? They go to the " + bin + ".", DownloadText.PurgePrompt(2, 800, toBin: true));
        Assert.Equal("Delete 1 orphaned partial (400 B)? It is deleted for good.", DownloadText.PurgePrompt(1, 400, toBin: false));
        Assert.Equal("Delete 1 orphaned partial (400 B)? It goes to the " + bin + ".", DownloadText.PurgePrompt(1, 400, toBin: true));
        Assert.Equal("Delete 2 orphaned partials (800 B)? They are deleted for good.", DownloadText.PurgePrompt(2, 800, toBin: false));
    }

    /// <summary>
    /// ⏸ reads "⏸  pause", two spaces (2026-12-08, the user's ask: Windows Terminal draws ⏸ two cells wide over the one space), on the title row
    /// while a row runs.
    /// </summary>
    [Fact]
    public async Task ThePauseButton_HasItsTwoSpaces_OnTheTitleRow()
    {
        Assert.Equal("⏸  pause", DownloadText.PauseButton);
        _registry.Begin("Qwen", DownloadKind.Model, @"C:\m\llm\q", 1000, resumable: true, owner: () => { });
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(DownloadText.PauseButton, MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    /// <summary>
    /// Review #75 (2026-12-08): an act is checked against the row as it is now, so a ⏸ meant for a row that has ended since does nothing.
    /// </summary>
    [Fact]
    public async Task AnActOnARowThatChanged_DoesNothing()
    {
        int stops = 0;
        var row = _registry.Begin("Qwen", DownloadKind.Model, @"C:\m\llm\q", 1000, resumable: true, owner: () => stops++);
        var (menu, pane, input) = PaneMenu();
        bool ended = false;
        input.OnWait = () =>
        {
            if (!ended)
            {
                ended = true;
                input.Push(Keys.Char(DownloadText.PauseKey));
                row.End(true, null);   // it finished between the page's build and the key
                return;
            }

            input.Push(Keys.Escape);
        };

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(0, stops);
        Assert.DoesNotContain(DownloadText.Pausing("Qwen"), MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    /// <summary>
    /// Review #22 (2026-12-08): a paused row shows once with its partial by target, never by name; 🧹 also takes a paused row nothing can resume.
    /// </summary>
    [Fact]
    public async Task APausedRow_DedupesByTarget_AndClearTakesOneNothingResumes()
    {
        var partial = Partial("Muse") with { Resumes = @"C:\m\llm\muse" };
        var withPartial = new DownloadEntry(1, "another name", DownloadKind.Model, DownloadState.Paused) { Target = @"C:\m\llm\muse" };
        var sameName = new DownloadEntry(2, "Muse", DownloadKind.Model, DownloadState.Paused) { Target = @"C:\m\llm\other" };
        var merged = DownloadPartials.Merge([withPartial, sameName], [partial]);
        Assert.DoesNotContain(merged, e => e.Id == 1);
        Assert.Contains(merged, e => e.Id == 2);
        Assert.True(DownloadPartials.SameDownload(withPartial, partial));
        Assert.False(DownloadPartials.SameDownload(sameName, partial));

        var stale = _registry.Begin(DownloadText.RuntimeName("cuda"), DownloadKind.Runtime, @"C:\m\llama\b1-cuda", 10, resumable: true, owner: () => { });
        stale.End(DownloadState.Paused);
        int cleared = 0;
        var host = Host() with
        {
            CanResume = (_, p) => p is not null,
            Clear = partials =>
            {
                cleared = _registry.ClearFinished() + _registry.RemoveWhere(e => e.State == DownloadState.Paused && !partials.Any(p => DownloadPartials.SameDownload(e, p)));
                return cleared;
            },
        };
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var menu = new DownloadsMenu(_registry, host, new TranscriptRenderer(pane), new MenuPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1))), _time);
        pane.Show();
        input.Push(Keys.Char(DownloadText.ClearKey));
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(1, cleared);
        Assert.Empty(_registry.Snapshot());
        Assert.Contains(DownloadText.ClearButton, MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    // ── The disk off the input thread (2026-12-11, the user's report: /downloads opened slowly during downloads) ──

    /// <summary>
    /// A slow scan: the page draws once <see cref="DownloadsMenu.ScanWait"/> has passed, the caption saying it checks the disk, and the partial
    /// shows, with the drive's line, when the scan lands.
    /// </summary>
    [Fact]
    public async Task ASlowScan_ThePageDrawsFirst_ThePartialsWhenItLands()
    {
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        _partials = [Partial("Muse")];
        var host = Host() with
        {
            ScanPartials = () =>
            {
                started.Set();
                release.Wait(TimeSpan.FromSeconds(20));
                return _partials;
            },
        };
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var menu = new DownloadsMenu(_registry, host, new TranscriptRenderer(pane), new MenuPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1))), _time);
        pane.Show();

        var shown = menu.ShowAsync(CancellationToken.None);
        Assert.True(started.Wait(TimeSpan.FromSeconds(20)));
        await AdvanceUntilAsync(DownloadText.CheckingDisk);
        Assert.DoesNotContain("Muse", MenuLayout.Rows(_console.Output), StringComparison.Ordinal);

        release.Set();
        await AdvanceUntilAsync("Muse");
        Assert.Contains(DownloadText.DiskLine(412_000_000_000L, 1, 400), MenuLayout.Rows(_console.Output), StringComparison.Ordinal);
        input.Push(Keys.Escape);
        await shown;
        Assert.Equal(TimeSpan.FromMilliseconds(100), DownloadsMenu.ScanWait);
        pane.Dispose();
    }

    /// <summary>A delete reads the disk again first: a partial gone since the page was drawn asks nothing and deletes nothing.</summary>
    [Fact]
    public async Task ADelete_ReadsTheDiskAgain_APartialGoneSinceAsksNothing()
    {
        _partials = [Partial("Muse")];
        var host = Host() with
        {
            ScanPartials = () =>
            {
                var now = _partials;
                _partials = [];   // gone by the next read
                return now;
            },
        };
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var menu = new DownloadsMenu(_registry, host, new TranscriptRenderer(pane), new MenuPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1))), _time);
        pane.Show();
        input.Push(Keys.Char(DownloadText.DeleteKey));
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("Muse", MenuLayout.Rows(_console.Output), StringComparison.Ordinal);
        Assert.DoesNotContain(DownloadText.DeletePrompt("Muse", 400, toBin: true), MenuLayout.Rows(_console.Output), StringComparison.Ordinal);
        Assert.Empty(_acts);
        pane.Dispose();
    }

    // Moves the clock a step at a time until the console shows text (the page's brief wait and the scan's landing run on other threads).
    private async Task AdvanceUntilAsync(string text)
    {
        var until = DateTime.UtcNow.AddSeconds(20);
        while (!MenuLayout.Rows(_console.Output).Contains(text, StringComparison.Ordinal))
        {
            Assert.True(DateTime.UtcNow < until, "never drawn: " + text);
            _time.Advance(TimeSpan.FromMilliseconds(50));
            await Task.Delay(10);
        }
    }

    /// <summary>Review #72 (2026-12-08): the delete question follows the host's bin answer.</summary>
    [Fact]
    public async Task TheDeleteQuestion_FollowsTheBin()
    {
        _partials = [Partial("Muse")];
        var host = Host() with { DeletesToBin = () => false };
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var menu = new DownloadsMenu(_registry, host, new TranscriptRenderer(pane), new MenuPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1))), _time);
        pane.Show();
        input.Push(Keys.Char(DownloadText.DeleteKey));
        input.Push(Keys.Escape);    // No
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(DownloadText.DeletePrompt("Muse", 400, toBin: false), MenuLayout.Rows(_console.Output));
        Assert.Empty(_acts);
        pane.Dispose();
    }

    [Fact]
    public void TheLines_AreHeadedSections_TheQueueInItsOrder_APausedRowShownOnceAsItsPartial()
    {
        var running = new DownloadEntry(1, "Qwen", DownloadKind.Model, DownloadState.Running);
        var second = new DownloadEntry(2, "Gemma", DownloadKind.Model, DownloadState.Queued);
        var third = new DownloadEntry(3, "Muse", DownloadKind.Model, DownloadState.Queued);
        var paused = new DownloadEntry(4, "Gemma 4 E4B", DownloadKind.Model, DownloadState.Paused) { Target = @"C:\m" };   // by target since 2026-12-08 (review #22)
        var done = new DownloadEntry(5, "whisper", DownloadKind.Voice, DownloadState.Done);
        var partial = Partial("Gemma 4 E4B");

        var lines = DownloadsMenu.Lines([running, second, third, paused, done], [partial], [3, 2]);

        Assert.Equal(
            [DownloadText.RunningHeading, "Qwen", DownloadText.QueuedHeading, "Muse", "Gemma", DownloadText.PausedHeading, "Gemma 4 E4B", DownloadText.FinishedHeading, "whisper"],
            lines.Select(l => l.Heading ?? l.Entry!.Name));
        Assert.Same(partial, lines[6].Partial);
    }

    [Fact]
    public void EachRow_TakesItsOwnActs()
    {
        DownloadsMenu.Line Row(DownloadEntry e, PartialFile? p = null) => new(null, e, p);
        var running = new DownloadEntry(1, "Qwen", DownloadKind.Model, DownloadState.Running) { Resumable = true, CanStop = true };
        var update = new DownloadEntry(2, "update v0.6.0", DownloadKind.Update, DownloadState.Running) { Resumable = true, CanStop = true, CancelOnly = true };
        var queued = new DownloadEntry(3, "Gemma", DownloadKind.Model, DownloadState.Queued) { CanStop = true };
        var tool = new DownloadEntry(4, "a.zip", DownloadKind.File, DownloadState.Running);
        var partial = Partial("Muse");
        var orphan = Partial("stray", orphan: true);

        Assert.Equal([DownloadsMenu.Act.Pause, DownloadsMenu.Act.Cancel], DownloadsMenu.ActsFor(Row(running), true, false, false));
        Assert.Equal([DownloadsMenu.Act.Cancel], DownloadsMenu.ActsFor(Row(update), true, false, false));
        Assert.Equal([DownloadsMenu.Act.Cancel, DownloadsMenu.Act.StartNow], DownloadsMenu.ActsFor(Row(queued), true, false, false));
        Assert.Empty(DownloadsMenu.ActsFor(Row(tool), true, false, false));   // no owner: no stop
        Assert.Equal([DownloadsMenu.Act.Resume, DownloadsMenu.Act.Delete], DownloadsMenu.ActsFor(Row(partial.Entry(-1), partial), true, false, false));
        Assert.Equal([DownloadsMenu.Act.Delete, DownloadsMenu.Act.Clear, DownloadsMenu.Act.Purge], DownloadsMenu.ActsFor(Row(orphan.Entry(-2), orphan), true, true, true));
    }

    [Fact]
    public async Task P_PausesTheRunningRow_ThroughItsOwner()
    {
        int stops = 0;
        var row = _registry.Begin("Qwen3.8 27B", DownloadKind.Model, @"C:\m\llm\q", 1000, resumable: true, owner: () => stops++);
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Char(DownloadText.PauseKey));
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(1, stops);
        Assert.Contains(DownloadText.Title, MenuLayout.Rows(_console.Output));
        Assert.Contains(DownloadText.RunningHeading, MenuLayout.Rows(_console.Output));
        Assert.Contains(DownloadText.Pausing("Qwen3.8 27B"), MenuLayout.Rows(_console.Output));
        Assert.True(row.Entry().Stopping);
        pane.Dispose();
    }

    [Fact]
    public async Task X_AsksFirst_AndYesCancels()
    {
        int stops = 0;
        var row = _registry.Begin("Gemma", DownloadKind.Model, @"C:\m\llm\g", 1000, resumable: true, owner: () => stops++);
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Char(DownloadText.CancelKey));
        input.Push(Keys.Down, Keys.Enter);   // Yes
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(DownloadText.CancelPrompt("Gemma"), MenuLayout.Rows(_console.Output));
        Assert.Equal(1, stops);
        Assert.True(row.CancelAsked);
        pane.Dispose();
    }

    [Fact]
    public async Task TheUpdatesRow_CancelsWithNoQuestion_AndHasNoPause()
    {
        int stops = 0;
        _registry.Begin(DownloadText.UpdateRow("0.6.0"), DownloadKind.Update, @"C:\app\.update\staging", 1000, resumable: true, cancelOnly: true,
            owner: () => stops++, deletesOnCancel: false);
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Char(DownloadText.PauseKey));   // no ⏸ here: nothing
        input.Push(Keys.Char(DownloadText.CancelKey));
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(1, stops);
        Assert.DoesNotContain(DownloadText.PauseButton, MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(DownloadText.CancelPrompt(DownloadText.UpdateRow("0.6.0")), MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    [Fact]
    public async Task AQueuedRow_StartsNow_MovesAndLeavesTheLine()
    {
        _registry.Begin("Qwen", DownloadKind.Model, @"C:\m\llm\q", 1000, resumable: true, owner: () => { });
        var queued = _registry.Begin("Gemma", DownloadKind.Model, @"C:\m\llm\g", 1000, resumable: true, owner: () => { }, queued: true);
        _queued = [queued.Id];
        var (menu, pane, input) = PaneMenu();
        // One key a read: the cursor's move rebuilds the page with that row's buttons before the next key is read.
        var steps = new Queue<ConsoleKeyInfo>([Keys.Down, Keys.Char(DownloadText.StartNowKey), Keys.Shift(ConsoleKey.UpArrow), Keys.Char(DownloadText.CancelKey), Keys.Escape]);
        input.OnWait = () =>
        {
            if (steps.Count > 0)
            {
                input.Push(steps.Dequeue());
            }
        };

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["start " + queued.Id, "move " + queued.Id + " -1", "unqueue " + queued.Id], _acts);
        Assert.Contains(DownloadText.Unqueued("Gemma"), MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    [Fact]
    public async Task APartial_ResumesOrDeletes_AndThePurgeTakesTheOrphans()
    {
        _partials = [Partial("Muse"), Partial("stray", orphan: true)];
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Char(DownloadText.PauseKey));          // ▶ on Muse
        input.Push(Keys.Char(DownloadText.PurgeKey));
        input.Push(Keys.Down, Keys.Enter);                     // Yes
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["resume Muse", "delete stray"], _acts);
        Assert.Contains(DownloadText.Purged(1), MenuLayout.Rows(_console.Output));
        Assert.Contains(DownloadText.DiskLine(412_000_000_000L, 2, 800), MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    [Fact]
    public async Task C_ClearsTheFinished_AndNoneShowsItsLine()
    {
        _registry.Begin("whisper", DownloadKind.Voice, "w", 1, resumable: false).End(true, null);
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Char(DownloadText.ClearKey));
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_registry.Snapshot());
        Assert.Contains(DownloadText.Cleared(1), MenuLayout.Rows(_console.Output));
        Assert.Contains(DownloadText.NoneYet, MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    [Fact]
    public void TheScan_FindsWeightsSharedRuntimeAndOrphans_AndSkipsWhatRuns()
    {
        var model = EmbeddedLlm.EmbeddedModelCatalog.Models[0];
        string models = Path.Combine(_dir, "models", "llm");
        string llama = Path.Combine(_dir, "llama");
        string weights = EmbeddedLlm.EmbeddedModelCatalog.WeightsSpec(models, model).Path;
        Directory.CreateDirectory(Path.GetDirectoryName(weights)!);
        File.WriteAllBytes(Speech.ModelStore.PartialPath(weights), new byte[10]);
        var shared = EmbeddedLlm.EmbeddedModelCatalog.SharedFiles(model).First();
        string sharedPath = EmbeddedLlm.EmbeddedModelCatalog.SharedPath(models, shared);
        Directory.CreateDirectory(Path.GetDirectoryName(sharedPath)!);
        File.WriteAllBytes(Speech.ModelStore.PartialPath(sharedPath), new byte[5]);
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(weights)!, "stray.bin.partial"), new byte[3]);
        Directory.CreateDirectory(Path.Combine(llama, EmbeddedLlm.LlamaRelease.Tag + "-cuda.parts"));
        File.WriteAllBytes(Path.Combine(llama, EmbeddedLlm.LlamaRelease.Tag + "-cuda.parts", "a.zip.partial"), new byte[7]);
        Directory.CreateDirectory(Path.Combine(llama, "b1-cuda.parts"));

        var found = DownloadPartials.Scan(models, llama, EmbeddedLlm.EmbeddedModelCatalog.Models, _ => false);

        Assert.Contains(found, p => p.Model == model && p.Path == weights && p.Bytes == 10 && p.Note is null);
        Assert.Contains(found, p => p.Path == sharedPath && p.Bytes == 5 && p.Note!.StartsWith(ReferenceEquals(shared, model.Mmproj) ? DownloadText.ProjectorWord : DownloadText.DrafterWord, StringComparison.Ordinal));
        Assert.Contains(found, p => p.Runtime && p.Bytes == 7 && p.Name == DownloadText.RuntimeName("cuda") && p.Backend == EmbeddedLlm.LlamaBackend.Cuda
            && p.Resumes == Path.Combine(llama, EmbeddedLlm.LlamaRelease.Tag + "-cuda"));   // its own backend (review #44), its target (review #22)
        Assert.Contains(found, p => p.Model == model && p.Path == weights && p.Resumes == EmbeddedLlm.EmbeddedModelCatalog.Folder(models, model));
        Assert.Contains(found, p => p.Orphan && p.Name == "stray.bin");
        Assert.Contains(found, p => p.Orphan && p.Note == DownloadText.OldRuntimeNote);
        Assert.True(found.SkipWhile(p => !p.Orphan).All(p => p.Orphan));   // orphans last

        var whileRunning = DownloadPartials.Scan(models, llama, EmbeddedLlm.EmbeddedModelCatalog.Models, path => path == weights);
        Assert.DoesNotContain(whileRunning, p => p.Path == weights);
    }

    /// <summary>
    /// Review #4 (2026-12-08): a shared partial is named for a model that uses it and has weights on disk, not merely the first in the catalog,
    /// so ▶ resumes the install that was under way.
    /// </summary>
    [Fact]
    public void ASharedPartial_IsNamedForTheModelWhoseWeightsAreThere()
    {
        var catalog = EmbeddedLlm.EmbeddedModelCatalog.Models;
        var (first, later, file) = catalog
            .SelectMany(m => EmbeddedLlm.EmbeddedModelCatalog.SharedFiles(m).Select(f => (Model: m, File: f)))
            .GroupBy(x => x.File.Sha256, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Select(x => x.Model.Id).Distinct().Count() > 1)
            .Select(g => (g.First().Model, g.Last().Model, g.First().File))
            .First();
        string models = Path.Combine(_dir, "models", "llm");
        string sharedPath = EmbeddedLlm.EmbeddedModelCatalog.SharedPath(models, file);
        Directory.CreateDirectory(Path.GetDirectoryName(sharedPath)!);
        File.WriteAllBytes(Speech.ModelStore.PartialPath(sharedPath), new byte[5]);
        string laterWeights = EmbeddedLlm.EmbeddedModelCatalog.WeightsSpec(models, later).Path;
        Directory.CreateDirectory(Path.GetDirectoryName(laterWeights)!);
        File.WriteAllBytes(Speech.ModelStore.PartialPath(laterWeights), new byte[3]);

        var found = DownloadPartials.Scan(models, Path.Combine(_dir, "llama"), catalog, _ => false);

        var shared = Assert.Single(found, p => p.Path == sharedPath);
        Assert.Same(later, shared.Model);
        Assert.NotSame(first, later);
    }
}

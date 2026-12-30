using NeonSidekick.App;
using NeonSidekick.Downloads;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Perf;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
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

    private static readonly ModelStore.DriveSpace Drive = new("C:", 1_000_000_000_000L, 412_000_000_000L);

    // The caption's two rows as the page has them: the drive's, and the partials' own.
    private static readonly string DriveRow = MenuPane.NoPointer + DownloadText.DriveLine(Drive, 0, DownloadText.DriveCells).Text;

    private DownloadsHost Host() => new(
        () => _partials,
        () => Drive,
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
        Assert.Equal("3 partials hold 18.2 GB", DownloadText.PartialsLine(3, 18_200_000_000L));
        Assert.Equal("1 partial holds 400 B", DownloadText.PartialsLine(1, 400));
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
    /// The pause button wears the home bar's one-cell mark and one space (2026-12-29, the user's ask: ⏸ is a blue emoji among one-color marks; it
    /// needed two spaces, being drawn two cells wide), after ✕ cancel on the title row, and the hint row names what the row takes.
    /// </summary>
    [Fact]
    public async Task ThePauseButton_IsTheHomeBarsMark_AfterCancel_AndTheHintsMatchTheRow()
    {
        Assert.Equal("‖ pause", DownloadText.PauseButton);
        Assert.Equal(7, TextCells.Width(DownloadText.PauseButton));
        _registry.Begin("Qwen", DownloadKind.Model, @"C:\m\llm\q", 1000, resumable: true, owner: () => { });
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        string drawn = MenuLayout.Rows(_console.Output);
        Assert.Contains(DownloadText.CancelButton + " │ " + DownloadText.PauseButton, drawn);
        Assert.Contains("x = cancel · p = pause · Esc = close", drawn);
        Assert.DoesNotContain("⏸", drawn);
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
        Assert.Contains(DriveRow + "\n" + MenuPane.NoPointer + DownloadText.PartialsLine(1, 400), MenuLayout.Rows(_console.Output), StringComparison.Ordinal);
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

        Assert.Equal([DownloadsMenu.Act.Cancel, DownloadsMenu.Act.Pause], DownloadsMenu.ActsFor(Row(running), true, false, false));
        Assert.Equal([DownloadsMenu.Act.Cancel], DownloadsMenu.ActsFor(Row(update), true, false, false));
        Assert.Equal([DownloadsMenu.Act.Cancel, DownloadsMenu.Act.StartNow], DownloadsMenu.ActsFor(Row(queued), true, false, false));
        Assert.Empty(DownloadsMenu.ActsFor(Row(tool), true, false, false));   // no owner: no stop
        Assert.Equal([DownloadsMenu.Act.Delete, DownloadsMenu.Act.Resume], DownloadsMenu.ActsFor(Row(partial.Entry(-1), partial), true, false, false));
        Assert.Equal([DownloadsMenu.Act.Clear, DownloadsMenu.Act.Purge, DownloadsMenu.Act.Delete], DownloadsMenu.ActsFor(Row(orphan.Entry(-2), orphan), true, true, true));
        // The page's own first, then ✕ or 🗑️ (2026-12-29, the user's pick): only the last button changes as the cursor moves.
        Assert.Equal([DownloadsMenu.Act.Clear, DownloadsMenu.Act.Cancel, DownloadsMenu.Act.Pause], DownloadsMenu.ActsFor(Row(running), true, true, false));
        Assert.Equal([DownloadsMenu.Act.Clear, DownloadsMenu.Act.Cancel, DownloadsMenu.Act.StartNow], DownloadsMenu.ActsFor(Row(queued), true, true, false));
        Assert.Equal([DownloadsMenu.Act.Clear], DownloadsMenu.ActsFor(null, false, true, false));
    }

    /// <summary>The hint row names the row's own keys in the buttons' order, the move keys while another waits, and always fits (2026-12-29, the user's pick).</summary>
    [Fact]
    public void TheHints_AreTheRowsOwn()
    {
        Assert.Equal("x = cancel · p = pause · Esc = close", DownloadsMenu.KeysFor([DownloadsMenu.Act.Cancel, DownloadsMenu.Act.Pause], false));
        Assert.Equal("x = cancel · s = start now · Esc = close", DownloadsMenu.KeysFor([DownloadsMenu.Act.Cancel, DownloadsMenu.Act.StartNow], false));
        Assert.Equal("x = cancel · s = start now · Shift+↑/↓ = move · Esc = close", DownloadsMenu.KeysFor([DownloadsMenu.Act.Cancel, DownloadsMenu.Act.StartNow], true));
        Assert.Equal("d = delete · p = resume · Esc = close", DownloadsMenu.KeysFor([DownloadsMenu.Act.Delete, DownloadsMenu.Act.Resume], false));
        Assert.Equal("c = clear · o = purge · d = delete · Esc = close", DownloadsMenu.KeysFor([DownloadsMenu.Act.Clear, DownloadsMenu.Act.Purge, DownloadsMenu.Act.Delete], false));
        Assert.Equal("Esc = close", DownloadsMenu.KeysFor([], false));
        Assert.True(TextCells.Width(DownloadsMenu.KeysFor([DownloadsMenu.Act.Clear, DownloadsMenu.Act.Purge, DownloadsMenu.Act.Cancel, DownloadsMenu.Act.StartNow], true)) <= 119);   // the most a row can have
        Assert.All(Enum.GetValues<DownloadsMenu.Act>(), act => Assert.StartsWith(DownloadsMenu.ButtonOf(act).Key + " = ", DownloadsMenu.KeysFor([act], false), StringComparison.Ordinal));
    }

    /// <summary>
    /// The drive row (2026-12-29, the user's ask: a bar with the used and the free space): used lit, what is still to come pending, the rest free; rounded
    /// down but never hiding what there is; no bar with no total to read.
    /// </summary>
    [Fact]
    public void TheDriveRow_ShowsUsedFreeAndToCome()
    {
        static ModelStore.DriveSpace Of(long total, long free, string name = "C:") => new(name, total * 1_000_000_000, free * 1_000_000_000);
        const long GB = 1_000_000_000;
        static string Leds(int on, int off) => new string(PerfText.LedOn[0], on) + new string(PerfText.LedOff[0], off);

        Assert.Equal(("models drive C:  " + Leds(18, 2) + "  1,793.8 GB used · 253 GB free · 23 GB to come", ((int, int)?)(17, 1)),
            DownloadText.DriveLine(new("C:", 2_046_800_000_000, 253 * GB), 23 * GB, 20));
        Assert.Equal(("models drive C:  " + Leds(17, 3) + "  1,793.8 GB used · 253 GB free", ((int, int)?)(17, 0)), DownloadText.DriveLine(new("C:", 2_046_800_000_000, 253 * GB), 0, 20));
        Assert.Equal((0, 0), DownloadText.DriveLine(Of(500, 500), 0, 20).Meter);                       // empty
        Assert.Equal((1, 0), DownloadText.DriveLine(Of(500, 499), 0, 20).Meter);                       // a cell of anything there is
        Assert.Equal((0, 1), DownloadText.DriveLine(Of(500, 500), 1, 20).Meter);
        Assert.Equal((19, 1), DownloadText.DriveLine(Of(500, 1), 100 * GB, 20).Meter);                 // more to come than is free
        Assert.Equal((19, 0), DownloadText.DriveLine(Of(500, 1), 0, 20).Meter);                        // nearly full is not full
        Assert.Equal((20, 0), DownloadText.DriveLine(Of(500, 0), 5 * GB, 20).Meter);
        Assert.Equal((5, 2), DownloadText.DriveLine(Of(100, 50), 20 * GB, 10).Meter);
        Assert.Equal("models drive  " + Leds(5, 5) + "  50 GB used · 50 GB free", DownloadText.DriveLine(Of(100, 50, ""), 0, 10).Text);   // a Mac: no name
        Assert.Equal(("models drive C: 50 GB free", null), DownloadText.DriveLine(Of(0, 50), 5 * GB, 20));
        Assert.Equal(("models drive", null), DownloadText.DriveLine(null, 0, 20));

        // Narrow: ten cells, on one row, cut rather than wrapped; the partials on their own.
        var lines = DownloadsMenu.Lines([new DownloadEntry(1, "Qwen", DownloadKind.Model, DownloadState.Running)], [], []);
        var narrow = DownloadsMenu.PageOf(lines, [], false, Drive, 0, [Partial("Muse")], 59);
        var rows = MenuPane.CaptionLines(narrow, 59, MenuPane.CaptionMaxRows).Select(r => r.Text).ToList();
        Assert.Equal(["  models drive C:  " + Leds(5, 5) + "  588 GB used · 412 GB free", "  1 partial holds 400 B"], rows);
        Assert.Single(MenuPane.CaptionLines(DownloadsMenu.PageOf(lines, [], false, Drive, 0, [], 30), 30, MenuPane.CaptionMaxRows));
        Assert.Equal((11, 0), DownloadsMenu.PageOf(lines, [], false, Drive, 0, [], 99).CaptionMeter);
        Assert.Equal((11, 0), DownloadsMenu.PageOf([], [], false, Drive, 0, [], 139).CaptionMeter);   // "No downloads yet." has the row too
        Assert.Equal(DownloadText.CheckingDisk, DownloadsMenu.PageOf(lines, [], false, null, 0, null, 139).Caption!.Trim());
    }

    /// <summary>The meter's colors: a lit cell in the theme's gradient by its place, what's to come and the free ones dim; its text unchanged.</summary>
    [Fact]
    public void TheMeter_IsTheThemesGradient_ThePendingAndFreeCellsDim()
    {
        Assert.Equal("▰▰▰▱▱", LedMeter.Text(2, 1, 5));
        string markup = LedMeter.Markup(2, 1, 5);
        Assert.Equal(LedMeter.Text(2, 1, 5), Markup.Remove(markup));
        Assert.StartsWith("[#" + Theme.GradientStops[0].ToHex().ToLowerInvariant(), markup.ToLowerInvariant(), StringComparison.Ordinal);
        Assert.EndsWith(Theme.DimMarkup("▰▱▱"), markup, StringComparison.Ordinal);
        Assert.Equal(Theme.DimMarkup("▱▱"), LedMeter.Markup(0, 0, 2));
        Assert.Equal((2, 5), LedMeter.Find("x ▰▰▰▱▱ y"));
        Assert.Null(LedMeter.Find("none"));
        var row = new MenuPane.CaptionRow("  a  ▰▰▱▱  [b]", false);
        Assert.Equal("  a  " + LedMeter.Markup(1, 1, 4) + "  [[b]]", MenuPane.CaptionRowMarkup(row, null, null, (1, 1)));
        Assert.Equal(Markup.Escape(row.Text), MenuPane.CaptionRowMarkup(row, null));
    }

    /// <summary>A row's bar rounds down, so it is full only at 100%, and its drawn text is as wide as the plain one; a finished row and an orphan stay dim.</summary>
    [Theory]
    [InlineData(0L, 0)]
    [InlineData(810L, 8)]
    [InlineData(990L, 9)]
    [InlineData(1000L, 10)]
    [InlineData(null, 0)]
    public void ARowsBar_IsInTheThemesLeds(long? received, int lit)
    {
        var entry = new DownloadEntry(1, "Qwen [27B]", DownloadKind.Model, DownloadState.Running) { Received = received ?? 500, Total = received is null ? null : 1000 };
        string drawn = DownloadsMenu.RowMarkup(new(null, entry, null), 12);

        Assert.Contains(LedMeter.Markup(lit, 0, DownloadText.BarCells), drawn, StringComparison.Ordinal);
        Assert.Equal(TextCells.Width(DownloadText.Row(entry, 12)), TextCells.Width(Markup.Remove(drawn)));
        Assert.Equal(DownloadText.Row(entry, 12).Replace('█', '▰').Replace('░', '▱'), Markup.Remove(drawn));

        var orphan = Partial("stray", orphan: true);
        string dim = DownloadsMenu.RowMarkup(new(null, orphan.Entry(-1), orphan), 12);
        Assert.Equal(Theme.DimMarkup(Markup.Remove(dim)), dim);
        var done = entry with { State = DownloadState.Done };
        Assert.Equal(Theme.DimMarkup(DownloadText.Row(done, 12)), DownloadsMenu.RowMarkup(new(null, done, null), 12));
    }

    /// <summary>The box under the list has its fullest row's height, whichever row the cursor is on: three rows at least, more for an error, five at most.</summary>
    [Fact]
    public void TheBox_HasTheFullestRowsHeight()
    {
        static DownloadEntry Row(int id, DownloadState state) => new(id, "Qwen", DownloadKind.Model, state) { Host = "huggingface.co", Target = @"C:\m\q" };
        MenuPage Page(params DownloadEntry[] rows) => DownloadsMenu.PageOf(DownloadsMenu.Lines(rows, [], []), [], false, Drive, 0, [], 139);

        Assert.Equal(3, Page(Row(1, DownloadState.Queued)).FooterRows);
        Assert.Equal(3, Page(Row(1, DownloadState.Running) with { Detail = "file 1 of 2" }).FooterRows);
        Assert.Equal(4, Page(Row(1, DownloadState.Running), Row(2, DownloadState.Failed) with { Detail = "file 1 of 2", Error = "no route" }).FooterRows);
        Assert.Equal(5, Page(Row(1, DownloadState.Verifying) with { Detail = "file 1 of 2", Waiting = 1, Error = "x" }).FooterRows);
    }

    /// <summary>
    /// What the waiting picks will write (2026-12-30, the review's #9): a file two of them share once, what is whole on disk not at all, a partial less what
    /// it holds, the runtime once, and nothing the running pick fetches; the drafter only with its setting.
    /// </summary>
    [Fact]
    public void WaitingBytes_CountsEachFileOnce_LessWhatIsOnDisk()
    {
        string dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
        string models = Path.Combine(dir, "models"), llama = Path.Combine(dir, "llama");
        EmbeddedFile Small(EmbeddedFile file, long bytes) => file with { Bytes = bytes };
        EmbeddedModel Model(int at, long bytes) => EmbeddedModelCatalog.Models[at] is var m
            ? m with { Model = Small(m.Model, bytes), Mmproj = Small(EmbeddedModelCatalog.Models[0].Mmproj!, 50), Drafter = Small(EmbeddedModelCatalog.Models[0].Drafter!, 20) } : m;
        void Put(string path, int bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[bytes]);
        }

        try
        {
            var embedded = new FakeEmbeddedLlm { ModelsDirectory = models, LlamaDirectory = llama, RuntimeBytes = 700 };
            var (a, b) = (Model(0, 1000), Model(1, 3000));
            long Waiting(bool drafter, (EmbeddedModel?, LlamaBackend?)? running, params (EmbeddedModel?, LlamaBackend?)[] picks) =>
                ChatScreen.WaitingBytes(embedded, LlamaBackend.Cuda, drafter, picks, running);

            Assert.Equal(1000 + 3000 + 50 + 20 + 700, Waiting(true, null, (a, null), (b, null)));
            Assert.Equal(1000 + 3000 + 50 + 700, Waiting(false, null, (a, null), (b, null)));
            Assert.Equal(3000, Waiting(true, (a, null), (b, null)));                                      // the rest is the running one's row's
            Assert.Equal(0, Waiting(true, (a, null), (null, LlamaBackend.Cuda)));                         // the runtime it fetches
            Assert.Equal(700, Waiting(true, (a, null), (null, LlamaBackend.Cpu)));                        // another backend's is another download
            Assert.Equal(0, Waiting(true, (a, null)));

            Put(ModelStore.PartialPath(EmbeddedModelCatalog.WeightsSpec(models, b).Path), 900);            // part-way
            Put(EmbeddedModelCatalog.SharedPath(models, b.Mmproj!), 50);                                  // whole
            Put(Path.Combine(ModelStore.PartsPath(LlamaRelease.Folder(llama, LlamaBackend.Cuda)), "a.zip"), 100);
            Assert.Equal(1000 + 2100 + 20 + 600, Waiting(true, null, (a, null), (b, null)));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>While a download runs the drive is read again by itself, at most once a tick, and the partials aren't (2026-12-29): "used" moves on.</summary>
    [Fact]
    public async Task WhileADownloadRuns_TheDriveIsReadAgain_NotThePartials()
    {
        int scans = 0, drives = 0;
        long pending = 600;
        _registry.Begin("Qwen", DownloadKind.Model, @"C:\m\llm\q", 1000, resumable: true, owner: () => { });
        var host = Host() with
        {
            ScanPartials = () => { Interlocked.Increment(ref scans); return []; },
            Drive = () => new ModelStore.DriveSpace("C:", 1_000_000_000_000L, 412_000_000_000L - 1_000_000_000L * Interlocked.Increment(ref drives)),
            PendingBytes = () => pending,
        };
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var menu = new DownloadsMenu(_registry, host, new TranscriptRenderer(pane), new MenuPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1))), _time);
        pane.Show();

        var shown = menu.ShowAsync(CancellationToken.None);
        await AdvanceUntilAsync("411 GB free · 600 B to come");
        pending = 200;
        await AdvanceUntilAsync("409 GB free · 200 B to come");
        input.Push(Keys.Escape);
        await shown;

        Assert.Equal(1, scans);
        pane.Dispose();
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
        Assert.Contains(DriveRow + "\n" + MenuPane.NoPointer + DownloadText.PartialsLine(2, 800), MenuLayout.Rows(_console.Output));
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

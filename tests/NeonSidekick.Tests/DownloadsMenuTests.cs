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
        Assert.Equal("p = pause/resume · x = cancel · s = start now · Shift+↑/↓ = move · c = clear finished · Esc = close", DownloadText.Keys);
        Assert.Equal("models drive 412 GB free · 3 partials hold 18.2 GB", DownloadText.DiskLine(412_000_000_000L, 3, 18_200_000_000L));
        Assert.Equal("update v0.6.0", DownloadText.UpdateRow("v0.6.0"));
        Assert.Equal("📥 Gemma queued behind Qwen; /downloads lists the line", DownloadText.Queued("Gemma", "Qwen"));
        Assert.Equal("📥 Gemma: download cancelled; its partial deleted", DownloadText.Cancelled("Gemma"));
        Assert.Equal("drafter · 40%", DownloadText.PartOf("drafter", 0.4));
        Assert.Equal("layers 2/5", DownloadText.Layers(2, 5));
        Assert.True(DownloadText.Keys.Length <= 119);
    }

    [Fact]
    public void TheLines_AreHeadedSections_TheQueueInItsOrder_APausedRowShownOnceAsItsPartial()
    {
        var running = new DownloadEntry(1, "Qwen", DownloadKind.Model, DownloadState.Running);
        var second = new DownloadEntry(2, "Gemma", DownloadKind.Model, DownloadState.Queued);
        var third = new DownloadEntry(3, "Muse", DownloadKind.Model, DownloadState.Queued);
        var paused = new DownloadEntry(4, "Gemma 4 E4B", DownloadKind.Model, DownloadState.Paused);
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
        Assert.Contains(DownloadText.Title, _console.Output);
        Assert.Contains(DownloadText.RunningHeading, _console.Output);
        Assert.Contains(DownloadText.Pausing("Qwen3.8 27B"), _console.Output);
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

        Assert.Contains(DownloadText.CancelPrompt("Gemma"), _console.Output);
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
        Assert.DoesNotContain(DownloadText.PauseButton, _console.Output);
        Assert.DoesNotContain(DownloadText.CancelPrompt(DownloadText.UpdateRow("0.6.0")), _console.Output);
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
        Assert.Contains(DownloadText.Unqueued("Gemma"), _console.Output);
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
        Assert.Contains(DownloadText.Purged(1), _console.Output);
        Assert.Contains(DownloadText.DiskLine(412_000_000_000L, 2, 800), _console.Output);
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
        Assert.Contains(DownloadText.Cleared(1), _console.Output);
        Assert.Contains(DownloadText.NoneYet, _console.Output);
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
        Assert.Contains(found, p => p.Path == sharedPath && p.Bytes == 5 && p.Note!.StartsWith(shared.Name.Contains("mmproj", StringComparison.OrdinalIgnoreCase) ? "projector" : "drafter", StringComparison.Ordinal));
        Assert.Contains(found, p => p.Runtime && p.Bytes == 7 && p.Name == DownloadText.RuntimeName("cuda"));
        Assert.Contains(found, p => p.Orphan && p.Name == "stray.bin");
        Assert.Contains(found, p => p.Orphan && p.Note == DownloadText.OldRuntimeNote);
        Assert.True(found.SkipWhile(p => !p.Orphan).All(p => p.Orphan));   // orphans last

        var whileRunning = DownloadPartials.Scan(models, llama, EmbeddedLlm.EmbeddedModelCatalog.Models, path => path == weights);
        Assert.DoesNotContain(whileRunning, p => p.Path == weights);
    }
}

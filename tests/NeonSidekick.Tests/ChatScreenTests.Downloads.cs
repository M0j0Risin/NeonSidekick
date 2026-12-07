using NeonSidekick.App;
using NeonSidekick.Downloads;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded download queue and <c>/downloads</c> on the screen (2026-12-07, the user's asks): a second pick queues behind the first, only the
/// newest switches, start now, a removal's unqueue, the pane's ✕ against its ⏸, 📥 opening the pane and counting a tool's download, and
/// <c>/downloads clear</c>.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>The keys from the input line to the catalog's Install of its <paramref name="index"/>th model (0-based).</summary>
    private static void InstallFromTheCatalog(ScriptedInput input, int index)
    {
        PushLine(input, "/settings");
        input.Push(Enumerable.Repeat(Keys.Right, (int)SettingsTab.Embedded).ToArray());
        input.Push(Keys.Down, Keys.Enter);                // the catalog, on the first model
        input.Push(Enumerable.Repeat(Keys.Down, index).ToArray());
        input.Push(Keys.Enter);                           // its page: Install first
        input.Push(Keys.Enter);                           // Install: the pane closes, the screen downloads or queues
    }

    /// <summary>An embedded model's <c>/downloads</c> row name: its name and quant.</summary>
    private static string Named(EmbeddedModel model) => DownloadText.ModelName(model.Display, model.Quant);

    /// <summary>An install gate that holds the first install until <paramref name="release"/>, and lets every later one through.</summary>
    private void HoldTheFirstInstall(FakeEmbeddedLlm embedded, TaskCompletionSource release, Func<bool> idle) => embedded.InstallGate = async ct =>
    {
        bool first = embedded.Installs.Count == 1;
        StepPastTheGrace(idle);
        if (first)
        {
            await release.Task.WaitAsync(ct);
        }
    };

    /// <summary>
    /// Two picks (2026-12-07, the user's pick: queue, never pause): the second waits behind the first and says so; the first ends first, installs
    /// and doesn't switch (a newer pick came after it, with no connect between to tell them apart by the generation); then the second runs,
    /// installs and switches.
    /// </summary>
    [Fact]
    public async Task Downloads_ASecondPick_Queues_AndOnlyTheLatestSwitches()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var (first, second) = (EmbeddedModelCatalog.Models[0], EmbeddedModelCatalog.Models[1]);
        var release = new TaskCompletionSource();
        bool idle = false;
        HoldTheFirstInstall(embedded, release, () => Volatile.Read(ref idle));
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    InstallFromTheCatalog(input, 0);
                    break;
                case 1:
                    step++;
                    Volatile.Write(ref idle, true);
                    InstallFromTheCatalog(input, 1);
                    break;
                case 2:
                    if (Output.Contains(DownloadText.Queued(Named(second), Named(first)), StringComparison.Ordinal))
                    {
                        step++;
                        Assert.Equal([first.Id], embedded.Installs);   // queued, not started, and the first not paused
                        release.SetResult();
                    }

                    break;
                case 3:
                    if (embedded.Starts.Count > 0)
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.DoesNotContain(EmbeddedLlmText.PausedNotice, output);
        Assert.Equal([first.Id, second.Id], embedded.Installs);
        // The first alone said so: the two share a name (four "Gemma 4 12B" builds), so the notice is counted, not told apart.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(output, System.Text.RegularExpressions.Regex.Escape(BackgroundJobText.InstalledNotSwitched(first))));
        Assert.Equal([second.Id], embedded.Starts);
        Assert.Equal(second.Id, _settings.Current.LlmModel);
        Assert.All(DownloadRegistry.Current.Snapshot().Where(e => e.Kind == DownloadKind.Model), e => Assert.Equal(DownloadState.Done, e.State));
    }

    /// <summary>
    /// ⏵ start now on the queued row: the running download pauses (its paused notice), the queued one starts at once, installs and switches; the
    /// paused one isn't queued again.
    /// </summary>
    [Fact]
    public async Task Downloads_StartNow_PausesTheRunningOne_AndStartsTheQueued()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var (first, second) = (EmbeddedModelCatalog.Models[0], EmbeddedModelCatalog.Models[1]);
        var release = new TaskCompletionSource();
        bool idle = false;
        HoldTheFirstInstall(embedded, release, () => Volatile.Read(ref idle));
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    InstallFromTheCatalog(input, 0);
                    break;
                case 1:
                    step++;
                    Volatile.Write(ref idle, true);
                    InstallFromTheCatalog(input, 1);
                    break;
                case 2:
                    if (Output.Contains(DownloadText.Queued(Named(second), Named(first)), StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, DownloadText.Word);
                    }

                    break;
                case 3:
                    if (Output.Contains(DownloadText.Title, StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Down);                 // the running row, then the queued one
                    }

                    break;
                case 4:
                    step++;
                    input.Push(Keys.Char(DownloadText.StartNowKey));
                    break;
                case 5:
                    step++;
                    input.Push(Keys.Escape);                   // the ends and the switch run at the idle line
                    break;
                case 6:
                    if (embedded.Starts.Count > 0)
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.Contains(EmbeddedLlmText.PausedNotice, output);
        Assert.Equal([first.Id, second.Id], embedded.Installs);
        Assert.Equal([second.Id], embedded.Starts);
        Assert.Equal(second.Id, _settings.Current.LlmModel);
        var rows = DownloadRegistry.Current.Snapshot();
        Assert.Equal(DownloadState.Paused, rows.Single(e => e.Name == Named(first)).State);
        Assert.Equal(DownloadState.Done, rows.Single(e => e.Name == Named(second)).State);
    }

    /// <summary>
    /// ✕ on the running embedded download (2026-12-07): asked first, then its end says <see cref="DownloadText.Cancelled"/>, never the paused notice
    /// that offers a resume, and the row reads Cancelled.
    /// </summary>
    [Fact]
    public async Task Downloads_CancelInThePane_SaysCancelled_NotPaused()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var model = EmbeddedModelCatalog.Models[0];
        bool idle = false;
        embedded.InstallGate = async ct =>
        {
            StepPastTheGrace(() => Volatile.Read(ref idle));
            await Task.Delay(Timeout.Infinite, ct);
        };
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    InstallFromTheCatalog(input, 0);
                    break;
                case 1:
                    step++;
                    Volatile.Write(ref idle, true);
                    PushLine(input, DownloadText.Word);
                    break;
                case 2:
                    if (Output.Contains(DownloadText.Title, StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Char(DownloadText.CancelKey));
                        input.Push(Keys.Down, Keys.Enter);    // Yes
                    }

                    break;
                case 3:
                    if (Output.Contains(DownloadText.Cancelling, StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Escape);              // the job's end is said at the idle line
                    }

                    break;
                case 4:
                    if (Output.Contains(DownloadText.Cancelled(Named(model)), StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.Contains(DownloadText.Cancelled(Named(model)), output);
        Assert.DoesNotContain(EmbeddedLlmText.PausedNotice, output);
        Assert.Empty(embedded.Starts);
        Assert.Equal(DownloadState.Cancelled, DownloadRegistry.Current.Snapshot().Single(e => e.Name == Named(model)).State);
    }

    /// <summary>
    /// The catalog's Remove on a model that waits in the queue (2026-12-07): its queued row goes with it and it never installs; the running one
    /// goes on and installs.
    /// </summary>
    [Fact]
    public async Task Downloads_RemovingAQueuedModel_DropsItsEntry()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var (first, second) = (EmbeddedModelCatalog.Models[0], EmbeddedModelCatalog.Models[1]);
        var embedded = UseEmbedded(new FakeEmbeddedLlm().Partial(second.Id, 10));   // bytes on disk: the catalog offers Remove
        var release = new TaskCompletionSource();
        bool idle = false;
        HoldTheFirstInstall(embedded, release, () => Volatile.Read(ref idle));
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    InstallFromTheCatalog(input, 0);
                    break;
                case 1:
                    step++;
                    Volatile.Write(ref idle, true);
                    InstallFromTheCatalog(input, 1);
                    break;
                case 2:
                    if (Output.Contains(DownloadText.Queued(Named(second), Named(first)), StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, "/settings");
                        input.Push(Enumerable.Repeat(Keys.Right, (int)SettingsTab.Embedded).ToArray());
                        input.Push(Keys.Down, Keys.Enter);    // the catalog
                        input.Push(Keys.Down, Keys.Enter);    // the second model's page: Install, Remove, Back
                        input.Push(Keys.Down, Keys.Enter);    // Remove
                        input.Push(Keys.Down, Keys.Enter);    // Yes
                        input.Push(Keys.Escape, Keys.Escape);
                    }

                    break;
                case 3:
                    if (embedded.Removes.Count > 0)
                    {
                        step++;
                        Assert.DoesNotContain(DownloadRegistry.Current.Snapshot(), e => e.Name == Named(second));
                        release.SetResult();
                    }

                    break;
                case 4:
                    if (Output.Contains(EmbeddedLlmText.Installed(first), StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        await RunAsync();

        Assert.Equal([second.Id], embedded.Removes);
        Assert.Equal([first.Id], embedded.Installs);
        Assert.DoesNotContain(DownloadRegistry.Current.Snapshot(), e => e.Name == Named(second));
    }

    /// <summary>
    /// A double-click on 📥 opens <c>/downloads</c> and pauses nothing (2026-12-07; it paused the download before): Esc leaves the pane, the
    /// download goes on, installs and switches.
    /// </summary>
    [Fact]
    public async Task Downloads_ADoubleClickOnTheDownloadGlyph_OpensThePane_AndPausesNothing()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var model = EmbeddedModelCatalog.Models[0];
        var release = new TaskCompletionSource();
        bool idle = false;
        HoldTheFirstInstall(embedded, release, () => Volatile.Read(ref idle));
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    InstallFromTheCatalog(input, 0);
                    break;
                case 1:
                    step++;
                    Volatile.Write(ref idle, true);
                    _time.Advance(ScreenPane.Tick);
                    input.PushClick(_console.Profile.Width - 2, 101);   // 📥 alone on the lower rule
                    input.PushClick(_console.Profile.Width - 2, 101);
                    break;
                case 2:
                    if (Output.Contains(DownloadText.Title, StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Escape);
                    }

                    break;
                case 3:
                    step++;
                    release.SetResult();
                    break;
                case 4:
                    if (embedded.Starts.Count > 0)
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.DoesNotContain(EmbeddedLlmText.PausedNotice, output);
        Assert.Equal([model.Id], embedded.Starts);
    }

    /// <summary>
    /// 📥 shows any running download (2026-12-07): two of a tool's, with no embedded one, read as the larger one's percent and <c>+1</c>.
    /// </summary>
    [Fact]
    public async Task Downloads_TheDownloadGlyph_ShowsAToolsDownload_AndCountsTheRest()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var big = DownloadRegistry.Current.Begin("big.bin", DownloadKind.File, @"C:\files\big.bin", 1000, resumable: false);
        var small = DownloadRegistry.Current.Begin("small.bin", DownloadKind.File, @"C:\files\small.bin", 10, resumable: false);
        big.Wrap((IProgress<(long Received, long? Total)>?)null).Report((420, 1000));
        small.Wrap((IProgress<(long Received, long? Total)>?)null).Report((5, 10));
        var input = Scripted();
        string shown = BackgroundJobText.DownloadGlyph + " " + DownloadText.Percent(0.42).Trim() + " " + DownloadText.More(1);
        int tries = 0;
        input.OnWait = () =>
        {
            if (Output.Contains(shown, StringComparison.Ordinal) || ++tries > 20)
            {
                big.End(true, null);
                small.End(true, null);
                PushLine(input, "/exit");
                return;
            }

            _time.Advance(ScreenPane.Tick);
            PushLine(input, "/cwd");                           // a line to draw the rule again and read once more
        };

        string output = await RunAsync();

        Assert.Contains(shown, output);
    }

    /// <summary><c>/downloads clear</c> takes the finished rows off and says how many; a stray word is the usage.</summary>
    [Fact]
    public async Task Downloads_Clear_TakesTheFinishedRowsOff()
    {
        var done = DownloadRegistry.Current.Begin("done.bin", DownloadKind.File, @"C:\files\done.bin", 10, resumable: false);
        done.End(true, null);
        PushLine("/downloads clear");
        PushLine("/downloads now");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(DownloadText.Cleared(1), output);
        Assert.Contains(DownloadText.Usage, output);
        Assert.Empty(DownloadRegistry.Current.Snapshot());
    }
}

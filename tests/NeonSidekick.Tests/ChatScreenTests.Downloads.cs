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

    /// <summary>The keys from the input line to the catalog's Install only of its <paramref name="index"/>th model (0-based).</summary>
    private static void InstallOnlyFromTheCatalog(ScriptedInput input, int index)
    {
        PushLine(input, "/settings");
        input.Push(Enumerable.Repeat(Keys.Right, (int)SettingsTab.Embedded).ToArray());
        input.Push(Keys.Down, Keys.Enter);                // the catalog, on the first model
        input.Push(Enumerable.Repeat(Keys.Down, index).ToArray());
        input.Push(Keys.Enter);                           // its page: Install first, Install only second
        input.Push(Keys.Down, Keys.Enter);                // Install only: the pane stays, the download starts behind it
        input.Push(Keys.Escape, Keys.Escape, Keys.Escape);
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
    /// What is to come counts each file once (2026-12-30, the review's #9): two builds sharing a projector and a drafter, and the one llama.cpp runtime both
    /// need, were each counted twice while the second waited; the drafter only with its setting.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Downloads_ToCome_CountsWhatTwoPicksShareOnce(bool drafter)
    {
        _settings.Update(d => { d.TtsOutput = false; d.EmbeddedDrafter = drafter; });
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm { RuntimeBytes = 700 });
        var (first, second) = (EmbeddedModelCatalog.Models[0], EmbeddedModelCatalog.Models[1]);
        Assert.Equal((first.Mmproj!.Sha256, first.Drafter!.Sha256), (second.Mmproj!.Sha256, second.Drafter!.Sha256));
        var release = new TaskCompletionSource();
        bool idle = false;
        HoldTheFirstInstall(embedded, release, () => Volatile.Read(ref idle));
        int step = 0;
        long? toCome = null;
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
                        toCome = _running!.DownloadBytesToCome();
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

        await RunAsync();

        Assert.Equal(first.Model.Bytes + second.Model.Bytes + first.Mmproj.Bytes + (drafter ? first.Drafter.Bytes : 0) + 700, toCome);
    }

    /// <summary>
    /// ⏵ start now on the queued row: the running download pauses, the queued one starts at once, installs and switches; the paused one goes
    /// back in the line behind it (2026-12-08, review #45: it was dropped, its switch lost), then installs without switching back to itself.
    /// </summary>
    [Fact]
    public async Task Downloads_StartNow_PausesTheRunningOne_StartsTheQueued_AndQueuesThePausedOneAgain()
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
                    if (embedded.Starts.Count > 0 && embedded.Installs.Count == 3)
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.Contains(DownloadText.Queued(Named(first), Named(second)), output);   // back in the line, behind the one started
        Assert.DoesNotContain(EmbeddedLlmText.PausedNotice, output);
        Assert.Equal([first.Id, second.Id, first.Id], embedded.Installs);
        Assert.Equal([second.Id], embedded.Starts);
        Assert.Equal(second.Id, _settings.Current.LlmModel);
        var rows = DownloadRegistry.Current.Snapshot();
        Assert.Equal(DownloadState.Done, rows.Single(e => e.Name == Named(first)).State);   // one row each: the paused one gave way to its queued one
        Assert.Equal(DownloadState.Done, rows.Single(e => e.Name == Named(second)).State);
    }

    /// <summary>
    /// Review #64 (2026-12-08): ⏵ with the pane left open starts the queued one there, the paused one's end handled on the pane's tick, never
    /// held for the idle line.
    /// </summary>
    [Fact]
    public async Task Downloads_StartNow_WithThePaneLeftOpen_StartsTheQueuedOneThere()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var (first, second) = (EmbeddedModelCatalog.Models[0], EmbeddedModelCatalog.Models[1]);
        var release = new TaskCompletionSource();
        bool idle = false;
        HoldTheFirstInstall(embedded, release, () => Volatile.Read(ref idle));
        bool startedUnderThePane = false;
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
                        input.Push(Keys.Down);                 // the queued row
                    }

                    break;
                case 4:
                    step++;
                    input.Push(Keys.Char(DownloadText.StartNowKey));
                    break;
                case 5:
                    _time.Advance(DownloadsMenu.Tick);         // the pane's own tick, no Esc: each read ends and the next one advances again
                    if (embedded.Installs.Count >= 2)
                    {
                        step++;
                        startedUnderThePane = true;
                        input.Push(Keys.Escape);
                    }

                    break;
                case 6:
                    if (embedded.Starts.Count > 0 && embedded.Installs.Count == 3)
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        await RunAsync();

        Assert.True(startedUnderThePane);
        Assert.Equal([first.Id, second.Id, first.Id], embedded.Installs);
        Assert.Equal([second.Id], embedded.Starts);
    }

    /// <summary>
    /// Review #69/#41 (2026-12-08): picking a paused model again leaves it one row, the paused one given way to the new pick, not a Paused row
    /// beside a Done one.
    /// </summary>
    [Fact]
    public async Task Downloads_PickingAPausedModelAgain_LeavesOneRow()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var model = EmbeddedModelCatalog.Models[0];
        bool idle = false;
        embedded.InstallGate = async ct =>
        {
            bool held = embedded.Installs.Count == 1;
            StepPastTheGrace(() => Volatile.Read(ref idle));
            if (held)
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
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
                        input.Push(Keys.Char(DownloadText.PauseKey));
                    }

                    break;
                case 3:
                    if (Output.Contains(DownloadText.Pausing(Named(model)), StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Escape);
                    }

                    break;
                case 4:
                    if (Output.Contains(EmbeddedLlmText.PausedNotice, StringComparison.Ordinal))
                    {
                        step++;
                        InstallFromTheCatalog(input, 0);
                    }

                    break;
                case 5:
                    if (embedded.Installs.Count == 2 && DownloadRegistry.Current.Snapshot().Any(e => e.Name == Named(model) && e.State == DownloadState.Done))
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        await RunAsync();

        var row = Assert.Single(DownloadRegistry.Current.Snapshot(), e => e.Name == Named(model));
        Assert.Equal(DownloadState.Done, row.State);
    }

    /// <summary>
    /// ⏸ on the running download holds the line (2026-12-08, the user's call on review #49): it ends paused and the queued one doesn't start. A new
    /// pick made while the line is held waits at its tail (2026-12-11, review #33: it started at once, past the held one).
    /// </summary>
    [Fact]
    public async Task Downloads_PauseOnTheRunningOne_HoldsTheQueue()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var (first, second, third) = (EmbeddedModelCatalog.Models[0], EmbeddedModelCatalog.Models[1], EmbeddedModelCatalog.Models[2]);
        bool idle = false;
        embedded.InstallGate = async ct =>
        {
            bool held = embedded.Installs.Count == 1;
            StepPastTheGrace(() => Volatile.Read(ref idle));
            if (held)
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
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
                        input.Push(Keys.Char(DownloadText.PauseKey));   // the running row, under the cursor
                    }

                    break;
                case 4:
                    if (Output.Contains(DownloadText.Pausing(Named(first)), StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Escape);   // its end is said at the idle line
                    }

                    break;
                case 5:
                    if (Output.Contains(EmbeddedLlmText.PausedNotice, StringComparison.Ordinal))
                    {
                        step++;
                        InstallFromTheCatalog(input, 2);   // a new pick under the hold
                    }

                    break;
                case 6:
                    if (Output.Contains(DownloadText.Queued(Named(third), Named(first)), StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        await RunAsync();

        Assert.Equal([first.Id], embedded.Installs);   // neither queued one started
        var rows = DownloadRegistry.Current.Snapshot();
        Assert.Equal(DownloadState.Paused, rows.Single(e => e.Name == Named(first)).State);
        Assert.Equal(DownloadState.Queued, rows.Single(e => e.Name == Named(second)).State);
        Assert.Equal(DownloadState.Queued, rows.Single(e => e.Name == Named(third)).State);
    }

    /// <summary>
    /// A pick made after the running one's work finished but before its end was handled (2026-12-08, review #20: the job's slot was already free,
    /// so the pick started and its start dropped the first one's end) queues behind it: the first says installed, then the second runs and switches.
    /// </summary>
    [Fact]
    public async Task Downloads_APickBeforeTheFirstsEndIsHandled_StillQueues_AndTheFirstSaysInstalled()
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
                    PushLine(input, "/settings");
                    input.Push(Enumerable.Repeat(Keys.Right, (int)SettingsTab.Embedded).ToArray());
                    input.Push(Keys.Down, Keys.Enter);   // the catalog, on the first model
                    input.Push(Keys.Down);               // the second
                    break;
                case 2:
                {
                    step += 2;
                    // The first's work ends while the pane holds the screen, so its end waits for the loop's top; the slot frees meanwhile.
                    release.SetResult();
                    var deadline = DateTime.UtcNow.AddSeconds(10);
                    while (!DownloadRegistry.Current.Snapshot().Any(e => e.Name == Named(first) && e.State == DownloadState.Done) && DateTime.UtcNow < deadline)
                    {
                        Thread.Sleep(5);
                    }

                    deadline = DateTime.UtcNow.AddSeconds(10);
                    while (_running!.JobRunningForTests(BackgroundJobKind.EmbeddedDownload) && DateTime.UtcNow < deadline)
                    {
                        Thread.Sleep(5);
                    }

                    Assert.False(_running!.JobRunningForTests(BackgroundJobKind.EmbeddedDownload));   // the slot freed (review #57)
                    input.Push(Keys.Enter, Keys.Enter);   // the second's page, Install
                    break;
                }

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

        Assert.Contains(DownloadText.Queued(Named(second), Named(first)), output);
        Assert.Contains(EmbeddedLlmText.Installed(first), output);
        Assert.Equal([first.Id, second.Id], embedded.Installs);
        Assert.Equal([second.Id], embedded.Starts);
    }

    /// <summary>
    /// A queued pick whose newer pick was taken out of the line switches when it ends (2026-12-08, review #63: the all-time serial said a newer one
    /// existed, so it installed and never switched).
    /// </summary>
    [Fact]
    public async Task Downloads_ThePickLeftAfterANewerOneIsUnqueued_Switches()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var (first, second, third) = (EmbeddedModelCatalog.Models[0], EmbeddedModelCatalog.Models[1], EmbeddedModelCatalog.Models[2]);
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
                        InstallFromTheCatalog(input, 2);
                    }

                    break;
                case 3:
                    if (Output.Contains(DownloadText.Queued(Named(third), Named(first)), StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, DownloadText.Word);
                    }

                    break;
                case 4:
                    if (Output.Contains(DownloadText.Title, StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Down);   // the running row, then the first queued (second)
                    }

                    break;
                case 5:
                    step++;
                    input.Push(Keys.Down);       // the third
                    break;
                case 6:
                    step++;
                    input.Push(Keys.Char(DownloadText.CancelKey));   // out of the line
                    break;
                case 7:
                    if (Output.Contains(DownloadText.Unqueued(Named(third)), StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Escape);
                        release.SetResult();
                    }

                    break;
                case 8:
                    if (embedded.Starts.Count > 0)
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        await RunAsync();

        Assert.Equal([first.Id, second.Id], embedded.Installs);
        Assert.Equal([second.Id], embedded.Starts);
        Assert.Equal(second.Id, _settings.Current.LlmModel);
    }

    /// <summary>
    /// ▶ with <c>Embedded servers enabled</c> off (2026-12-18, the Mac pass: the row had no ▶ then, so the key did nothing and the pane said
    /// nothing): offered, and refused with the switch to set; nothing installs.
    /// </summary>
    [Fact]
    public async Task Downloads_ResumeWithTheSwitchOff_SaysWhy_AndInstallsNothing()
    {
        _settings.Update(d => { d.TtsOutput = false; d.EmbeddedLlmServer = false; });
        UsePane();
        var model = EmbeddedModelCatalog.Models[0];
        var embedded = UseEmbedded(new FakeEmbeddedLlm().Partial(model.Id, 10));
        var paused = DownloadRegistry.Current.Begin(Named(model), DownloadKind.Model, EmbeddedModelCatalog.Folder(embedded.ModelsDirectory, model), 100, resumable: true);
        paused.End(DownloadState.Paused);
        PushLine(DownloadText.Word);
        _console.Input.PushKey(Keys.Char(DownloadText.PauseKey));   // ▶ on the paused row
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(DownloadText.ResumeButton, output);
        Assert.Contains(EmbeddedLlmText.ResumeSwitchedOffError, output);
        Assert.Empty(embedded.Installs);
    }

    [Fact]
    public void SwitchedOffWords_ArePinned()
    {
        Assert.Equal("download paused; set Embedded servers enabled to on in /settings › Local › Embedded, then resume it in /downloads", EmbeddedLlmText.PausedSwitchedOffNotice);
        Assert.Equal("the embedded LLM is off, so its downloads wait; set Embedded servers enabled to on in /settings › Local › Embedded to resume", EmbeddedLlmText.ResumeSwitchedOffError);
    }

    /// <summary>
    /// ▶ from the pane under a reply waits for the idle line (2026-12-08, review #95 and #97): said so on the pane, nothing installs under the
    /// reply, and it runs once the reply ends.
    /// </summary>
    [Fact]
    public async Task Downloads_ResumeUnderAReply_WaitsForTheIdleLine()
    {
        _settings.Update(d => { d.TtsOutput = false; d.EmbeddedLlmServer = true; });   // ▶ only while the switch is on
        UsePane();
        var input = Scripted();
        var model = EmbeddedModelCatalog.Models[0];
        var embedded = UseEmbedded(new FakeEmbeddedLlm().Partial(model.Id, 10));
        var paused = DownloadRegistry.Current.Begin(Named(model), DownloadKind.Model, EmbeddedModelCatalog.Folder(embedded.ModelsDirectory, model), 100, resumable: true);
        paused.End(DownloadState.Paused);
        int installsUnderTheReply = -1;
        _chat.EnqueueText("One ", "two.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 0 && installsUnderTheReply < 0)
            {
                // Under the reply: /downloads, ▶ on the paused row, which waits for the idle line and says so; then the pane closes.
                PushLine(input, DownloadText.Word);
                await UntilAsync(() => Output.Contains(DownloadText.Title, StringComparison.Ordinal), ct);
                input.Push(Keys.Char(DownloadText.PauseKey));
                await UntilAsync(() => Output.Contains(DownloadText.AfterTheReply(Named(model)), StringComparison.Ordinal), ct);
                installsUnderTheReply = embedded.Installs.Count;
                input.Push(Keys.Escape);
                await UntilAsync(() => input.Queued == 0, ct);
            }
        };
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    PushLine(input, "hello");
                    break;
                case 1:
                    if (embedded.Installs.Count > 0)
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.Equal(0, installsUnderTheReply);
        Assert.Equal([model.Id], embedded.Installs);
        Assert.Contains(DownloadText.Resuming(Named(model)), output);   // ▶ is a resume, and says so (2026-12-17)
    }

    /// <summary>
    /// Install only on a model with nothing on disk says the download started, not "resuming" (2026-12-17, the Mac pass: a fresh home's first
    /// Install only said "📥 resuming …", since an install-only pick's serial 0 was read as a resume; ▶ alone says it now).
    /// </summary>
    [Fact]
    public async Task Downloads_InstallOnly_SaysTheDownloadStarted_NotResuming()
    {
        _settings.Update(d => { d.TtsOutput = false; d.EmbeddedLlmServer = true; });
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var model = EmbeddedModelCatalog.Models[0];
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    InstallOnlyFromTheCatalog(input, 0);
                    break;
                case 1:
                    if (embedded.Installs.Count > 0 && DownloadRegistry.Current.Snapshot().Any(e => e.Kind == DownloadKind.Model && e.State == DownloadState.Done))
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.Equal([model.Id], embedded.Installs);
        Assert.Contains(BackgroundJobText.DownloadStarted(model), output);
        Assert.DoesNotContain(DownloadText.Resuming(Named(model)), output);
        Assert.Empty(embedded.Starts);   // install only: no switch
    }

    /// <summary>
    /// The lower rule's 📥 reads the whole install's percent, as <c>/downloads</c> does, not the file being fetched (2026-12-17, the Mac pass: the
    /// rule said 22% of the model's file while the pane said 18% of the install, and would fall back to 0% at the next file). The install's
    /// phase says 80% of its file; its row has 250 of 1,000 bytes: the rule reads 25%.
    /// </summary>
    [Fact]
    public async Task Downloads_TheDownloadGlyph_ReadsTheWholeInstallsPercent_NotTheFiles()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var model = EmbeddedModelCatalog.Models[0];
        embedded.Download = _ => 1000;
        embedded.InstallLabel = "downloading " + model.Display + " (4 GB)… 80%";
        var release = new TaskCompletionSource();
        var reported = new TaskCompletionSource();
        bool idle = false;
        embedded.InstallGate = async ct =>
        {
            DownloadRegistry.Parent!.Wrap((IProgress<(long Received, long? Total)>?)null).Report((250, 1000));
            StepPastTheGrace(() => Volatile.Read(ref idle));      // the job past its grace, the line the user's
            reported.TrySetResult();
            await release.Task.WaitAsync(ct);
        };
        string whole = BackgroundJobText.DownloadGlyph + " " + DownloadText.Percent(0.25).Trim();
        string file = BackgroundJobText.DownloadGlyph + " 80%";
        string? seen = null;
        int step = 0, tries = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    InstallFromTheCatalog(input, 0);
                    break;
                case 1:
                    Volatile.Write(ref idle, true);
                    if (!reported.Task.IsCompleted)
                    {
                        break;
                    }

                    if (Output.Contains(whole, StringComparison.Ordinal) || Output.Contains(file, StringComparison.Ordinal) || ++tries > 20)
                    {
                        step++;
                        seen = Output;
                        release.SetResult();
                        break;
                    }

                    _time.Advance(ScreenPane.Tick);
                    PushLine(input, "/cwd");                   // a line to draw the rule again and read once more
                    break;
                case 2:
                    if (embedded.Starts.Count > 0)
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        await RunAsync();

        Assert.NotNull(seen);
        Assert.Contains(whole, seen);
        Assert.DoesNotContain(file, seen);
    }

    /// <summary>📥 on the Tool bar (2026-12-08, the user's ask): a double-click opens <c>/downloads</c>.</summary>
    [Fact]
    public async Task Downloads_TheToolbarsItem_OpensThePane()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ToolbarItems = [ToolbarItems.Downloads]; });
        UsePane();   // an empty line: row 100, the rule 101, the hint row 102, the toolbar 103
        StepsWhenIdle(
            input => { input.PushClick(0, 103); input.PushClick(0, 103); },   // 📥
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(DownloadText.Title, output);
        Assert.Contains(DownloadText.NoneYet, output);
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
    /// A double-click on 📥 over another pane closes it and opens <c>/downloads</c> at once (2026-12-18, the user's ask), and over <c>/downloads</c>
    /// itself only closes it; at the idle line, and under a reply, which runs on.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Downloads_ADoubleClickOnTheGlyph_OverAPane_SwitchesToIt_AndOverItselfCloses(bool underAReply)
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Width = 120;
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
        var running = DownloadRegistry.Current.Begin("a model", DownloadKind.Model, Path.Combine(_dir, "a.gguf"), 100, resumable: true);
        void Click(ScriptedInput i)
        {
            // The pane's lower edge, which carries 📥 here (OverlayRowsDrawn looks for a bare one).
            var lines = Output.Split('\n');
            int top = Array.FindLastIndex(lines, l => l.EndsWith(ScreenPane.CloseGlyph, StringComparison.Ordinal));
            int rule = 100 + Array.FindIndex(lines, top, l => l.EndsWith("% ─", StringComparison.Ordinal)) - top;
            i.PushClick(117, rule);
            i.PushClick(117, rule);
        }

        string afterSettings = "", afterItself = "";
        int mark = 0;
        int title = 0;
        var steps = new Action<ScriptedInput>[]
        {
            Line("/settings"),
            i => { mark = Output.Length; Click(i); },
            i => { afterSettings = Output[mark..]; title = CountOf(Output, DownloadText.Title); mark = Output.Length; Click(i); },
        };
        try
        {
            if (underAReply)
            {
                _chat.EnqueueText("One ", "two.");
                _chat.BeforeUpdate = async (n, ct) =>
                {
                    if (n != 1)
                    {
                        return;
                    }

                    PushLine(Scripted(), "/settings");
                    await UntilAsync(() => Output.Contains(SettingsMenu.Title + " │ ", StringComparison.Ordinal), ct);
                    await UntilAsync(() => Output[Output.LastIndexOf(SettingsMenu.Title, StringComparison.Ordinal)..].Contains("% ─\n", StringComparison.Ordinal), ct);
                    steps[1](Scripted());
                    await UntilAsync(() => Output[mark..].Contains(DownloadText.Title, StringComparison.Ordinal), ct);
                    await UntilAsync(() => Output[Output.LastIndexOf(DownloadText.Title, StringComparison.Ordinal)..].Contains("% ─\n", StringComparison.Ordinal), ct);
                    steps[2](Scripted());
                    await UntilAsync(() => Scripted().Queued == 0, ct);
                };
                LinesWhenIdle("hi", "/exit");
            }
            else
            {
                StepsWhenIdle([.. steps, i => { afterItself = Output[mark..]; PushLine(i, "/exit"); }]);
            }

            string output = await RunAsync();

            Assert.True(afterSettings.Contains(DownloadText.Title, StringComparison.Ordinal), output);
            Assert.True(title > 0);
            Assert.DoesNotContain(DownloadText.Title, afterItself, StringComparison.Ordinal);
            Assert.DoesNotContain("› /downloads", output);
            Assert.Equal(underAReply ? 1 : 0, _chat.Requests.Count);
            Assert.Equal(DownloadState.Running, DownloadRegistry.Current.Snapshot().Single(e => e.Name == "a model").State);
        }
        finally
        {
            running.End(DownloadState.Done);
        }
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

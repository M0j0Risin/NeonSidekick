using System.Text.RegularExpressions;
using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The model page (2026-12-09, Item #19): one page from the catalog and from <c>/hf</c>, a status line and the rows for the model's state; Install
/// only through the screen's hook, a stop that keeps the partial, Remove naming a shared file another installed build keeps, the link to the
/// other view as a jump.
/// </summary>
public partial class SettingsMenuTests
{
    private static EmbeddedModel E2b => EmbeddedModelCatalog.Find("gemma-4-e2b")!;

    private (SettingsMenu Menu, ScreenPane Pane, FakeEmbeddedLlm Embedded) PagePane(FakeEmbeddedLlm embedded)
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = embedded;
        return (menu, pane, embedded);
    }

    [Fact]
    public async Task Installed_ShowsUseNowRemoveTheLinkAndBack_UseNowHandsItOver()
    {
        var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));

        Push(Keys.Enter);
        Assert.Equal(ModelPageEnd.Closed, await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "Embedded models › Gemma 4 E2B", CancellationToken.None));

        Assert.Equal("gemma-4-e2b", menu.TakePendingEmbeddedModel()!.Id);
        Assert.Contains(SettingsMenu.UseNowRow, Output);
        Assert.Contains(SettingsMenu.RemoveRow(E2b, embedded.FreedBytes(E2b)), Output);
        Assert.Contains(EmbeddedLlmText.ShowOnHfRow, Output);
        Assert.Contains(EmbeddedLlmText.StateInstalled + " · ", Output);   // no GPU read: no mark or context before it
        Assert.DoesNotContain(EmbeddedLlmText.CopyFileNameRow, Output);   // /hf's alone
        pane.Dispose();
    }

    [Fact]
    public async Task TheRunningModel_ReadsAlreadyInUse_AndItsEnterDoesNothing()
    {
        var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
        embedded.SetRunning(new EmbeddedServerInfo(new Uri("http://127.0.0.1:1/v1"), 1, "k", LlamaBackend.Cuda, "gemma-4-e2b", true));

        Push(Keys.Enter, Keys.Escape);
        Assert.Equal(ModelPageEnd.Back, await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None));

        Assert.Contains(EmbeddedLlmText.UseNowInUseRow, Output);
        Assert.Null(menu.TakePendingEmbeddedModel());
        pane.Dispose();
    }

    [Fact]
    public async Task NotOnDisk_InstallAndUse_AndInstallOnly_ThroughTheHook_ThePageStays()
    {
        var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm());
        var only = new List<string>();
        menu.InstallOnly = (model, _) => { only.Add(model.Id); return Task.FromResult(true); };

        Push(Keys.Down, Keys.Enter, Keys.Escape);
        Assert.Equal(ModelPageEnd.Back, await menu.ModelPageAsync(embedded, E2b, ModelPageView.HuggingFace, "c", CancellationToken.None, copy: () => true));

        Assert.Equal(["gemma-4-e2b"], only);
        Assert.Contains("Install and use (download ", Output);
        Assert.Contains(EmbeddedLlmText.InstallOnlyRow, Output);
        Assert.Contains(EmbeddedLlmText.ShowInCatalogRow, Output);
        Assert.Contains(EmbeddedLlmText.CopyFileNameRow, Output);
        Assert.Null(menu.TakePendingEmbeddedModel());
        pane.Dispose();
    }

    [Fact]
    public async Task WithoutTheHook_InstallOnlyIsNotOffered()
    {
        var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm());

        Push(Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);

        Assert.DoesNotContain(EmbeddedLlmText.InstallOnlyRow, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task Downloading_OffersStopTheDownload_WhichCallsTheKeepingStop()
    {
        var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm().Partial("gemma-4-e2b", 40));
        bool downloading = true;
        var stopped = new List<string>();
        menu.DownloadingNow = _ => downloading;
        menu.StopDownload = model => { stopped.Add(model.Id); downloading = false; return Task.CompletedTask; };

        Push(Keys.Enter, Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);

        Assert.Equal(["gemma-4-e2b"], stopped);
        Assert.Contains(EmbeddedLlmText.StopDownloadRow, Output);
        Assert.Contains(EmbeddedLlmText.StateDownloading + " · ", Output);
        Assert.Contains(SettingsMenu.RemovePartialRow, Output);   // drawn again after the stop: the partial's rows
        pane.Dispose();
    }

    [Fact]
    public async Task TheLink_IsAJump_ToTheOtherView()
    {
        var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));

        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Use now, Remove, Alias, Show on Hugging Face
        Assert.Equal(ModelPageEnd.Closed, await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None));

        Assert.True(menu.HasModelJump);
        var jump = menu.TakeModelJump()!;
        Assert.Equal(("gemma-4-e2b", true), (jump.Model.Id, jump.ToHuggingFace));
        Assert.Null(menu.TakeModelJump());
        pane.Dispose();
    }

    [Fact]
    public void Remove_NamesTheKindOfASharedFile_AnotherInstalledBuildKeeps_NeverTheBuild()
    {
        var other = E2b with { Id = "gemma-4-e2b-other", Quant = "Q4_K_M" };
        var embedded = new FakeEmbeddedLlm { Catalog = [E2b, other] }.Installed("gemma-4-e2b", "gemma-4-e2b-other");

        var stays = SettingsMenu.SharedStays(embedded, E2b);

        Assert.Equal([EmbeddedLlmText.VisionKind, EmbeddedLlmText.DrafterKind], stays);   // E2B has both, vision first
        Assert.Equal("Remove (frees 1 GB; vision stays, drafter stays)", EmbeddedLlmText.RemoveFreesRow(1_000_000_000, stays));
        Assert.DoesNotContain(other.Quant, EmbeddedLlmText.RemoveFreesRow(1_000_000_000, stays));   // the user's ask: no build named
        Assert.Empty(SettingsMenu.SharedStays(new FakeEmbeddedLlm { Catalog = [E2b, other] }.Installed("gemma-4-e2b"), E2b));   // the other not installed

        // Vision only: the other build carries another drafter; drafter only: another projector.
        var drafterless = other with { Drafter = new EmbeddedFile("mtp-other.gguf", 5, new string('e', 64)) };
        Assert.Equal([EmbeddedLlmText.VisionKind], SettingsMenu.SharedStays(new FakeEmbeddedLlm { Catalog = [E2b, drafterless] }.Installed("gemma-4-e2b", "gemma-4-e2b-other"), E2b));
        Assert.Equal("Remove (frees 1 GB; vision stays)", EmbeddedLlmText.RemoveFreesRow(1_000_000_000, [EmbeddedLlmText.VisionKind]));
        var visionless = other with { Mmproj = new EmbeddedFile("mmproj-other.gguf", 5, new string('f', 64)) };
        Assert.Equal([EmbeddedLlmText.DrafterKind], SettingsMenu.SharedStays(new FakeEmbeddedLlm { Catalog = [E2b, visionless] }.Installed("gemma-4-e2b", "gemma-4-e2b-other"), E2b));
        Assert.Equal("Remove (frees 1 GB)", EmbeddedLlmText.RemoveFreesRow(1_000_000_000, []));
    }

    [Fact]
    public async Task Yours_OffersForget_WhichAsks_TakesTheEntry_AndTheRowGoes()
    {
        string models = Path.Combine(Path.GetTempPath(), "neon-forget-" + Guid.NewGuid().ToString("N"));
        try
        {
            var entry = new CatalogRepoFile
            {
                Repository = "acme/Acme-7B-GGUF", Revision = "fc034cfff751157913579611efad8462ac1be606", Display = "Acme 7B", Card = "Qwen3",
                Builds = [new CatalogBuild { Id = "acme-7b-q4", Quant = "Q4_K_M", File = new CatalogFileEntry { Name = "a.gguf", Bytes = 100, Sha256 = new string('b', 64) } }],
            };
            EmbeddedCatalogFile.SaveYours(models, entry);
            var mine = Assert.Single(EmbeddedCatalogFile.LoadYours(models, EmbeddedModelCatalog.Models));
            int reloads = 0;
            var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm { Catalog = [E2b, mine], ModelsDirectory = models, OnReload = () => reloads++ });

            Push(Keys.Down, Keys.Down, Keys.Enter);   // Install and use, Alias, Forget
            Push(Keys.Down, Keys.Enter);              // the question: No, then Yes
            Assert.Equal(ModelPageEnd.Back, await menu.ModelPageAsync(embedded, mine, ModelPageView.Catalog, "c", CancellationToken.None));

            Assert.Contains(EmbeddedLlmText.ForgetRow, Output);
            Assert.Contains(EmbeddedLlmText.ForgetQuestion(mine, onDisk: false), Output);
            Assert.Equal(1, reloads);
            Assert.Empty(EmbeddedCatalogFile.LoadYours(models, EmbeddedModelCatalog.Models));
            pane.Dispose();
        }
        finally
        {
            if (Directory.Exists(models))
            {
                Directory.Delete(models, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ABuiltIn_HasNoForget()
    {
        var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));

        Push(Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);

        Assert.DoesNotContain(EmbeddedLlmText.ForgetRow, Output);
        pane.Dispose();
    }

    [Fact]
    public void ARunningOrQueuedDownload_IsTheRowsWords()
    {
        string models = Path.Combine(Path.GetTempPath(), "neon-words-" + Guid.NewGuid().ToString("N"));
        string folder = EmbeddedModelCatalog.Folder(models, E2b);
        Assert.Null(SettingsMenu.DownloadWordsOf(models, E2b));
        var queued = NeonSidekick.Downloads.DownloadRegistry.Current.Begin("e2b", NeonSidekick.Downloads.DownloadKind.Model, folder, 10_000_000_000, resumable: true, queued: true);
        try
        {
            Assert.Equal(EmbeddedLlmText.QueuedWords, SettingsMenu.DownloadWordsOf(models, E2b));
        }
        finally
        {
            NeonSidekick.Downloads.DownloadRegistry.Current.Remove(queued.Id);
        }

        Assert.Equal("⬇ 45% · 4.5 GB of 10 GB", EmbeddedLlmText.DownloadingWords(4_500_000_000, 10_000_000_000));
        Assert.Equal("⬇ 4.5 GB", EmbeddedLlmText.DownloadingWords(4_500_000_000, null));
    }

    [Fact]
    public void TheStatusLine_JoinsWhatItKnows()
    {
        Assert.Equal("✅ fits · 32k · installed · 4.3 GB (2 parts)", EmbeddedLlmText.ModelStatusLine(FitMark.Fits, " 32k ", "installed", 4_300_000_000, parts: 2));
        Assert.Equal("download 4.3 GB · 4.3 GB", EmbeddedLlmText.ModelStatusLine(null, null, EmbeddedLlmText.StateDownload(4_300_000_000), 4_300_000_000));
    }

    // ── The alias, vision and drafter rows (2026-12-11, the user's asks) ──

    private string ChoiceModels => Path.Combine(_dir, "models", "llm");

    private static readonly string BfSha = new('a', 64);

    /// <summary>E2B's repository at its commit: its own projector and drafter (the catalog's), a BF16 projector, a Q4_0 drafter and a DFlash one.</summary>
    private static NeonSidekick.HuggingFace.HfRepo E2bRepo() => HfTestData.Repo(E2b.Repository,
    [
        new(E2b.Mmproj!.Name, E2b.Mmproj.Bytes, E2b.Mmproj.Sha256),
        new("mmproj-BF16.gguf", 928_000_000, BfSha),
        new(E2b.Drafter!.Name, E2b.Drafter.Bytes, E2b.Drafter.Sha256),
        new("mtp-gemma-4-E2B-Q4_0.gguf", 300_000_000, new string('c', 64)),
        new("dflash-gemma-4-E2B.gguf", 200_000_000, new string('d', 64)),
        new("gemma-4-E2B-it-Q4_K_M.gguf", 3_000_000_000, new string('e', 64)),
    ]);

    private (SettingsMenu Menu, ScreenPane Pane, FakeEmbeddedLlm Embedded) ChoicePane(FakeEmbeddedLlm? embedded = null, Func<int>? reads = null)
    {
        var (menu, pane, fake) = PagePane(embedded ?? new FakeEmbeddedLlm { ModelsDirectory = ChoiceModels }.Installed("gemma-4-e2b"));
        Directory.CreateDirectory(ChoiceModels);
        menu.RepoAt = (_, _) => Task.FromResult<(NeonSidekick.HuggingFace.HfRepo?, string?)>((E2bRepo(), null));
        return (menu, pane, fake);
    }

    [Fact]
    public async Task Alias_OnThePane_RenamesTheCrumb_AddsTheCatalogName_AndClears_AndRefusesTooLong()
    {
        var (menu, pane, embedded) = ChoicePane();

        Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);   // Use now, Remove, Alias
        _console.Input.PushText("Tiny Gemma");
        Push(Keys.Enter);
        Push(Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);   // the cursor stays on Alias
        _console.Input.PushText(new string('x', 47));
        Push(Keys.Enter);
        Push(Keys.Enter, Keys.Escape);   // Esc keeps it
        Push(Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace, Keys.Enter);   // blank: the catalog name
        Push(Keys.Escape);
        Assert.Equal(ModelPageEnd.Back, await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None, crumbOf: m => "c › " + m.Display));

        Assert.Contains(EmbeddedLlmText.AliasKeys, Output);
        Assert.Contains(EmbeddedLlmText.AliasRow(null), Output);
        Assert.Contains(EmbeddedLlmText.AliasRow("Tiny Gemma"), Output);
        Assert.Contains("c › Tiny Gemma", Output);
        Assert.Contains("· " + E2b.Display, Output);   // the status line ends with the catalog's name
        Assert.Contains(EmbeddedLlmText.AliasSet("Tiny Gemma", E2b), Output);
        Assert.Contains(EmbeddedLlmText.AliasTooLong(EmbeddedBuildChoices.AliasMaxCells), Output);
        Assert.Contains(EmbeddedLlmText.AliasCleared(E2b), Output);
        Assert.Null(EmbeddedBuildChoices.Read(ChoiceModels).For(E2b.Id));
        Assert.Equal("Tiny Gemma is now the name for Gemma 4 E2B " + E2b.Quant, EmbeddedLlmText.AliasSet("Tiny Gemma", E2b));
        pane.Dispose();
    }

    [Fact]
    public async Task Alias_WithoutThePane_TakesThePlainPrompt()
    {
        var embedded = new FakeEmbeddedLlm { ModelsDirectory = ChoiceModels }.Installed("gemma-4-e2b");
        Directory.CreateDirectory(ChoiceModels);
        _menu.EmbeddedLlm = embedded;

        Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);
        _console.Input.PushText("Tiny");
        Push(Keys.Enter, Keys.Escape);
        await _menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);

        Assert.Contains(SettingsMenu.PromptTitle("c › " + EmbeddedLlmText.AliasCrumb, EmbeddedLlmText.AliasKeys), Output);
        Assert.Equal("Tiny", EmbeddedBuildChoices.Read(ChoiceModels).For(E2b.Id)!.Alias);
    }

    [Fact]
    public async Task Vision_ListsTheCatalogsPickFirst_ThenTheRepos_ThenNone_AndAPickSwitches_Drops_AndDownloads()
    {
        int reads = 0;
        var only = new List<EmbeddedModel>();
        var (menu, pane, embedded) = ChoicePane();
        menu.RepoAt = (_, _) => { reads++; return Task.FromResult<(NeonSidekick.HuggingFace.HfRepo?, string?)>((E2bRepo(), null)); };
        menu.InstallOnly = (model, _) => { only.Add(model); return Task.FromResult(true); };

        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Vision
        Push(Keys.Down, Keys.Enter);                         // BF16
        Push(Keys.Down, Keys.Enter, Keys.Escape);            // Drafter, read no more, Esc
        Push(Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);

        Assert.Equal(1, reads);   // one read serves both pickers
        Assert.Contains(EmbeddedLlmText.PickerRow("F16", EmbeddedLlmText.FileWords(E2b.Mmproj!), false, true, true), Output);
        Assert.Contains(EmbeddedLlmText.PickerRow("BF16", "mmproj-BF16.gguf · 928 MB", false, false, false), Output);
        Assert.Contains(EmbeddedLlmText.PickerRow(EmbeddedLlmText.NoneTag, EmbeddedLlmText.NoVisionWords, false, false, false), Output);
        Assert.Equal(BfSha, EmbeddedBuildChoices.Read(ChoiceModels).For(E2b.Id)!.Vision!.Sha256);
        Assert.Equal(E2b.Mmproj!.Sha256, Assert.Single(embedded.Dropped).Sha256);
        Assert.Equal(BfSha, Assert.Single(only).Mmproj!.Sha256);   // a new projector downloads at once
        Assert.Contains(EmbeddedLlmText.VisionRow(new EmbeddedFile("mmproj-BF16.gguf", 928_000_000, BfSha)), Output);
        Assert.Contains(EmbeddedLlmText.Switched(EmbeddedLlmText.VisionCrumb, E2b, new EmbeddedFile("mmproj-BF16.gguf", 928_000_000, BfSha),
            EmbeddedLlmText.FateFreed(E2b.Mmproj.Bytes), running: false, drafterOff: false), Output);
        Assert.Contains(EmbeddedLlmText.PickerRow("DFlash", "dflash-gemma-4-E2B.gguf · 200 MB", false, false, false), Output);
        pane.Dispose();
    }

    /// <summary>
    /// A switch whose download faults in any way says the switch, then why the file didn't start, and the page stays (2026-12-13, review #5/#9:
    /// a fault other than a file one left the pane after the choice was saved).
    /// </summary>
    [Fact]
    public async Task Vision_AnInstallOnlyThatFaults_SaysSwitched_ThenTheError_AndThePageStays()
    {
        var (menu, pane, embedded) = ChoicePane();
        menu.RepoAt = (_, _) => Task.FromResult<(NeonSidekick.HuggingFace.HfRepo?, string?)>((E2bRepo(), null));
        menu.InstallOnly = (_, _) => throw new InvalidOperationException("the queue broke");

        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Vision
        Push(Keys.Down, Keys.Enter);                         // BF16
        Push(Keys.Escape);
        Assert.Equal(ModelPageEnd.Back, await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None));

        Assert.Equal(BfSha, EmbeddedBuildChoices.Read(ChoiceModels).For(E2b.Id)!.Vision!.Sha256);
        Assert.Contains(EmbeddedLlmText.Switched(EmbeddedLlmText.VisionCrumb, E2b, new EmbeddedFile("mmproj-BF16.gguf", 928_000_000, BfSha),
            EmbeddedLlmText.FateFreed(E2b.Mmproj!.Bytes), running: false, drafterOff: false), Output);
        Assert.Contains(EmbeddedLlmText.InstallOnlyFailed("the queue broke"), Output);
        pane.Dispose();
    }

    /// <summary>
    /// A switch on a model whose weights aren't whole saves the choice and downloads nothing (2026-12-13, review #29: Install only fetched the whole
    /// model, past the won't-fit and update questions); the notice says it downloads with the model. Absent, then outdated.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AVisionSwitch_OnAModelNotInstalled_SavesTheChoice_AndDownloadsNothing(bool outdated)
    {
        var only = new List<EmbeddedModel>();
        var fake = new FakeEmbeddedLlm { ModelsDirectory = ChoiceModels };
        var (menu, pane, embedded) = ChoicePane(outdated ? fake.Outdated("gemma-4-e2b") : fake);
        menu.InstallOnly = (model, _) => { only.Add(model); return Task.FromResult(true); };

        Push(Keys.Down, Keys.Down, Keys.Down);
        if (outdated)
        {
            Push(Keys.Down);   // its Remove row first
        }

        Push(Keys.Enter);                 // Vision
        Push(Keys.Down, Keys.Enter);      // BF16
        Push(Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);

        Assert.Empty(only);
        Assert.Equal(BfSha, EmbeddedBuildChoices.Read(ChoiceModels).For(E2b.Id)!.Vision!.Sha256);
        Assert.Contains(EmbeddedLlmText.Switched(EmbeddedLlmText.VisionCrumb, E2b, new EmbeddedFile("mmproj-BF16.gguf", 928_000_000, BfSha),
            EmbeddedLlmText.FateFreed(E2b.Mmproj!.Bytes), running: false, drafterOff: false, withModel: true), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task ADrafterSwitch_WithEmbeddedDrafterOff_DownloadsNothing_AndSaysSo_AndRunningSaysNextLoad()
    {
        _settings.Update(d => d.EmbeddedDrafter = false);
        var only = new List<EmbeddedModel>();
        var (menu, pane, embedded) = ChoicePane();
        embedded.SetRunning(new EmbeddedServerInfo(new Uri("http://127.0.0.1:1/v1"), 1, "k", LlamaBackend.Cuda, "gemma-4-e2b", true));
        embedded.Drop = _ => SharedDrop.Stays;
        menu.InstallOnly = (model, _) => { only.Add(model); return Task.FromResult(true); };

        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Drafter
        Push(Keys.Down, Keys.Enter, Keys.Escape);                       // the Q4_0 MTP file
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);

        Assert.Empty(only);
        var q4 = new EmbeddedFile("mtp-gemma-4-E2B-Q4_0.gguf", 300_000_000, new string('c', 64));
        Assert.Contains(EmbeddedLlmText.Switched(EmbeddedLlmText.DrafterCrumb, E2b, q4, EmbeddedLlmText.FateStays, running: true, drafterOff: true), Output);
        Assert.EndsWith("; old file stays; applies at its next load; downloads when Embedded drafter is on",
            EmbeddedLlmText.Switched(EmbeddedLlmText.DrafterCrumb, E2b, q4, EmbeddedLlmText.FateStays, running: true, drafterOff: true));
        Assert.Equal(DraftKind.Mtp, EmbeddedBuildChoices.Read(ChoiceModels).For(E2b.Id)!.Draft);
        pane.Dispose();
    }

    [Fact]
    public async Task ABuildWhoseCatalogPickIsNone_ShowsOneNoneRow_FirstAndMarked()
    {
        var headed = E2b with { Drafter = null, MtpHead = true };
        var (menu, pane, embedded) = ChoicePane(new FakeEmbeddedLlm { Catalog = [headed], ModelsDirectory = ChoiceModels }.Installed("gemma-4-e2b"));

        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Escape, Keys.Escape);   // Drafter, Esc, Esc
        await menu.ModelPageAsync(embedded, headed, ModelPageView.Catalog, "c", CancellationToken.None);

        string none = EmbeddedLlmText.PickerRow(EmbeddedLlmText.NoneTag, EmbeddedLlmText.HeadWords, false, true, true);
        Assert.Contains(none, Output);
        Assert.Contains(EmbeddedLlmText.DrafterRow(headed), Output);
        Assert.Equal("Drafter: " + EmbeddedLlmText.HeadWords, EmbeddedLlmText.DrafterRow(headed));
        Assert.Null(EmbeddedBuildChoices.Read(ChoiceModels).For(headed.Id));   // Esc: nothing written
        pane.Dispose();
    }

    [Fact]
    public async Task VisionAndDrafter_AreHiddenWithoutTheRead()
    {
        var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
        Push(Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);
        Assert.DoesNotContain(EmbeddedLlmText.VisionRow(E2b.Mmproj), Output);
        Assert.Contains(EmbeddedLlmText.AliasRow(null), Output);   // the alias needs no read
        pane.Dispose();
    }

    [Fact]
    public async Task VisionAndDrafter_AreHiddenWhileDownloading_TheAliasStays()
    {
        var (menu, pane, embedded) = ChoicePane(new FakeEmbeddedLlm { ModelsDirectory = ChoiceModels }.Partial("gemma-4-e2b", 40));
        menu.DownloadingNow = _ => true;
        Push(Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);
        Assert.DoesNotContain(EmbeddedLlmText.VisionRow(E2b.Mmproj), Output);
        Assert.Contains(EmbeddedLlmText.AliasRow(null), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task AFailedRead_IsThePanesError()
    {
        var (menu, pane, embedded) = ChoicePane();
        menu.RepoAt = (_, _) => Task.FromResult<(NeonSidekick.HuggingFace.HfRepo?, string?)>((null, "no network"));
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);
        Assert.Contains("no network", Output);
        Assert.Contains(EmbeddedLlmText.ReadingHf, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task AVisionSwitch_IsRefusedUnderAReplyOnThatModel()
    {
        _settings.Update(d =>
        {
            d.LlmUrl = EmbeddedEndpoint.BaseUrl.AbsoluteUri;
            d.LlmModel = "gemma-4-e2b";
        });
        var (menu, pane, embedded) = ChoicePane();
        using var reply = new CancellationTokenSource();

        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.HuggingFace, "c", CancellationToken.None, reply: new ReplyRun(reply.Token));

        Assert.Contains(SettingsMenu.NotWhileReplyRunsNotice, Output);
        Assert.Null(EmbeddedBuildChoices.Read(ChoiceModels).For(E2b.Id));
        pane.Dispose();
    }

    [Fact]
    public async Task AStoppedVisionDownload_SaysVisionFileToDownload_AndOffersRemoveFrees_NeverThePartial()
    {
        var (menu, pane, embedded) = PagePane(new FakeEmbeddedLlm().VisionMissing("gemma-4-e2b"));

        Push(Keys.Escape);
        await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None);

        Assert.Contains(EmbeddedLlmText.StateVisionToDownload(E2b.Mmproj!.Bytes), Output);
        Assert.Contains(EmbeddedLlmText.RemoveFreesRow(embedded.FreedBytes(E2b), []), Output);
        Assert.DoesNotContain(SettingsMenu.RemovePartialRow, Output);
        Assert.Contains(SettingsMenu.InstallRow(E2b, 0, embedded.BytesToDownload(E2b, true)), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task TheCatalog_KeepsItsCursorOnTheModel_AfterAnAliasReSortsIt_AndItsCrumbTakesTheName()
    {
        static EmbeddedModel Built(string id, string display) => E2b with { Id = id, Display = display };
        var embedded = new FakeEmbeddedLlm { Catalog = [Built("alpha", "Alpha"), Built("zeta", "Zeta")], ModelsDirectory = ChoiceModels }.Installed("alpha", "zeta");
        Directory.CreateDirectory(ChoiceModels);
        var (menu, pane, _) = PagePane(embedded);

        Push(Keys.Down, Keys.Enter);                                                       // Zeta's page
        Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);   // Alias
        _console.Input.PushText("Aardvark");
        Push(Keys.Enter, Keys.Escape);                                                     // back to the list, now first
        Push(Keys.Enter, Keys.Escape, Keys.Escape);                                        // the cursor's model again
        await menu.PickEmbeddedModelAsync(CancellationToken.None);

        Assert.Equal(2, Regex.Matches(Output, "› Aardvark " + Regex.Escape(E2b.Quant)).Count);
        Assert.Equal(["zeta", "alpha"], embedded.Catalog.Select(m => m.Id));
        pane.Dispose();
    }
}

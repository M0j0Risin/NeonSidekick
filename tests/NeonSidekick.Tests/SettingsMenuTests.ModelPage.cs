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

        Push(Keys.Down, Keys.Down, Keys.Enter);   // Use now, Remove, Show on Hugging Face
        Assert.Equal(ModelPageEnd.Closed, await menu.ModelPageAsync(embedded, E2b, ModelPageView.Catalog, "c", CancellationToken.None));

        Assert.True(menu.HasModelJump);
        var jump = menu.TakeModelJump()!;
        Assert.Equal(("gemma-4-e2b", true), (jump.Model.Id, jump.ToHuggingFace));
        Assert.Null(menu.TakeModelJump());
        pane.Dispose();
    }

    [Fact]
    public void Remove_NamesASharedFile_AnotherInstalledBuildKeeps()
    {
        var other = E2b with { Id = "gemma-4-e2b-other", Quant = "Q4_K_M" };
        var embedded = new FakeEmbeddedLlm { Catalog = [E2b, other] }.Installed("gemma-4-e2b", "gemma-4-e2b-other");

        var stays = SettingsMenu.SharedStays(embedded, E2b);

        Assert.Contains((EmbeddedLlmText.VisionKind, other.Display + " Q4_K_M"), stays);
        Assert.Contains("; the vision file stays, " + other.Display + " Q4_K_M uses it", EmbeddedLlmText.RemoveFreesRow(1_000_000_000, stays));
        Assert.Empty(SettingsMenu.SharedStays(new FakeEmbeddedLlm { Catalog = [E2b, other] }.Installed("gemma-4-e2b"), E2b));   // the other not installed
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

            Push(Keys.Down, Keys.Enter);              // Install and use, Forget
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
}

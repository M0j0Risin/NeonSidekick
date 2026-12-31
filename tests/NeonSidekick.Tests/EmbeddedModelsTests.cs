using System.Net;
using System.Net.Http.Headers;
using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// <see cref="EmbeddedModels"/> over a tiny catalog of fake GGUF files with real checksums, served by a stub handler, and
/// <see cref="EmbeddedLlmService"/> over it and a <see cref="FakeLlamaServerHost"/> (2026-09-29).
/// </summary>
public class EmbeddedModelsTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly StubHttpMessageHandler _http = new();
    private readonly byte[] _weights = FakeModelFiles.GgufBytes(30_000);
    private readonly byte[] _mmproj = FakeModelFiles.GgufBytes(10_000)[..9_000];
    private readonly byte[] _runtimeZip = FakeModelFiles.Zip(("llama-server.exe", "server"), ("ggml-cuda.dll", "cuda"));
    private readonly byte[] _vulkanZip = FakeModelFiles.Zip(("llama-server.exe", "server"), ("ggml-vulkan.dll", "vulkan"));
    private readonly EmbeddedModel _model;
    private readonly EmbeddedModels _files;

    public EmbeddedModelsTests()
    {
        _model = new EmbeddedModel(
            "tiny-model",
            "Tiny Model",
            "Q4",
            "test/tiny",
            "abc",
            new EmbeddedFile("tiny.gguf", _weights.Length, FakeModelFiles.Sha256(_weights)),
            new EmbeddedFile("mmproj-tiny.gguf", _mmproj.Length, FakeModelFiles.Sha256(_mmproj)),
            new EmbeddedSampling(1.0, 0.95, 64));
        _files = new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [_model], Runtime);
        Serve(EmbeddedModelCatalog.Url(_model, _model.Model).AbsoluteUri, _weights);
        Serve(EmbeddedModelCatalog.Url(_model, _model.Mmproj!).AbsoluteUri, _mmproj);
        Serve("https://example.test/cuda.zip", _runtimeZip);
        Serve("https://example.test/vulkan.zip", _vulkanZip);
    }

    public void Dispose()
    {
        try { Directory.Delete(_home, recursive: true); } catch { /* best effort */ }
    }

    private string ModelsDir => Path.Combine(_home, "models", "llm");

    private string LlamaDir => Path.Combine(_home, "llama");

    private string SharedDir => EmbeddedModelCatalog.SharedFolder(ModelsDir);

    private ArchiveSetSpec Runtime(LlamaBackend backend)
    {
        var zip = backend == LlamaBackend.Vulkan ? _vulkanZip : _runtimeZip;
        string name = backend == LlamaBackend.Vulkan ? "vulkan.zip" : "cuda.zip";
        return new ArchiveSetSpec(
            EmbeddedLlmText.RuntimeDisplay(backend),
            LlamaRelease.Folder(LlamaDir, backend),
            [new ArchivePart(name, new Uri("https://example.test/" + name), zip.Length, FakeModelFiles.Sha256(zip))],
            [LlamaRelease.ServerExecutable]);
    }

    private void Serve(string url, byte[] body) =>
        _http.Map(url, (request, _) =>
        {
            if (request.Headers.Range?.Ranges.FirstOrDefault()?.From is { } from)
            {
                var rest = new ByteArrayContent(body[(int)from..]);
                rest.Headers.ContentRange = new ContentRangeHeaderValue(from, body.Length - 1, body.Length);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = rest });
            }

            return Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, body, "application/octet-stream"));
        });

    // ── EmbeddedModels ─────────────────────────────────────────────────────────

    [Fact]
    public void State_IsAbsent_ThenPartial_ThenInstalled()
    {
        Assert.Equal(EmbeddedModelState.Absent, _files.State(_model));

        string partial = ModelStore.PartialPath(_files.WeightsPath(_model));
        Directory.CreateDirectory(Path.GetDirectoryName(partial)!);
        File.WriteAllBytes(partial, _weights[..19_500]);
        Assert.Equal(new EmbeddedModelState(EmbeddedModelStateKind.Partial, 50), _files.State(_model));   // 19500 of 39000

        File.WriteAllBytes(_files.WeightsPath(_model), _weights);
        File.Delete(partial);
        Directory.CreateDirectory(SharedDir);
        File.WriteAllBytes(_files.MmprojPath(_model)!, _mmproj);
        Assert.Equal(EmbeddedModelState.Installed, _files.State(_model));
        Assert.Equal([_model], _files.Installed());
        Assert.Equal(39_000, _files.InstalledBytes());
    }

    /// <summary>
    /// A copy the catalog has since replaced (2026-12-11, plan Item #5: Qwen3.8 27B NVFP4's re-released tiers): whole at its path at another size reads
    /// Outdated, not absent; a download under way beside it stays Partial; it is no installed model; its removal frees its own size; the install
    /// replaces it (the store discards the wrong-size file before its disk check) and it reads Installed.
    /// </summary>
    [Fact]
    public async Task State_AnOlderCopy_IsOutdated_AndTheInstallReplacesIt()
    {
        byte[] old = FakeModelFiles.GgufBytes(25_000);
        Directory.CreateDirectory(Path.Combine(ModelsDir, "tiny-model"));
        Directory.CreateDirectory(SharedDir);
        File.WriteAllBytes(_files.WeightsPath(_model), old);
        File.WriteAllBytes(_files.MmprojPath(_model)!, _mmproj);

        var state = _files.State(_model);
        Assert.Equal(EmbeddedModelStateKind.Outdated, state.Kind);
        Assert.True(state.IsOutdated);
        Assert.False(state.IsInstalled);
        Assert.Empty(_files.Installed());
        Assert.Equal(old.Length + _mmproj.Length, _files.FreedBytes(_model));   // its own size, not the catalog's
        Assert.Equal(_weights.Length, _files.BytesToDownload(_model));
        Assert.True(NeonSidekick.App.SettingsMenu.EmbeddedModelMatches("update", _model, state));
        Assert.False(NeonSidekick.App.SettingsMenu.EmbeddedModelMatches("download", _model, state));

        string partial = ModelStore.PartialPath(_files.WeightsPath(_model));
        File.WriteAllBytes(partial, _weights[..100]);
        Assert.Equal(EmbeddedModelStateKind.Partial, _files.State(_model).Kind);   // a download under way beside it
        File.Delete(partial);

        var result = await _files.InstallAsync(_model, null, CancellationToken.None);
        Assert.True(result.Ok, result.Detail);
        Assert.Equal(_weights, File.ReadAllBytes(_files.WeightsPath(_model)));
        Assert.Equal(EmbeddedModelState.Installed, _files.State(_model));
    }

    [Fact]
    public async Task AnOutdatedModel_IsRefusedToStart_WithItsOwnWords()
    {
        Directory.CreateDirectory(Path.Combine(ModelsDir, "tiny-model"));
        Directory.CreateDirectory(SharedDir);
        File.WriteAllBytes(_files.WeightsPath(_model), FakeModelFiles.GgufBytes(25_000));
        File.WriteAllBytes(_files.MmprojPath(_model)!, _mmproj);
        await using var service = new EmbeddedLlmService(_files, new FakeLlamaServerHost(), Cuda, () => 8L << 30);

        var refused = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None));
        Assert.Equal("Tiny Model has a newer file; update it in /server", refused.Message);
        Assert.Equal(EmbeddedLlmText.Outdated(_model), refused.Message);
        Assert.Equal("update    · 39 KB", EmbeddedLlmText.RowDetail(new EmbeddedModelState(EmbeddedModelStateKind.Outdated), 39_000));
        Assert.Equal("update 17.6 GB", EmbeddedLlmText.StateUpdate(17_570_822_724));
        Assert.Equal("Tiny Model has a newer file; the one here may not load in llama.cpp " + LlamaRelease.Tag + ". Download it now (download 30 KB)?",
            EmbeddedLlmText.UpdateQuestion(_model, 0, 30_000));
    }

    [Fact]
    public void State_CountsTheParts_OfAParallelDownload()
    {
        // 2026-09-30 (Embedded HF download type parallel): a download cut short leaves parts, not a .partial.
        string weights = _files.WeightsPath(_model);
        Directory.CreateDirectory(Path.GetDirectoryName(weights)!);
        File.WriteAllBytes(ParallelDownload.PartPath(weights, 0, 8), new byte[9_000]);
        File.WriteAllBytes(ParallelDownload.PartPath(weights, 5, 8), new byte[10_500]);

        Assert.Equal(new EmbeddedModelState(EmbeddedModelStateKind.Partial, 50), _files.State(_model));   // 19500 of 39000
    }

    [Fact]
    public void State_IsAbsent_WithOnlyTheWholeSharedProjector_ThenPartial_OnceTheWeightsStart()
    {
        // 2026-10-09, the user's report: another build's projector alone read "paused · 6%".
        Directory.CreateDirectory(SharedDir);
        File.WriteAllBytes(_files.MmprojPath(_model)!, _mmproj);

        Assert.Equal(EmbeddedModelState.Absent, _files.State(_model));
        Assert.Equal(_model.Model.Bytes, _files.BytesToDownload(_model));

        string partial = ModelStore.PartialPath(_files.WeightsPath(_model));
        Directory.CreateDirectory(Path.GetDirectoryName(partial)!);
        File.WriteAllBytes(partial, _weights[..10_500]);
        Assert.Equal(new EmbeddedModelState(EmbeddedModelStateKind.Partial, 50), _files.State(_model));   // 10500 + 9000 of 39000
    }

    /// <summary>
    /// Split weights (2026-12-09, Item #18): each part fetched and checked against its own hash, installed only with both whole, the first part
    /// what a start loads, both counted to fetch and to free, a part's partial counted as held.
    /// </summary>
    [Fact]
    public async Task SplitWeights_FetchEveryPart_AndCountAsInstalledOnlyWhole()
    {
        // Each shard a GGUF of its own, as gguf-split writes them (the store checks every download's magic).
        byte[] one = FakeModelFiles.GgufBytes(20_000), two = FakeModelFiles.GgufBytes(12_000);
        var split = _model with
        {
            Id = "tiny-split",
            Model = new EmbeddedFile("tiny-00001-of-00002.gguf", one.Length + two.Length, FakeModelFiles.Sha256(one)),
            Parts = [new EmbeddedFile("tiny-00001-of-00002.gguf", one.Length, FakeModelFiles.Sha256(one)), new EmbeddedFile("tiny-00002-of-00002.gguf", two.Length, FakeModelFiles.Sha256(two))],
        };
        var files = new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [split], Runtime);
        Serve(EmbeddedModelCatalog.Url(split, split.Parts[0]).AbsoluteUri, one);
        Serve(EmbeddedModelCatalog.Url(split, split.Parts[1]).AbsoluteUri, two);

        Assert.Equal(3, files.FilesToDownload(split));   // two parts and the projector
        Assert.Equal(Path.Combine(ModelsDir, "tiny-split", "tiny-00001-of-00002.gguf"), files.WeightsPath(split));
        var result = await files.InstallAsync(split, null, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        Assert.Equal(two, File.ReadAllBytes(Path.Combine(ModelsDir, "tiny-split", "tiny-00002-of-00002.gguf")));
        Assert.True(files.State(split).IsInstalled);
        Assert.Equal(0, files.FilesToDownload(split));
        File.Delete(Path.Combine(ModelsDir, "tiny-split", "tiny-00002-of-00002.gguf"));
        Assert.Equal(EmbeddedModelStateKind.Partial, files.State(split).Kind);   // one part alone isn't the model
        Assert.Equal(one.Length + two.Length + _mmproj.Length, EmbeddedModelCatalog.TotalBytes(split));
    }

    [Fact]
    public async Task Install_FetchesTheWeightsThenTheProjector_Checked()
    {
        var labels = new List<string>();

        var result = await _files.InstallAsync(_model, labels.Add, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        Assert.Equal(EmbeddedLlmText.Installed(_model), result.Detail);
        Assert.Equal(_weights, File.ReadAllBytes(Path.Combine(ModelsDir, "tiny-model", "tiny.gguf")));
        Assert.Equal(_mmproj, File.ReadAllBytes(EmbeddedModelCatalog.SharedPath(ModelsDir, _model.Mmproj!)));   // in _shared since 2026-10-06
        Assert.False(File.Exists(Path.Combine(ModelsDir, "tiny-model", "mmproj-tiny.gguf")));
        Assert.True(_files.State(_model).IsInstalled);
        Assert.Contains("verifying Tiny Model…", labels);
        Assert.Contains("verifying Tiny Model vision…", labels);
        Assert.Contains(labels, l => l.StartsWith("downloading Tiny Model (30 KB)…", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Install_AProjectorThatFailsItsChecksum_LeavesTheModelUninstalled()
    {
        var bad = _model with { Mmproj = _model.Mmproj! with { Sha256 = new string('1', 64) } };
        var files = new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [bad], Runtime);

        var result = await files.InstallAsync(bad, null, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(ModelStore.ChecksumError("Tiny Model vision"), result.Detail);
        Assert.Equal(EmbeddedModelStateKind.Partial, files.State(bad).Kind);   // the weights are whole; the projector is not
    }

    [Fact]
    public async Task Runtime_IsInstalledOnce_AndCounted()
    {
        Assert.False(_files.RuntimeInstalled(LlamaBackend.Cuda));
        Assert.Equal(_runtimeZip.Length, _files.RuntimeBytesToDownload(LlamaBackend.Cuda));

        var result = await _files.EnsureRuntimeAsync(LlamaBackend.Cuda, null, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        Assert.True(_files.RuntimeInstalled(LlamaBackend.Cuda));
        Assert.Equal(0, _files.RuntimeBytesToDownload(LlamaBackend.Cuda));
        Assert.Equal(Path.Combine(LlamaDir, LlamaRelease.Tag + "-cuda", "llama-server.exe"), _files.Executable(LlamaBackend.Cuda));
        Assert.Equal("present", (await _files.EnsureRuntimeAsync(LlamaBackend.Cuda, null, CancellationToken.None)).Detail);
    }

    /// <summary>
    /// The runtime behind the per-file gate (2026-12-07, a gap before: an install job and an LLM start could both write its <c>.parts</c> folder): two
    /// fetches at once download it once, the second waiting for the first and finding it present, and <c>/downloads</c> shows one row.
    /// </summary>
    [Fact]
    public async Task Runtime_TwoFetchesAtOnce_DownloadItOnce()
    {
        using var scope = NeonSidekick.Downloads.DownloadRegistry.Use(new NeonSidekick.Downloads.DownloadRegistry());
        var held = new TaskCompletionSource();
        var asked = new TaskCompletionSource();
        int gets = 0;
        var http = new StubHttpMessageHandler();   // its own: the fixture's route for the zip would answer first
        var files = new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(http), [_model], Runtime);
        http.Map("https://example.test/cuda.zip", async (request, ct) =>
        {
            Interlocked.Increment(ref gets);
            asked.TrySetResult();
            await held.Task.WaitAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(_runtimeZip) };
        });

        var first = files.EnsureRuntimeAsync(LlamaBackend.Cuda, null, CancellationToken.None);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var second = files.EnsureRuntimeAsync(LlamaBackend.Cuda, null, CancellationToken.None);
        await Task.Delay(50);
        Assert.False(second.IsCompleted);   // waiting at the gate, not downloading beside it
        held.SetResult();

        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.All(results, r => Assert.True(r.Ok, r.Detail));
        Assert.Equal(1, Volatile.Read(ref gets));
        Assert.Equal("present", results[1].Detail);
        Assert.Single(NeonSidekick.Downloads.DownloadRegistry.Current.Snapshot(), e => e.Kind == NeonSidekick.Downloads.DownloadKind.Runtime);
    }

    [Fact]
    public void Remove_DeletesTheFolder_PartialsAndAll()
    {
        Directory.CreateDirectory(Path.Combine(ModelsDir, "tiny-model"));
        File.WriteAllBytes(ModelStore.PartialPath(_files.WeightsPath(_model)), [1, 2, 3]);

        Assert.Null(_files.Remove(_model));

        Assert.False(Directory.Exists(Path.Combine(ModelsDir, "tiny-model")));
        Assert.Null(_files.Remove(_model));   // nothing there: still fine
    }

    [Fact]
    public void PruneOldRuntimes_DeletesOtherBuilds_AndNothingElse()
    {
        foreach (var name in new[] { "b10000-cuda", "b11000-vulkan", LlamaRelease.Tag + "-cuda", "notes", "bx-cpu" })
        {
            Directory.CreateDirectory(Path.Combine(LlamaDir, name));
        }

        _files.PruneOldRuntimes();

        Assert.Equal([LlamaRelease.Tag + "-cuda", "bx-cpu", "notes"], Directory.EnumerateDirectories(LlamaDir).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    // ── Shared projectors and drafters (2026-10-06) ──────────────────────────

    /// <summary>
    /// Two builds of one repository: their own weights, the same projector and drafter (the catalog's E2B and E4B builds'
    /// shape), and an EmbeddedModels over both.
    /// </summary>
    private (EmbeddedModel A, EmbeddedModel B, EmbeddedModels Files, byte[] Drafter, byte[] WeightsB) TwoBuilds()
    {
        var (a, _, drafter) = WithDrafter();
        byte[] weightsB = FakeModelFiles.GgufBytes(20_000);
        var b = a with { Id = "tiny-model-q8", Quant = "Q8", Model = new EmbeddedFile("tiny-q8.gguf", weightsB.Length, FakeModelFiles.Sha256(weightsB)) };
        Serve(EmbeddedModelCatalog.Url(b, b.Model).AbsoluteUri, weightsB);
        return (a, b, new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [a, b], Runtime), drafter, weightsB);
    }

    private int Fetches(string name) => _http.Requests.Count(r => r.Uri.AbsolutePath.EndsWith("/" + name, StringComparison.Ordinal));

    [Fact]
    public async Task ASecondBuild_DownloadsItsWeightsAlone_TheSharedFilesOnce()
    {
        var (a, b, files, drafter, _) = TwoBuilds();
        Assert.Equal(EmbeddedModelCatalog.TotalBytes(b), files.BytesToDownload(b));

        Assert.True((await files.InstallAsync(a, null, CancellationToken.None)).Ok);
        Assert.Equal(b.Model.Bytes, files.BytesToDownload(b));   // the projector and drafter are already there
        Assert.True((await files.InstallAsync(b, null, CancellationToken.None)).Ok);

        Assert.Equal((1, 1), (Fetches("mmproj-tiny.gguf"), Fetches("mtp-tiny.gguf")));
        Assert.True(files.State(a).IsInstalled && files.State(b).IsInstalled);
        Assert.Equal(files.MmprojPath(a), files.MmprojPath(b));
        Assert.Equal(drafter, File.ReadAllBytes(files.DrafterPath(b)!));
        Assert.Equal(2, Directory.GetFiles(SharedDir).Length);
        Assert.Equal(["tiny-q8.gguf"], Directory.GetFiles(EmbeddedModelCatalog.Folder(ModelsDir, b)).Select(Path.GetFileName));
        Assert.Equal(a.Model.Bytes + b.Model.Bytes + a.Mmproj!.Bytes + a.Drafter!.Bytes, files.InstalledBytes());   // each shared file once
        Assert.Equal(0, files.BytesToDownload(b));
    }

    /// <summary>
    /// Review #23 and #64 (2026-12-08): with <c>Embedded drafter</c> off the size and the file count leave the drafter out, as the install does.
    /// </summary>
    [Fact]
    public void TheSizeAndFileCount_FollowTheDrafterSwitch()
    {
        var (a, _, files, _, _) = TwoBuilds();

        Assert.Equal(EmbeddedModelCatalog.TotalBytes(a), files.BytesToDownload(a, drafter: true));
        Assert.Equal(EmbeddedModelCatalog.TotalBytes(a) - a.Drafter!.Bytes, files.BytesToDownload(a, drafter: false));
        Assert.Equal(3, files.FilesToDownload(a, drafter: true));
        Assert.Equal(2, files.FilesToDownload(a, drafter: false));
    }

    [Fact]
    public async Task Remove_KeepsTheSharedFiles_WhileAnotherBuildHoldsThem()
    {
        var (a, b, files, _, weightsB) = TwoBuilds();
        Assert.True((await files.InstallAsync(a, null, CancellationToken.None)).Ok);
        Directory.CreateDirectory(EmbeddedModelCatalog.Folder(ModelsDir, b));
        File.WriteAllBytes(ModelStore.PartialPath(files.WeightsPath(b)), weightsB[..100]);   // B part-way down still holds them
        Assert.Equal(a.Model.Bytes, files.FreedBytes(a));

        Assert.Null(files.Remove(a));

        Assert.False(Directory.Exists(EmbeddedModelCatalog.Folder(ModelsDir, a)));
        Assert.True(File.Exists(EmbeddedModelCatalog.SharedPath(ModelsDir, a.Mmproj!)));
        Assert.True(File.Exists(EmbeddedModelCatalog.SharedPath(ModelsDir, a.Drafter!)));

        // The last build to go takes them with it.
        Assert.Equal(EmbeddedModelCatalog.TotalBytes(b), files.FreedBytes(b));
        Assert.Null(files.Remove(b));
        Assert.Empty(Directory.GetFiles(SharedDir));
    }

    /// <summary>The copies earlier installs kept in each folder: one moves into _shared, the other goes; both builds stay installed.</summary>
    [Fact]
    public void Merge_FoldsTheOldPerFolderCopies_IntoOne()
    {
        var (a, b, files, drafter, weightsB) = TwoBuilds();
        foreach (var (model, weights) in new[] { (a, _weights), (b, weightsB) })
        {
            string folder = EmbeddedModelCatalog.Folder(ModelsDir, model);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, model.Model.Name), weights);
            File.WriteAllBytes(Path.Combine(folder, model.Mmproj!.Name), _mmproj);
            File.WriteAllBytes(Path.Combine(folder, model.Drafter!.Name), drafter);
        }

        Assert.True(files.State(a).IsInstalled);   // the first read merges

        Assert.True(files.State(b).IsInstalled);
        Assert.Equal(_mmproj, File.ReadAllBytes(EmbeddedModelCatalog.SharedPath(ModelsDir, a.Mmproj!)));
        Assert.Equal(drafter, File.ReadAllBytes(EmbeddedModelCatalog.SharedPath(ModelsDir, a.Drafter!)));
        Assert.Equal(EmbeddedModelCatalog.SharedPath(ModelsDir, a.Mmproj!), files.MmprojPath(b));
        foreach (var model in new[] { a, b })
        {
            Assert.Equal([model.Model.Name], Directory.GetFiles(EmbeddedModelCatalog.Folder(ModelsDir, model)).Select(Path.GetFileName));
        }
    }

    /// <summary>A copy a running server has open is left where it is and read there; a later merge folds it in.</summary>
    [WindowsFact]
    public void Merge_LeavesACopyInUse_ReadWhereItIs_UntilTheNextMerge()
    {
        string folder = EmbeddedModelCatalog.Folder(ModelsDir, _model);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(_files.WeightsPath(_model), _weights);
        string legacy = Path.Combine(folder, _model.Mmproj!.Name);
        File.WriteAllBytes(legacy, _mmproj);

        using (new FileStream(legacy, FileMode.Open, FileAccess.Read, FileShare.Read))   // as llama-server maps it
        {
            Assert.True(_files.State(_model).IsInstalled);
            Assert.Equal(legacy, _files.MmprojPath(_model));
        }

        _files.MergeShared();

        Assert.False(File.Exists(legacy));
        Assert.Equal(EmbeddedModelCatalog.SharedPath(ModelsDir, _model.Mmproj), _files.MmprojPath(_model));
        Assert.True(_files.State(_model).IsInstalled);
    }

    /// <summary>An install while a copy is in use copies it into _shared rather than downloading it again.</summary>
    [Fact]
    public async Task Install_CopiesASharedFileInUse_RatherThanDownloadingIt()
    {
        var (a, b, files, drafter, _) = TwoBuilds();
        string folder = EmbeddedModelCatalog.Folder(ModelsDir, a);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, a.Model.Name), _weights);
        string legacy = Path.Combine(folder, a.Mmproj!.Name);
        File.WriteAllBytes(legacy, _mmproj);
        File.WriteAllBytes(Path.Combine(folder, a.Drafter!.Name), drafter);

        using (new FileStream(legacy, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.True((await files.InstallAsync(b, null, CancellationToken.None)).Ok);
        }

        Assert.Equal((0, 0), (Fetches("mmproj-tiny.gguf"), Fetches("mtp-tiny.gguf")));
        Assert.True(files.State(b).IsInstalled);
        Assert.Equal(_mmproj, File.ReadAllBytes(EmbeddedModelCatalog.SharedPath(ModelsDir, a.Mmproj)));
    }

    /// <summary>A part-way download in a model's folder moves to _shared with it, and the next install resumes it.</summary>
    [Fact]
    public async Task Merge_MovesAPartWayDownload_AndTheInstallResumesIt()
    {
        string folder = EmbeddedModelCatalog.Folder(ModelsDir, _model);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(_files.WeightsPath(_model), _weights);
        File.WriteAllBytes(ModelStore.PartialPath(Path.Combine(folder, _model.Mmproj!.Name)), _mmproj[..4_000]);

        Assert.Equal(EmbeddedModelStateKind.Partial, _files.State(_model).Kind);
        Assert.True(File.Exists(ModelStore.PartialPath(EmbeddedModelCatalog.SharedPath(ModelsDir, _model.Mmproj))));
        Assert.True((await _files.InstallAsync(_model, null, CancellationToken.None)).Ok);

        Assert.Contains(_http.Requests, r => r.Uri.AbsolutePath.EndsWith("/mmproj-tiny.gguf", StringComparison.Ordinal));
        Assert.True(_files.State(_model).IsInstalled);
        Assert.Empty(Directory.GetFiles(folder, "*.partial*"));
    }

    /// <summary>The background install and a start's drafter fetch at once: one download of the shared drafter.</summary>
    [Fact]
    public async Task TwoFetchesOfOneSharedFile_DownloadItOnce()
    {
        byte[] drafter = FakeModelFiles.GgufBytes(6_000);
        byte[] weightsB = FakeModelFiles.GgufBytes(20_000);
        var a = _model with { Drafter = new EmbeddedFile("mtp-slow.gguf", drafter.Length, FakeModelFiles.Sha256(drafter)) };
        var b = a with { Id = "tiny-model-q8", Quant = "Q8", Model = new EmbeddedFile("tiny-q8.gguf", weightsB.Length, FakeModelFiles.Sha256(weightsB)) };
        var release = new TaskCompletionSource();
        _http.Map(EmbeddedModelCatalog.Url(a, a.Drafter!).AbsoluteUri, async (_, _) =>
        {
            await release.Task;
            return StubHttpMessageHandler.Bytes(HttpStatusCode.OK, drafter, "application/octet-stream");
        });
        Serve(EmbeddedModelCatalog.Url(b, b.Model).AbsoluteUri, weightsB);
        var files = new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [a, b], Runtime);
        Directory.CreateDirectory(EmbeddedModelCatalog.Folder(ModelsDir, a));
        File.WriteAllBytes(files.WeightsPath(a), _weights);

        var fetch = files.EnsureDrafterAsync(a, null, CancellationToken.None);
        var install = files.InstallAsync(b, null, CancellationToken.None);
        for (int i = 0; i < 500 && Fetches("mtp-slow.gguf") == 0; i++)
        {
            await Task.Delay(10);
        }

        await Task.Delay(100);   // the install's turn at the drafter, if the gate let it through
        release.SetResult();
        Assert.True((await install).Ok);
        Assert.True((await fetch)!.Value.Ok);

        Assert.Equal(1, Fetches("mtp-slow.gguf"));
        Assert.Equal(drafter, File.ReadAllBytes(files.DrafterPath(a)!));
        Assert.Equal(weightsB, File.ReadAllBytes(files.WeightsPath(b)));
    }

    [Fact]
    public void TheSharedPath_IsDistinctPerFile_AndNoCatalogIdIsTheSharedFolder()
    {
        var one = new EmbeddedFile("mmproj-F16.gguf", 1, new string('a', 64));
        var two = new EmbeddedFile("mmproj-F16.gguf", 1, new string('b', 64));
        Assert.NotEqual(EmbeddedModelCatalog.SharedPath(ModelsDir, one), EmbeddedModelCatalog.SharedPath(ModelsDir, two));
        Assert.Equal(Path.Combine(SharedDir, "aaaaaaaaaaaaaaaa-mmproj-F16.gguf"), EmbeddedModelCatalog.SharedPath(ModelsDir, one));
        Assert.DoesNotContain(EmbeddedModelCatalog.Models, m => string.Equals(m.Id, EmbeddedModelCatalog.SharedFolderName, StringComparison.OrdinalIgnoreCase));

        // The real catalog: the E2B builds share one projector and one drafter.
        var e2b = EmbeddedModelCatalog.Models.Where(m => m.Id.StartsWith("gemma-4-e2b", StringComparison.Ordinal) && m.Repository.StartsWith("unsloth/", StringComparison.Ordinal)).ToList();
        Assert.True(e2b.Count >= 5);
        Assert.Single(e2b.Select(m => EmbeddedModelCatalog.SharedPath(ModelsDir, m.Mmproj!)).Distinct());
    }

    // ── EmbeddedLlmService ─────────────────────────────────────────────────────

    private void InstallByHand()
    {
        Directory.CreateDirectory(Path.Combine(ModelsDir, "tiny-model"));
        Directory.CreateDirectory(SharedDir);
        File.WriteAllBytes(_files.WeightsPath(_model), _weights);
        File.WriteAllBytes(_files.MmprojPath(_model)!, _mmproj);
    }

    private static BackendChoice Cuda(string? _) => new(LlamaBackend.Cuda, "test driver");

    [Fact]
    public async Task Gguf_ReadsTheWeightsLayout_OncePerFile_NullWhenNotInstalled()
    {
        // 2026-12-06 (/server's context cell, the user's ask): from disk, never the network; read again only when the file changes. The whole
        // metadata and tensor table since 2026-12-11 (plan Items #6 and #8), the input layer counted over every part.
        await using var service = new EmbeddedLlmService(_files, new FakeLlamaServerHost(), Cuda);
        Assert.Null(service.Gguf(_model));
        Assert.Null(service.CpuBytes(_model));

        Directory.CreateDirectory(Path.Combine(ModelsDir, "tiny-model"));
        Directory.CreateDirectory(SharedDir);
        byte[] layout = new HfTestData.Gguf().Str("general.architecture", "llama")
            .Tensor("token_embd.weight", 8, 2048, 1000).Tensor("output.weight", 14, 2048, 1000).Tensor("blk.0.attn_q.weight", 12, 2048, 2048).Bytes();
        byte[] weights = [.. layout, .. new byte[_weights.Length - layout.Length]];
        var model = _model with { Model = new EmbeddedFile("tiny.gguf", weights.Length, FakeModelFiles.Sha256(weights)) };
        var files = new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [model], Runtime);
        await using var reading = new EmbeddedLlmService(files, new FakeLlamaServerHost(), Cuda);
        string path = files.WeightsPath(model);
        File.WriteAllBytes(path, weights);
        File.WriteAllBytes(files.MmprojPath(model)!, _mmproj);

        var first = reading.Gguf(model);
        Assert.NotNull(first);
        Assert.Equal("llama", first!.Values["general.architecture"]);
        Assert.True(first.TensorsComplete);
        Assert.Equal(2048L * 1000 / 32 * 34, reading.CpuBytes(model));   // token_embd at Q8_0, its own output.weight beside it

        var stamp = File.GetLastWriteTimeUtc(path);
        File.WriteAllBytes(path, new byte[weights.Length]);      // garbage, the same size and stamp: the cached read
        File.SetLastWriteTimeUtc(path, stamp);
        Assert.Same(first, reading.Gguf(model));
        File.SetLastWriteTimeUtc(path, stamp.AddMinutes(1));      // a new stamp: read again
        Assert.Null(reading.Gguf(model));
    }

    /// <summary>The one installed model of a fresh pair of services over a real tiny GGUF (<see cref="Gguf_ReadsTheWeightsLayout_OncePerFile_NullWhenNotInstalled"/>'s setup); the weights written only with <paramref name="install"/>, the header's <c>context_length</c> only with <paramref name="window"/>.</summary>
    private (EmbeddedModels Files, EmbeddedModel Model, string Path) TinyGguf(bool install, uint? window = null)
    {
        Directory.CreateDirectory(Path.Combine(ModelsDir, "tiny-model"));
        Directory.CreateDirectory(SharedDir);
        var header = new HfTestData.Gguf().Str("general.architecture", "llama");
        if (window is { } tokens)
        {
            header.U32("llama.context_length", tokens);
        }

        byte[] layout = header
            .Tensor("token_embd.weight", 8, 2048, 1000).Tensor("output.weight", 14, 2048, 1000).Tensor("blk.0.attn_q.weight", 12, 2048, 2048).Bytes();
        byte[] weights = [.. layout, .. new byte[_weights.Length - layout.Length]];
        var model = _model with { Model = new EmbeddedFile("tiny.gguf", weights.Length, FakeModelFiles.Sha256(weights)) };
        var files = new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [model], Runtime);
        string path = files.WeightsPath(model);
        if (install)
        {
            File.WriteAllBytes(path, weights);
            File.WriteAllBytes(files.MmprojPath(model)!, _mmproj);
        }

        return (files, model, path);
    }

    [WindowsFact]   // Windows refuses a second open of a file held FileShare.None, which Layout turns into null: the proof that nothing is read then
    public async Task ReadLayoutsAhead_ReadsEachInstalledHeader_SoALaterLookupNeedsNoRead()
    {
        // 2026-12-12 (the user's report: the first /server paused while the fit marks read every model's header on the screen's thread).
        var (files, model, path) = TinyGguf(install: true);
        await using var ahead = new EmbeddedLlmService(files, new FakeLlamaServerHost(), Cuda);
        await using var cold = new EmbeddedLlmService(files, new FakeLlamaServerHost(), Cuda);

        await ahead.ReadLayoutsAheadAsync(CancellationToken.None);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(2048L * 1000 / 32 * 34, ahead.CpuBytes(model));   // from the cache: the file can't be opened now
            Assert.Null(cold.CpuBytes(model));                              // no read ahead, and the file held: nothing
        }
    }

    [WindowsFact]
    public async Task ReadLayoutsAhead_Cancelled_EndsQuietly_AndReadsNothing()
    {
        var (files, model, path) = TinyGguf(install: true);
        await using var service = new EmbeddedLlmService(files, new FakeLlamaServerHost(), Cuda);
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await service.ReadLayoutsAheadAsync(cancel.Token);   // no TaskCanceledException

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(service.CpuBytes(model));
        }
    }

    [Fact]
    public async Task ReadLayoutsAhead_SkipsAModelNotInstalled()
    {
        var (files, model, _) = TinyGguf(install: false);
        await using var service = new EmbeddedLlmService(files, new FakeLlamaServerHost(), Cuda);

        await service.ReadLayoutsAheadAsync(CancellationToken.None);

        Assert.Null(service.CpuBytes(model));
    }

    [Fact]
    public async Task Start_InstallsTheRuntime_AndLaunchesUnderTheSettings()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda);
        var settings = new AppSettingsData { EmbeddedContextSize = 8192, EmbeddedGpuLayers = "40", EmbeddedVramOnly = false };   // a count, which VRAM only would override

        var info = await service.StartAsync(_model, settings, null, CancellationToken.None);

        Assert.Equal("tiny-model", info.ModelId);
        var launch = Assert.Single(host.Launches);
        Assert.Equal(_files.Executable(LlamaBackend.Cuda), launch.Executable);
        Assert.Equal(_files.WeightsPath(_model), launch.ModelPath);
        Assert.Equal(Files.ImageCodecs.Available ? _files.MmprojPath(_model) : null, launch.MmprojPath);   // no projector where pictures cannot be read (2026-10-07)
        Assert.Equal("tiny-model", launch.Alias);
        Assert.Equal(8192, launch.ContextSize);
        Assert.Equal("40", launch.GpuLayers);
        Assert.True(launch.MayFallBack);
        Assert.True(_files.RuntimeInstalled(LlamaBackend.Cuda));

        // The same settings again: the same launch, which the real host reuses.
        await service.StartAsync(_model, settings, null, CancellationToken.None);
        Assert.Equal(host.Launches[0], host.Launches[1]);
    }

    /// <summary>
    /// A set length past the model's own window starts at the window, with one line in the log (2026-12-30, the user's pick); a shorter one, fit's 0
    /// and a header that names no window start as set.
    /// </summary>
    [Theory]
    [InlineData(1_048_576, 262_144u, 262_144)]
    [InlineData(200_000, 262_144u, 200_000)]
    [InlineData(300_000, 1_048_576u, 300_000)]
    [InlineData(0, 262_144u, 0)]
    [InlineData(1_048_576, null, 1_048_576)]
    public async Task Start_HoldsASetContextToTheModelsWindow(int set, uint? window, int expected)
    {
        var (files, model, _) = TinyGguf(install: true, window);
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(files, host, Cuda);
        var settings = new AppSettingsData { EmbeddedContextSize = set };
        var lines = new List<string>();
        void Heard(DiagnosticEvent entry)
        {
            if (entry.Level == DiagnosticLevel.Info && entry.Message.StartsWith("Embedded context length", StringComparison.Ordinal))
            {
                lines.Add(entry.Message);
            }
        }

        DiagnosticLog.Emitted += Heard;
        try
        {
            await service.StartAsync(model, settings, null, CancellationToken.None);
        }
        finally
        {
            DiagnosticLog.Emitted -= Heard;
        }

        Assert.Equal(expected, Assert.Single(host.Launches).ContextSize);
        Assert.Equal(set, settings.EmbeddedContextSize);   // the setting as typed
        string[] logged = expected == set ? [] : ["Embedded context length 1,048,576 is past Tiny Model's own window; starting with 262,144 tokens."];
        Assert.Equal(logged, lines);
    }

    [Fact]
    public async Task Start_WithAnUnreadableHeader_PassesTheSetContextAsTyped()
    {
        InstallByHand();   // the magic bytes and nothing a header reader can use
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda);
        Assert.Null(service.Gguf(_model));

        await service.StartAsync(_model, new AppSettingsData { EmbeddedContextSize = 1_048_576 }, null, CancellationToken.None);

        Assert.Equal(1_048_576, Assert.Single(host.Launches).ContextSize);
    }

    [Fact]
    public async Task Start_WithVisionOff_LeavesTheProjectorOut()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda);

        var info = await service.StartAsync(_model, new AppSettingsData { EmbeddedVision = false }, null, CancellationToken.None);

        Assert.Null(host.Launches[0].MmprojPath);
        Assert.False(info.Vision);
    }

    [Fact]
    public async Task TheBeforeLoadHook_ReachesTheHost_SoAReloadForAChangedLaunchClearsToo()
    {
        // 2026-10-26 (the review's R43): the session's Docker clear runs where llama-server really loads, a changed launch of the same model too.
        InstallByHand();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda);
        int cleared = 0;
        Task Clear(CancellationToken _)
        {
            cleared++;
            return Task.CompletedTask;
        }

        var settings = new AppSettingsData { EmbeddedContextSize = 8192 };
        await service.StartAsync(_model, settings, null, CancellationToken.None, Clear);
        await service.StartAsync(_model, settings, null, CancellationToken.None, Clear);   // the launch running: kept
        Assert.Equal(1, cleared);

        await service.StartAsync(_model, new AppSettingsData { EmbeddedContextSize = 4096 }, null, CancellationToken.None, Clear);
        Assert.Equal(2, cleared);
        Assert.Equal(2, host.BeforeLoads);
    }

    [Fact]
    public async Task StartExtra_RunsOnAHostOfItsOwn_UnderTheBotsSettings_TheMainUntouched()
    {
        // A multi-server botchat's extra (later on 2026-09-29): its own host, the bot's profile's launch, reused while it runs.
        InstallByHand();
        var main = new FakeLlamaServerHost();
        var hosts = new List<FakeLlamaServerHost>();
        await using var service = new EmbeddedLlmService(_files, main, Cuda, () => 8L << 30, () =>
        {
            var host = new FakeLlamaServerHost { Port = 59990 - hosts.Count };
            hosts.Add(host);
            return host;
        });
        await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);

        var extra = await service.StartExtraAsync(_model, new AppSettingsData { EmbeddedContextSize = 4096, EmbeddedVramBudget = 90 }, ExtraOwner.BotChat, null, CancellationToken.None);
        var again = await service.StartExtraAsync(_model, new AppSettingsData { EmbeddedContextSize = 8192 }, ExtraOwner.BotChat, null, CancellationToken.None);

        var host = Assert.Single(hosts);
        Assert.Equal(59990, extra.Port);
        Assert.Same(extra, again);   // the running extra, whatever the second bot's settings
        var launch = Assert.Single(host.Launches);
        Assert.Equal(4096, launch.ContextSize);
        Assert.Equal(819, launch.FitTargetMiB);   // the bot's own VRAM budget
        Assert.Equal(0, main.Stops);
        Assert.Equal("tiny-model", Assert.Single(service.Extras).ModelId);
        Assert.NotNull(service.Running);

        // Stopping the extras leaves the main server; a model's removal stops an extra that has it loaded.
        Assert.Equal("tiny-model", Assert.Single(service.StopExtras()).ModelId);
        Assert.Empty(service.Extras);
        Assert.Empty(service.StopExtras());
        Assert.NotNull(service.Running);
        await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.BotChat, null, CancellationToken.None);
        Assert.Single(hosts);   // the stopped host is started again, not a new one
        service.Remove(_model);
        Assert.Empty(service.Extras);
        await service.DisposeAsync();
        Assert.True(host.Disposed);
    }

    [Fact]
    public async Task StopExtras_ForAnOwner_StopsOnlyWhatNoOtherOwnerHolds()
    {
        // 2026-10-16 (the user's call): a botchat's end stopped an advisor's extra too. Now each owner lets go of its own hold.
        InstallByHand();
        var hosts = new List<FakeLlamaServerHost>();
        await using var service = new EmbeddedLlmService(_files, new FakeLlamaServerHost(), Cuda, () => 8L << 30, () =>
        {
            var host = new FakeLlamaServerHost { Port = 59990 - hosts.Count };
            hosts.Add(host);
            return host;
        });

        await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.Advisor, null, CancellationToken.None);
        Assert.Empty(service.StopExtras(ExtraOwner.BotChat));   // the bots never held it
        Assert.Single(service.ExtrasOf(ExtraOwner.Advisor));
        Assert.Empty(service.ExtrasOf(ExtraOwner.BotChat));

        await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.BotChat, null, CancellationToken.None);   // a bot on the same model shares it
        Assert.Single(hosts);
        Assert.Single(service.ExtrasOf(ExtraOwner.BotChat));
        Assert.Empty(service.StopExtras(ExtraOwner.BotChat));   // the advisor still holds it
        Assert.Single(service.Extras);
        Assert.Empty(service.ExtrasOf(ExtraOwner.BotChat));

        Assert.Equal("tiny-model", Assert.Single(service.StopExtras(ExtraOwner.Advisor)).ModelId);   // the last hold gone: it stops
        Assert.Empty(service.Extras);

        // A start after a stop holds it for the new owner alone; the plain StopExtras (the switch off) stops it whoever holds it.
        await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.BotChat, null, CancellationToken.None);
        Assert.Empty(service.ExtrasOf(ExtraOwner.Advisor));
        await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.Advisor, null, CancellationToken.None);
        Assert.Single(service.StopExtras());
        Assert.Empty(service.Extras);
    }

    /// <summary>
    /// The idle stop off the screen (2026-12-07, review #61): a stop held open doesn't hold up <c>StopExtra</c>'s return; a start of the same
    /// model meanwhile waits for it and then starts afresh, never on the dying server; a dispose meanwhile ends after the stop, before the host goes.
    /// </summary>
    [Fact]
    public async Task StopExtra_StopsOnThePool_AStartWaitsForIt_AndADisposeToo()
    {
        InstallByHand();
        var hosts = new List<FakeLlamaServerHost>();
        var service = new EmbeddedLlmService(_files, new FakeLlamaServerHost(), Cuda, () => 8L << 30, () =>
        {
            var host = new FakeLlamaServerHost { Port = 59990 - hosts.Count };
            hosts.Add(host);
            return host;
        });

        var first = await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.Advisor, null, CancellationToken.None);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        hosts[0].StopGate = () => held.Task;
        var (stopped, busy) = service.StopExtra("tiny-model", first.BaseUrl);   // returns though the stop is held
        Assert.Equal("tiny-model", stopped!.ModelId);
        Assert.False(busy);
        Assert.Empty(service.Extras);
        Assert.Equal((null, false), service.StopExtra("tiny-model", first.BaseUrl));   // already stopping: not stopped twice
        Assert.Equal(0, hosts[0].Stops);

        var starting = service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.BotChat, null, CancellationToken.None);
        await Task.Delay(50);
        Assert.False(starting.IsCompleted);   // waits for the stop
        Assert.Single(hosts[0].Launches);
        held.SetResult();
        var again = await starting;
        Assert.Equal(1, hosts[0].Stops);
        Assert.Equal(2, hosts[0].Launches.Count);   // a fresh start, not the dying server handed back
        Assert.Single(service.ExtrasOf(ExtraOwner.BotChat));

        // A dispose during a held stop waits for it; the host's stop lands before its dispose.
        var heldAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        hosts[0].StopGate = () => heldAgain.Task;
        Assert.NotNull(service.StopExtra("tiny-model", again.BaseUrl).Stopped);
        var disposing = service.DisposeAsync().AsTask();
        await Task.Delay(50);
        Assert.False(disposing.IsCompleted);
        Assert.False(hosts[0].Disposed);
        heldAgain.SetResult();
        await disposing;
        Assert.True(hosts[0].Disposed);
        Assert.True(hosts[0].StoppedBeforeDispose);
        Assert.Equal(2, hosts[0].StopsAtDispose);   // the held stop landed before the dispose, not after it
    }

    /// <summary>
    /// One extra stopped by its model (2026-12-05, the extras' idle unload): every owner's hold dropped; not running → nothing; a start holding the
    /// extras' gate → busy at once, never a wait (the screen's idle line calls it).
    /// </summary>
    [Fact]
    public async Task StopExtra_StopsThatModelsExtra_WhoeverHoldsIt_AndNeverWaitsOnAStart()
    {
        InstallByHand();
        var gate = new TaskCompletionSource();
        var hosts = new List<FakeLlamaServerHost>();
        await using var service = new EmbeddedLlmService(_files, new FakeLlamaServerHost(), Cuda, () => 8L << 30, () =>
        {
            var host = new FakeLlamaServerHost { Port = 59990 - hosts.Count };
            hosts.Add(host);
            return host;
        });

        Assert.Equal((null, false), service.StopExtra("tiny-model", new Uri("http://127.0.0.1:1/v1")));   // never started
        var first = await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.Advisor, null, CancellationToken.None);
        await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.BotChat, null, CancellationToken.None);
        Assert.Equal((null, false), service.StopExtra("tiny-model", new Uri("http://127.0.0.1:1/v1")));   // another address: not this server (review #4)
        Assert.Equal(2, service.ExtrasOf(ExtraOwner.Advisor).Count + service.ExtrasOf(ExtraOwner.BotChat).Count);   // its owners kept
        var (stopped, busy) = service.StopExtra("TINY-MODEL", first.BaseUrl);
        Assert.Equal("tiny-model", stopped!.ModelId);
        Assert.False(busy);
        Assert.Empty(service.Extras);   // at once, though the stop runs on the pool (review #61)
        await service.ExtrasStopped();
        Assert.Equal(1, hosts[0].Stops);
        Assert.Equal((null, false), service.StopExtra("tiny-model", first.BaseUrl));   // already stopped

        // A start held open on its host: the stop answers busy at once, and works once the start is done.
        hosts[0].StartGate = _ => gate.Task;
        var starting = service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.Advisor, null, CancellationToken.None);
        Assert.Equal((null, true), service.StopExtra("tiny-model", first.BaseUrl));
        gate.SetResult();
        var again = await starting;
        Assert.Empty(service.ExtrasOf(ExtraOwner.BotChat));   // the start before held it for the advisor alone
        Assert.NotNull(service.StopExtra("tiny-model", again.BaseUrl).Stopped);
    }

    [Fact]
    public async Task StartExtra_OfAModelNotInstalled_Throws_AndMakesNoHost()
    {
        int made = 0;
        await using var service = new EmbeddedLlmService(_files, new FakeLlamaServerHost(), Cuda, () => null, () =>
        {
            made++;
            return new FakeLlamaServerHost();
        });

        await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.BotChat, null, CancellationToken.None));
        Assert.Equal(0, made);
    }

    [Fact]
    public async Task Start_WithAVramBudget_LeavesTheRestFree_OnAGpuBackendOnly()
    {
        // Later on 2026-09-29 (the user's ask): 90 % of an 8 GiB card leaves 819 MiB to --fit-target.
        InstallByHand();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => 8L << 30);

        await service.StartAsync(_model, new AppSettingsData { EmbeddedVramBudget = 90 }, null, CancellationToken.None);
        await service.StartAsync(_model, new AppSettingsData { EmbeddedVramBudget = 95 }, null, CancellationToken.None);
        await service.StartAsync(_model, new AppSettingsData { EmbeddedVramBudget = EmbeddedVramBudget.Off }, null, CancellationToken.None);
        await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);   // fit, the default since 2026-12-11: no memory bound, so 95 % (91 % from 2026-12-02, 737 MiB)
        Assert.Equal(new int?[] { 819, 410, null, 410 }, host.Launches.Select(l => l.FitTargetMiB));
        Assert.NotEqual(host.Launches[0], host.Launches[1]);   // a budget change restarts the server

        // No GPU memory read: llama.cpp's own margin. The CPU backend: no fit target at all.
        var unread = new FakeLlamaServerHost();
        await using (var blind = new EmbeddedLlmService(_files, unread, Cuda, () => null))
        {
            await blind.StartAsync(_model, new AppSettingsData { EmbeddedVramBudget = 90 }, null, CancellationToken.None);
        }

        var cpu = new FakeLlamaServerHost();
        await using (var onCpu = new EmbeddedLlmService(_files, cpu, _ => new BackendChoice(LlamaBackend.Cpu, "test"), () => 8L << 30))
        {
            await onCpu.StartAsync(_model, new AppSettingsData { EmbeddedVramBudget = 90, EmbeddedVramOnly = false }, null, CancellationToken.None);   // VRAM only refuses the CPU
        }

        Assert.Null(unread.Launches.Single().FitTargetMiB);
        Assert.Null(cpu.Launches.Single().FitTargetMiB);
    }

    // ── The spill's advice and Embedded VRAM budget fit (2026-12-11, plan Items #2 and #3) ─────

    /// <summary>The user's RTX 5090: 32,187 MiB, a point 321.87 MiB.</summary>
    private const long Gpu5090 = 32_187L << 20;

    /// <summary>The host's spill refusal, as <c>CheckVramAsync</c> throws it, with <paramref name="sharedMiB"/> beyond the buffers.</summary>
    private static EmbeddedLlmException Spilled(long sharedMiB, int layersOnCpu = 0)
    {
        var spill = new VramSpill(layersOnCpu, 41, sharedMiB);
        return new EmbeddedLlmException(EmbeddedLlmText.StartFailed(EmbeddedLlmText.VramSpilled(spill)), vramOnlyRefused: true) { Spill = spill };
    }

    /// <summary>A launch's percent, read back from its fit target on the 5090.</summary>
    private static int PercentOf(LlamaLaunch launch) =>
        Enumerable.Range(EmbeddedVramBudget.Min, EmbeddedVramBudget.Max - EmbeddedVramBudget.Min + 1).Single(p => EmbeddedVramBudget.FitTargetMiB(Gpu5090, p) == launch.FitTargetMiB);

    [Fact]
    public async Task ASpill_UnderANumberedBudget_NamesThePercentThatCoversIt()
    {
        // The user's log (neon-neon-20261211-095047): 288 MiB at 95 % with the context at fit → 94; a set context gets no budget clause.
        InstallByHand();
        var host = new FakeLlamaServerHost { Fail = _ => Spilled(288) };
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => Gpu5090);

        var atFit = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramBudget = 95, EmbeddedVramOnly = true }, null, CancellationToken.None));
        Assert.Contains("lower Embedded VRAM budget to 94 % (it's 95 %), close what else", atFit.Message);
        Assert.True(atFit.VramOnlyRefused);
        Assert.Single(host.Launches);   // a number never retries

        var set = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramBudget = 95, EmbeddedVramOnly = true, EmbeddedContextSize = 16_384 }, null, CancellationToken.None));
        Assert.Contains("lower Embedded context length or set it to 0 (fit), close what else", set.Message);
        Assert.DoesNotContain("Embedded VRAM budget to", set.Message);

        var off = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramBudget = EmbeddedVramBudget.Off, EmbeddedVramOnly = true }, null, CancellationToken.None));
        Assert.Contains("set Embedded VRAM budget to 95 %, close what else", off.Message);
    }

    [Fact]
    public async Task Fit_AfterASpill_StartsAgainLower_SavesIt_AndGoesStraightThereNextTime()
    {
        InstallByHand();
        string profile = Path.Combine(_home, "profiles", "neon");
        var host = new FakeLlamaServerHost { Fail = launch => PercentOf(launch) > 94 ? Spilled(288) : null };
        var phases = new List<string>();
        await using (var service = new EmbeddedLlmService(_files, host, Cuda, () => Gpu5090) { FitMemory = EmbeddedFitMemory.Load(profile) })
        {
            var info = await service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, phases.Add, CancellationToken.None);
            Assert.Equal([95, 94], host.Launches.Select(PercentOf));
            Assert.Equal(EmbeddedLlmText.FitRetried(288, 95, 94), info.FitNote);
            Assert.Contains(EmbeddedLlmText.FitRetryLabel(94), phases);
        }

        // A new run (the memory read from the file): straight to 94, no note.
        var again = new FakeLlamaServerHost { Fail = launch => PercentOf(launch) > 94 ? Spilled(288) : null };
        await using (var service = new EmbeddedLlmService(_files, again, Cuda, () => Gpu5090) { FitMemory = EmbeddedFitMemory.Load(profile) })
        {
            var info = await service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, null, CancellationToken.None);
            Assert.Equal([94], again.Launches.Select(PercentOf));
            Assert.Null(info.FitNote);
        }

        // A bare service (no memory) starts at 95 and saves nothing.
        var bare = new FakeLlamaServerHost();
        await using (var service = new EmbeddedLlmService(_files, bare, Cuda, () => Gpu5090))
        {
            await service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, null, CancellationToken.None);
            Assert.Equal([95], bare.Launches.Select(PercentOf));
        }
    }

    [Fact]
    public async Task Fit_RetriesAtMostTwice_AndNeverUnderItsFloor()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost { Fail = _ => Spilled(288) };
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => Gpu5090) { FitMemory = EmbeddedFitMemory.Load(Path.Combine(_home, "p")) };

        // Every try spills: 95, 94, 93, then the refusal with the tried range.
        var refused = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, null, CancellationToken.None));
        Assert.Equal([95, 94, 93], host.Launches.Select(PercentOf));
        Assert.Contains("Embedded VRAM budget fit tried 95 % to 93 %: set Embedded VRAM budget to 92 %, close what else", refused.Message);

        // A spill past 1 GiB: 95 − 5 = 90 is under the 5090's floor of 92, so the refusal at once, naming 90.
        host.Launches.Clear();
        host.Fail = _ => Spilled(1500);
        var big = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, null, CancellationToken.None));
        Assert.Single(host.Launches);
        Assert.Contains("Embedded VRAM budget fit tried 95 %: set Embedded VRAM budget to 90 %, close what else", big.Message);
    }

    [Fact]
    public async Task Fit_NeverRetries_ASetContext_ALayerSpill_OutOfMemory_OrACancel()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost { Fail = _ => Spilled(288) };
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => Gpu5090);

        await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true, EmbeddedContextSize = 16_384 }, null, CancellationToken.None));
        Assert.Single(host.Launches);

        host.Launches.Clear();
        host.Fail = _ => Spilled(0, layersOnCpu: 3);
        var layers = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, null, CancellationToken.None));
        Assert.Single(host.Launches);
        Assert.Contains(EmbeddedLlmText.VramSpilled(new VramSpill(3, 41, 0)), layers.Message);   // the old advice

        host.Launches.Clear();
        host.Fail = _ => new EmbeddedLlmException(EmbeddedLlmText.StartFailed(EmbeddedLlmText.VramDidNotFit), vramOnlyRefused: true);
        await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, null, CancellationToken.None));
        Assert.Single(host.Launches);

        host.Launches.Clear();
        using var cancel = new CancellationTokenSource();
        host.Fail = _ =>
        {
            cancel.Cancel();
            return Spilled(288);
        };
        await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, null, cancel.Token));
        Assert.Single(host.Launches);
    }

    /// <summary>The service's own /props read after a clean start (2026-12-11, plan Item #7): saved under the setup; none read, none saved.</summary>
    [Fact]
    public async Task ACleanStart_SavesItsContext_ForItsSetup()
    {
        InstallByHand();
        string profile = Path.Combine(_home, "profiles", "ctx");
        var memory = EmbeddedFitMemory.Load(profile);
        long? answer = 381_440;
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => Gpu5090, readProps: (_, _) => Task.FromResult(answer is { } n ? new EmbeddedPropsFacts(n, null) : null)) { FitMemory = memory };

        var settings = new AppSettingsData { EmbeddedVramOnly = true, EmbeddedVramBudget = 97 };
        await service.StartAsync(_model, settings, null, CancellationToken.None);
        var setup = EmbeddedFitSetup.Of(_model, settings, LlamaBackend.Cuda, Gpu5090);
        Assert.Equal(381_440, memory.Context(setup, 97, 97)?.Context);
        Assert.Null(memory.Context(setup, 95, 95));   // another budget, another setup
        Assert.Equal(381_440, EmbeddedFitMemory.Load(profile).Context(setup, 97, 97)?.Context);   // on disk

        answer = null;
        var other = new AppSettingsData { EmbeddedVramOnly = true, EmbeddedVramBudget = 96 };
        await service.StartAsync(_model, other, null, CancellationToken.None);
        Assert.Null(memory.Context(EmbeddedFitSetup.Of(_model, other, LlamaBackend.Cuda, Gpu5090), 96, 96));

        // A failed start saves nothing; the removal drops the model's entries.
        host.Fail = _ => Spilled(288);
        answer = 200_000;
        var failed = new AppSettingsData { EmbeddedVramOnly = true, EmbeddedVramBudget = 90 };
        await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, failed, null, CancellationToken.None));
        Assert.Null(memory.Context(EmbeddedFitSetup.Of(_model, failed, LlamaBackend.Cuda, Gpu5090), 90, 90));
        Assert.Null(service.Remove(_model));
        Assert.Null(memory.Context(setup, 97, 97));
    }

    /// <summary>The same read's reasoning levels (2026-12-25): saved with no fit memory at all, by a clean start alone, and gone with the model.</summary>
    [Fact]
    public async Task ACleanStart_LearnsTheModelsReasoningLevels_AndARemovalForgetsThem()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => Gpu5090,
            readProps: (_, _) => Task.FromResult<EmbeddedPropsFacts?>(new(null, new NeonSidekick.Llm.TemplateEfforts(["low", "high"], [], NeonSidekick.Llm.TemplateThinking.Switch))));
        host.Fail = _ => new EmbeddedLlmException("no");
        await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None));
        Assert.False(service.ReasoningLevels!.Loaded(_model));

        host.Fail = null;
        await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);
        Assert.Equal("none, low or high", service.ReasoningLevels.Get(_model)!.Choices()!.Words);
        Assert.True(new EmbeddedReasoningLevels(_files.ModelsDirectory).Loaded(_model));   // on disk

        service.Stop();
        Assert.Null(service.Remove(_model));
        Assert.False(service.ReasoningLevels.Loaded(_model));
    }

    /// <summary>A cancel during the /props read (2026-12-12 review #14): the running server is still handed back, its context unsaved.</summary>
    [Fact]
    public async Task ACancelDuringTheContextRead_StillHandsBackTheRunningServer()
    {
        InstallByHand();
        var memory = EmbeddedFitMemory.Load(Path.Combine(_home, "profiles", "ctx-cancel"));
        using var cancel = new CancellationTokenSource();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => Gpu5090, readProps: (_, token) =>
        {
            cancel.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult<EmbeddedPropsFacts?>(new(381_440, null));
        }) { FitMemory = memory };

        var settings = new AppSettingsData { EmbeddedVramOnly = true, EmbeddedVramBudget = 97 };
        var info = await service.StartAsync(_model, settings, null, cancel.Token);
        Assert.NotNull(info);
        Assert.Null(memory.Context(EmbeddedFitSetup.Of(_model, settings, LlamaBackend.Cuda, Gpu5090), 97, 97));
    }

    // ── MTP (2026-09-29) ─────────────────────────────────────────────────────

    private (EmbeddedModel Model, EmbeddedModels Files, byte[] Drafter) WithDrafter()
    {
        byte[] drafter = FakeModelFiles.GgufBytes(5_000);
        var model = _model with { Drafter = new EmbeddedFile("mtp-tiny.gguf", drafter.Length, FakeModelFiles.Sha256(drafter)) };
        Serve(EmbeddedModelCatalog.Url(model, model.Drafter!).AbsoluteUri, drafter);
        return (model, new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [model], Runtime), drafter);
    }

    [Fact]
    public async Task Install_FetchesTheDrafterLast_ButStateNeverWaitsForIt()
    {
        var (model, files, drafter) = WithDrafter();
        var labels = new List<string>();

        var result = await files.InstallAsync(model, labels.Add, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        Assert.Equal(drafter, File.ReadAllBytes(files.DrafterPath(model)!));
        Assert.Contains("verifying Tiny Model MTP…", labels);

        // A model installed before its drafter joined the catalog is still installed: the start fetches it.
        File.Delete(files.DrafterPath(model)!);
        Assert.True(files.State(model).IsInstalled);
        Assert.Null(files.DrafterPath(_model));
    }

    [Fact]
    public async Task Install_WithEmbeddedDrafterOff_LeavesTheDrafterOut_TheModelStillInstalled()
    {
        // Embedded drafter (2026-09-29, the user's ask): off, an install fetches the weights and the projector only.
        var (model, files, _) = WithDrafter();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(files, host, Cuda);

        var result = await service.InstallAsync(model, new AppSettingsData { EmbeddedDrafter = false }, null, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        Assert.True(files.State(model).IsInstalled);
        Assert.False(File.Exists(files.DrafterPath(model)!));
    }

    [Fact]
    public async Task Start_WithMtpOn_FetchesAMissingDrafter_AndDraftsWithIt()
    {
        var (model, files, drafter) = WithDrafter();
        Directory.CreateDirectory(EmbeddedModelCatalog.Folder(ModelsDir, model));
        Directory.CreateDirectory(SharedDir);
        File.WriteAllBytes(files.WeightsPath(model), _weights);
        File.WriteAllBytes(files.MmprojPath(model)!, _mmproj);
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(files, host, Cuda);

        await service.StartAsync(model, new AppSettingsData(), null, CancellationToken.None);

        Assert.Equal(drafter, File.ReadAllBytes(files.DrafterPath(model)!));
        Assert.Equal((files.DrafterPath(model), true), (host.Launches[0].DrafterPath, host.Launches[0].Mtp));

        // Embedded drafter off: neither, so the launch differs and the real host restarts the server.
        await service.StartAsync(model, new AppSettingsData { EmbeddedDrafter = false }, null, CancellationToken.None);
        Assert.Equal((null, false), (host.Launches[1].DrafterPath, host.Launches[1].Mtp));
    }

    [Fact]
    public async Task Start_WithADrafterThatWillNotDownload_RunsWithoutMtp()
    {
        var (model, files, _) = WithDrafter();
        var broken = model with { Drafter = model.Drafter! with { Sha256 = new string('2', 64) } };
        files = new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [broken], Runtime);
        Directory.CreateDirectory(EmbeddedModelCatalog.Folder(ModelsDir, broken));
        Directory.CreateDirectory(SharedDir);
        File.WriteAllBytes(files.WeightsPath(broken), _weights);
        File.WriteAllBytes(files.MmprojPath(broken)!, _mmproj);
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(files, host, Cuda);
        var warnings = new List<string>();
        void Heard(DiagnosticEvent entry)
        {
            if (entry.Level == DiagnosticLevel.Warning)
            {
                warnings.Add(entry.Message);
            }
        }

        DiagnosticLog.Emitted += Heard;
        try
        {
            await service.StartAsync(broken, new AppSettingsData(), null, CancellationToken.None);
        }
        finally
        {
            DiagnosticLog.Emitted -= Heard;
        }

        Assert.Equal((null, false), (host.Launches[0].DrafterPath, host.Launches[0].Mtp));
        Assert.Contains(warnings, w => w.StartsWith("Tiny Model's MTP drafter could not be downloaded", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Start_OfAModelWithAHead_DraftsWithNoFile()
    {
        InstallByHand();
        var headed = _model with { MtpHead = true };
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [headed], Runtime), host, Cuda);

        await service.StartAsync(headed, new AppSettingsData(), null, CancellationToken.None);
        await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);

        Assert.Equal((null, true), (host.Launches[0].DrafterPath, host.Launches[0].Mtp));
        Assert.Equal((null, false), (host.Launches[1].DrafterPath, host.Launches[1].Mtp));   // no MTP at all: nothing
    }

    [Fact]
    public async Task Start_OfAModelNotInstalled_IsRefused()
    {
        await using var service = new EmbeddedLlmService(_files, new FakeLlamaServerHost(), Cuda);

        var ex = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None));

        Assert.Equal(EmbeddedLlmText.NotInstalled(_model), ex.Message);
    }

    // The Visual C++ runtime (2026-11-04): only vcruntime140.dll, the one DLL the server's exe imports, refuses.

    [Fact]
    public async Task Install_WithVcRuntime140Missing_Refuses_AndDownloadsNothing()
    {
        await using var service = new EmbeddedLlmService(_files, new FakeLlamaServerHost(), Cuda, vcLoads: _ => false);

        var result = await service.InstallAsync(_model, new AppSettingsData(), null, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(EmbeddedLlmText.InstallFailed(_model, App.VcRuntimeText.Missing(App.VcRuntime.MainLibrary)), result.Detail);
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Start_WithVcRuntime140Missing_Refuses_DownloadsNothing_AndTriesNoOtherBuild()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda, vcLoads: _ => false);

        var refused = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None));

        Assert.Equal(EmbeddedLlmText.StartFailed(App.VcRuntimeText.Missing(App.VcRuntime.MainLibrary)), refused.Message);
        Assert.True(refused.RuntimeMissing);
        Assert.Empty(host.Launches);
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Start_WithOnlyAnotherVcDllMissing_GoesOn()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda, vcLoads: library => library == App.VcRuntime.MainLibrary);

        var info = await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);

        Assert.Equal("tiny-model", info.ModelId);
        Assert.Single(host.Launches);
    }

    [Fact]
    public async Task AutoCuda_ThatFailsToStart_FallsBackToVulkan_AndRemembers()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost { Fail = l => l.Backend == LlamaBackend.Cuda ? new EmbeddedLlmException("no CUDA device") : null };
        // A GPU of its own (8 GiB), not the machine's: Embedded VRAM only is on by default, and on Vulkan it refuses a GPU
        // with little or no dedicated memory, which is what a CI runner's probe reads (the v0.4.0 release run, 2026-10-02).
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => 8L << 30);

        var info = await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);

        Assert.Equal(LlamaBackend.Vulkan, info.Backend);
        Assert.Equal([LlamaBackend.Cuda, LlamaBackend.Vulkan], host.Launches.Select(l => l.Backend));
        Assert.True(_files.RuntimeInstalled(LlamaBackend.Vulkan));
        Assert.Equal(new BackendChoice(LlamaBackend.Vulkan, "CUDA failed to start earlier"), service.Backend(new AppSettingsData()));

        await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);
        Assert.Equal(LlamaBackend.Vulkan, host.Launches[^1].Backend);   // straight to Vulkan now
        Assert.Equal(3, host.Launches.Count);
    }

    [Fact]
    public async Task AutoCuda_AModelItCantRead_TriesNoVulkan_AndKeepsCuda()
    {
        // The file is the cause, not the backend (2026-12-10, the user's Qwen4 on b12262): no Vulkan try, and the next start still asks for CUDA.
        InstallByHand();
        var host = new FakeLlamaServerHost { Fail = l => l.Backend == LlamaBackend.Cuda ? new EmbeddedLlmException("can't load", modelUnreadable: true) : null };
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => 8L << 30);

        var failed = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None));

        Assert.True(failed.ModelUnreadable);
        Assert.Equal([LlamaBackend.Cuda], host.Launches.Select(l => l.Backend));
        Assert.Equal(LlamaBackend.Cuda, service.Backend(new AppSettingsData()).Backend);
        host.Fail = null;
        Assert.Equal(LlamaBackend.Cuda, (await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None)).Backend);
    }

    [Fact]
    public async Task AMissingVisualCppDll_FallsBack_ButDoesntStickForTheSession()
    {
        // It says nothing of CUDA, so installing the runtime mid-session brings it back (2026-11-04, review P10-5).
        InstallByHand();
        var host = new FakeLlamaServerHost { Fail = l => l.Backend == LlamaBackend.Cuda ? new EmbeddedLlmException("no Visual C++", visualCppMissing: true) : null };
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => 8L << 30);

        Assert.Equal(LlamaBackend.Vulkan, (await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None)).Backend);

        Assert.Equal(LlamaBackend.Cuda, service.Backend(new AppSettingsData()).Backend);
    }

    [Theory]
    [InlineData("cudaMalloc failed: out of memory")]
    [InlineData("ggml_backend_cuda_buffer_type_alloc_buffer: Failed to allocate CUDA0 buffer of size 4096")]
    public async Task ACudaStartOutOfMemory_FallsBackOnce_AndTheNextStartAsksForCudaAgain(string error)
    {
        // 2026-11-11 (the review of the one-local-model change): with Model › One local model off another model may hold the GPU this time
        // only; CUDA isn't broken, so it isn't latched off for the run.
        InstallByHand();
        var host = new FakeLlamaServerHost { Fail = l => l.Backend == LlamaBackend.Cuda ? new EmbeddedLlmException(error) : null };
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => 8L << 30);

        Assert.Equal(LlamaBackend.Vulkan, (await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None)).Backend);
        Assert.Equal(LlamaBackend.Cuda, service.Backend(new AppSettingsData()).Backend);

        await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);
        Assert.Equal([LlamaBackend.Cuda, LlamaBackend.Vulkan, LlamaBackend.Cuda, LlamaBackend.Vulkan], host.Launches.Select(l => l.Backend));
    }

    /// <summary>
    /// The kill switch (Ctrl+Alt+X, 2026-10-01, the user's ask) during a load: the start's model unloaded without waiting for
    /// it, the start failing as the kill's — no Vulkan fallback, CUDA not marked failed — and nothing left to kill after.
    /// </summary>
    [Fact]
    public async Task Kill_DuringALoad_EndsTheStartAsTheKills_WithoutAFallback()
    {
        InstallByHand();
        var release = new TaskCompletionSource();
        var host = new FakeLlamaServerHost { StartGate = _ => release.Task };
        await using var service = new EmbeddedLlmService(_files, host, Cuda, () => 8L << 30);

        var start = service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);
        for (int i = 0; i < 500 && host.Launches.Count == 0; i++)
        {
            await Task.Delay(10);
        }

        Assert.True(service.Starting);
        Assert.Equal(["tiny-model"], service.Kill());
        release.SetResult();

        var ex = await Assert.ThrowsAsync<EmbeddedLlmException>(() => start);
        Assert.True(ex.Killed);
        Assert.Equal(EmbeddedLlmText.KilledStart(_model), ex.Message);
        Assert.Equal(LlamaBackend.Cuda, Assert.Single(host.Launches).Backend);   // no Vulkan after it
        Assert.Equal(new BackendChoice(LlamaBackend.Cuda, "test driver"), service.Backend(new AppSettingsData()));
        Assert.False(service.Starting);
        Assert.Empty(service.Kill());
    }

    /// <summary>The kill switch with servers up (2026-10-01): the main one and a botchat's extra, both killed; the extra's host is kept for a later chat.</summary>
    [Fact]
    public async Task Kill_StopsTheMainServerAndTheExtras()
    {
        InstallByHand();
        var main = new FakeLlamaServerHost();
        var hosts = new List<FakeLlamaServerHost>();
        await using var service = new EmbeddedLlmService(_files, main, Cuda, () => 8L << 30, () =>
        {
            var host = new FakeLlamaServerHost { Port = 59990 - hosts.Count };
            hosts.Add(host);
            return host;
        });
        await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);
        await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.BotChat, null, CancellationToken.None);

        Assert.Equal(["tiny-model"], service.Kill());

        Assert.Null(service.Running);
        Assert.Empty(service.Extras);
        Assert.Equal((1, 1), (main.Kills, hosts.Single().Kills));
        Assert.Equal(0, main.Stops);
        await service.StartExtraAsync(_model, new AppSettingsData(), ExtraOwner.BotChat, null, CancellationToken.None);
        Assert.Single(hosts);
    }

    [Fact]
    public async Task ACudaRuntimeThatWillNotDownload_IsNoReasonToFallBack()
    {
        InstallByHand();
        var files = new EmbeddedModels(ModelsDir, LlamaDir, new HttpClient(_http), [_model], b => b == LlamaBackend.Cuda
            ? Runtime(b) with { Parts = [new ArchivePart("cuda.zip", new Uri("https://example.test/gone.zip"), 10, new string('0', 64))] }
            : Runtime(b));
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(files, host, Cuda);

        var ex = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None));

        Assert.True(ex.RuntimeMissing);
        Assert.StartsWith("the llama.cpp runtime could not be installed: ", ex.Message);
        Assert.Empty(host.Launches);
        Assert.Equal(LlamaBackend.Cuda, service.Backend(new AppSettingsData()).Backend);   // CUDA is still the choice
        Assert.False(files.RuntimeInstalled(LlamaBackend.Vulkan));
    }

    [WindowsFact]   // "cuda" is no backend on a Mac, where it reads as auto (2026-10-07)
    public async Task ForcedCuda_ThatFailsToStart_Fails()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost { Fail = _ => new EmbeddedLlmException("no CUDA device") };
        await using var service = new EmbeddedLlmService(_files, host, s => new BackendChoice(LlamaBackend.Cuda, "forced in settings"));

        var ex = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedBackend = "cuda" }, null, CancellationToken.None));

        Assert.Equal("no CUDA device", ex.Message);
        Assert.Single(host.Launches);
    }

    [Fact]
    public async Task Start_WithVramOnly_PutsEveryLayerOnTheGpu_AndRefusesTheCpu()
    {
        // 2026-10-01 (the user's ask): -ngl all whatever Embedded GPU layers says, and the launch carries the check.
        InstallByHand();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda);

        await service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true, EmbeddedGpuLayers = "20" }, null, CancellationToken.None);
        await service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = false, EmbeddedGpuLayers = "20" }, null, CancellationToken.None);
        await service.StartAsync(_model, new AppSettingsData { EmbeddedGpuLayers = "20" }, null, CancellationToken.None);   // on by default since later on 2026-10-01
        Assert.Equal([("all", true), ("20", false), ("all", true)], host.Launches.Select(l => (l.GpuLayers, l.VramOnly)));

        // The CPU backend has no VRAM to stay in: refused before anything starts.
        var cpu = new FakeLlamaServerHost();
        await using var onCpu = new EmbeddedLlmService(_files, cpu, _ => new BackendChoice(LlamaBackend.Cpu, "test"));
        var ex = await Assert.ThrowsAsync<EmbeddedLlmException>(() => onCpu.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, null, CancellationToken.None));
        Assert.Equal(EmbeddedLlmText.VramOnlyOnCpu, ex.Message);
        Assert.True(ex.VramOnlyRefused);
        Assert.Empty(cpu.Launches);
    }

    [Fact]
    public async Task VramOnly_OnVulkan_RefusesAGpuWithNoVramOfItsOwn()
    {
        // The review's finding (2026-10-01, the user's call: a clear refusal): an integrated GPU's every allocation is
        // shared memory, so the spill check would refuse every load with advice that cannot help.
        InstallByHand();
        static BackendChoice Vulkan(string? _) => new(LlamaBackend.Vulkan, "test");
        var on = new AppSettingsData { EmbeddedVramOnly = true };
        foreach (Func<long?> dedicated in new Func<long?>[] { () => 128L << 20, () => null, () => ((long)EmbeddedLlmService.MinDedicatedVramMiB << 20) - 1 })
        {
            var host = new FakeLlamaServerHost();
            await using var service = new EmbeddedLlmService(_files, host, Vulkan, dedicated);
            var ex = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, on, null, CancellationToken.None));
            Assert.Equal(EmbeddedLlmText.VramOnlyNoVram, ex.Message);
            Assert.True(ex.VramOnlyRefused);
            Assert.Empty(host.Launches);
        }

        // A discrete card starts; so does a small one off VRAM only; CUDA is never an integrated GPU.
        var big = new FakeLlamaServerHost();
        await using (var service = new EmbeddedLlmService(_files, big, Vulkan, () => 8L << 30))
        {
            await service.StartAsync(_model, on, null, CancellationToken.None);
        }

        var small = new FakeLlamaServerHost();
        await using (var service = new EmbeddedLlmService(_files, small, Vulkan, () => 128L << 20))
        {
            await service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = false }, null, CancellationToken.None);
        }

        var cuda = new FakeLlamaServerHost();
        await using (var service = new EmbeddedLlmService(_files, cuda, Cuda, () => 128L << 20))
        {
            await service.StartAsync(_model, on, null, CancellationToken.None);
        }

        Assert.Equal([true, false, true], new[] { big, small, cuda }.Select(h => h.Launches.Single().VramOnly));
    }

    [Fact]
    public async Task AVramOnlyRefusal_IsNoReasonToFallBack()
    {
        // A model that does not fit on CUDA does not fit on Vulkan either, and CUDA is not broken: no fallback, nothing remembered.
        InstallByHand();
        var host = new FakeLlamaServerHost { Fail = _ => new EmbeddedLlmException(EmbeddedLlmText.StartFailed(EmbeddedLlmText.VramDidNotFit), vramOnlyRefused: true) };
        await using var service = new EmbeddedLlmService(_files, host, Cuda);

        var ex = await Assert.ThrowsAsync<EmbeddedLlmException>(() => service.StartAsync(_model, new AppSettingsData { EmbeddedVramOnly = true }, null, CancellationToken.None));

        Assert.True(ex.VramOnlyRefused);
        Assert.Equal([LlamaBackend.Cuda], host.Launches.Select(l => l.Backend));
        Assert.Equal(LlamaBackend.Cuda, service.Backend(new AppSettingsData()).Backend);
    }

    [Fact]
    public async Task Install_PutsTheRuntimeInFirst_ThenTheModel()
    {
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda);
        Assert.Equal(_runtimeZip.Length, service.RuntimeBytesToDownload(new AppSettingsData()));

        var result = await service.InstallAsync(_model, new AppSettingsData(), null, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        Assert.True(service.State(_model).IsInstalled);
        Assert.Equal(0, service.RuntimeBytesToDownload(new AppSettingsData()));
        Assert.Empty(host.Launches);   // an install starts nothing
    }

    [Fact]
    public async Task Remove_StopsTheServer_WhenItHasTheModelLoaded()
    {
        InstallByHand();
        var host = new FakeLlamaServerHost();
        await using var service = new EmbeddedLlmService(_files, host, Cuda);
        await service.StartAsync(_model, new AppSettingsData(), null, CancellationToken.None);

        Assert.Null(service.Remove(_model));

        Assert.Equal(1, host.Stops);
        Assert.False(service.State(_model).IsInstalled);
    }
}

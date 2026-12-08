using System.Net;
using System.Net.Http.Headers;
using NeonSidekick.Downloads;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// <see cref="ModelStore"/>'s rows in the downloads registry (2026-12-07, the /downloads plan): one row per call (an archive set's parts inside
/// it), ⏸ keeping the partial and ✕ deleting it through the row's owner, and the disk check counting what other downloads still write.
/// </summary>
public sealed class ModelStoreDownloadsTests : IDisposable
{
    private const string Url = "https://huggingface.co/owner/repo/resolve/abc/model.gguf";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"), "models");
    private readonly StubHttpMessageHandler _http = new();
    private readonly DownloadRegistry _registry = new();
    private readonly IDisposable _scope;

    public ModelStoreDownloadsTests()
    {
        _scope = DownloadRegistry.Use(_registry);
    }

    public void Dispose()
    {
        _scope.Dispose();
        try { Directory.Delete(Path.GetDirectoryName(_dir)!, recursive: true); } catch { /* best effort */ }
    }

    private string ModelPath => Path.Combine(_dir, "llm", "m", "model.gguf");

    private ModelStore Store(Func<string, long?>? free = null) => new(_dir, new HttpClient(_http), "EmbeddedLlm") { AvailableBytes = free ?? (_ => null) };

    private ModelSpec Pinned(byte[] body) => new("test model", ModelPath, new Uri(Url), body.Length, ModelFormat.Gguf, FakeModelFiles.Sha256(body), Resumable: true);

    private void Serve(string url, byte[] body) =>
        _http.Map(url, (request, _) =>
        {
            if (request.Headers.Range?.Ranges.FirstOrDefault()?.From is { } from && from < body.Length)
            {
                var partial = new ByteArrayContent(body[(int)from..]);
                partial.Headers.ContentRange = new ContentRangeHeaderValue(from, body.Length - 1, body.Length);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = partial });
            }

            return Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, body, "application/octet-stream"));
        });

    [Fact]
    public async Task AnEnsure_IsOneRow_DoneWithItsHost()
    {
        var body = FakeModelFiles.GgufBytes(50_000);
        Serve(Url, body);

        var result = await Store().EnsureAsync(Pinned(body), null, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        var row = Assert.Single(_registry.Snapshot());
        Assert.Equal(DownloadState.Done, row.State);
        Assert.Equal("huggingface.co", row.Host);
        Assert.Equal(body.Length, row.Received);
        Assert.Equal(DownloadKind.Model, row.Kind);
    }

    [Fact]
    public async Task Pause_GoesToTheOwner_AndKeepsThePartial()
    {
        var body = FakeModelFiles.GgufBytes(300_000);
        Serve(Url, body);
        using var cts = new CancellationTokenSource();
        DownloadRegistry.Owner = cts.Cancel;
        var pausing = new CallbackProgress(p =>
        {
            if (p.Received > 0 && _registry.Snapshot() is [{ Stopping: false } row])
            {
                _registry.Pause(row.Id);
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Store().EnsureAsync(Pinned(body), pausing, cts.Token));

        Assert.True(File.Exists(ModelStore.PartialPath(ModelPath)));
        Assert.Equal(DownloadState.Paused, Assert.Single(_registry.Snapshot()).State);
    }

    [Fact]
    public async Task Cancel_GoesToTheOwner_AndDeletesThePartial()
    {
        var body = FakeModelFiles.GgufBytes(300_000);
        Serve(Url, body);
        using var cts = new CancellationTokenSource();
        DownloadRegistry.Owner = cts.Cancel;
        var cancelling = new CallbackProgress(p =>
        {
            if (p.Received > 0 && _registry.Snapshot() is [{ Stopping: false } row])
            {
                _registry.Cancel(row.Id);
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Store().EnsureAsync(Pinned(body), cancelling, cts.Token));

        Assert.False(File.Exists(ModelStore.PartialPath(ModelPath)));
        Assert.False(File.Exists(ModelPath));
        Assert.Equal(DownloadState.Cancelled, Assert.Single(_registry.Snapshot()).State);
    }

    [Fact]
    public async Task AnArchiveSet_IsOneRow_ItsPartsSummed()
    {
        const string binUrl = "https://github.com/ggml-org/llama.cpp/releases/download/b1/llama-bin.zip";
        const string rtUrl = "https://github.com/ggml-org/llama.cpp/releases/download/b1/cudart.zip";
        var bin = FakeModelFiles.Zip(("llama-server.exe", "server"));
        var rt = FakeModelFiles.Zip(("cudart64_13.dll", "runtime"));
        Serve(binUrl, bin);
        Serve(rtUrl, rt);
        var spec = new ArchiveSetSpec("llama.cpp runtime", Path.Combine(_dir, "llama", "b1-cuda"),
            [new ArchivePart("llama-bin.zip", new Uri(binUrl), bin.Length, FakeModelFiles.Sha256(bin)), new ArchivePart("cudart.zip", new Uri(rtUrl), rt.Length, FakeModelFiles.Sha256(rt))],
            ["llama-server.exe", "cudart64_13.dll"]);

        var result = await Store().EnsureArchiveSetAsync(spec, null, null, null, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        var row = Assert.Single(_registry.Snapshot());
        Assert.Equal("llama.cpp runtime", row.Name);
        Assert.Equal(DownloadState.Done, row.State);
        Assert.Equal(bin.Length + rt.Length, row.Received);
    }

    /// <summary>
    /// Review #107 (2026-12-08): a part already whole on disk (a stopped download's) is credited to the set's row, so the next part's bytes count
    /// on top of it and the band reads "file 2 of 2".
    /// </summary>
    [Fact]
    public async Task AnArchiveSet_CreditsAPartAlreadyOnDisk()
    {
        const string binUrl = "https://github.com/ggml-org/llama.cpp/releases/download/b1/llama-bin.zip";
        const string rtUrl = "https://github.com/ggml-org/llama.cpp/releases/download/b1/cudart.zip";
        var bin = FakeModelFiles.Zip(("llama-server.exe", "server"));
        var rt = FakeModelFiles.Zip(("cudart64_13.dll", "runtime"));
        Serve(binUrl, bin);
        Serve(rtUrl, rt);
        string path = Path.Combine(_dir, "llama", "b1-cuda");
        Directory.CreateDirectory(ModelStore.PartsPath(path));
        File.WriteAllBytes(Path.Combine(ModelStore.PartsPath(path), "llama-bin.zip"), bin);
        var spec = new ArchiveSetSpec("llama.cpp runtime", path,
            [new ArchivePart("llama-bin.zip", new Uri(binUrl), bin.Length, FakeModelFiles.Sha256(bin)), new ArchivePart("cudart.zip", new Uri(rtUrl), rt.Length, FakeModelFiles.Sha256(rt))],
            ["llama-server.exe", "cudart64_13.dll"]);
        long firstSeen = -1;
        string? detail = null;
        var watching = new CallbackProgress(_ =>
        {
            if (firstSeen < 0 && _registry.Snapshot() is [{ } row])
            {
                firstSeen = row.Received;
                detail = row.Detail;
            }
        });

        var result = await Store().EnsureArchiveSetAsync(spec, watching, null, null, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        Assert.DoesNotContain(_http.Requests, r => r.Uri.AbsoluteUri == binUrl);   // only the part not there
        Assert.True(firstSeen >= bin.Length, firstSeen + " < " + bin.Length);
        Assert.Equal(DownloadText.FileOf(2, 2, "cudart.zip"), detail);
    }

    [Fact]
    public async Task TheDiskCheck_CountsWhatAnotherDownloadStillWrites_AndNamesIt()
    {
        var body = FakeModelFiles.GgufBytes(10_000);
        Serve(Url, body);
        var other = _registry.Begin("big model", DownloadKind.Model, Path.Combine(_dir, "llm", "other"), 100_000, resumable: true);
        long free = ModelStore.DiskHeadroomBytes + 50_000;   // room for this one alone, not with the other's 100 KB to come

        var result = await Store(_ => free).EnsureAsync(Pinned(body), null, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.EndsWith(DownloadText.SharingDisk("big model"), result.Detail);
        Assert.Empty(_http.Requests);

        other.End(true, null);
        var alone = await Store(_ => free).EnsureAsync(Pinned(body), null, CancellationToken.None);
        Assert.True(alone.Ok, alone.Detail);
    }

    private sealed class CallbackProgress(Action<(long Received, long? Total)> callback) : IProgress<(long Received, long? Total)>
    {
        public void Report((long Received, long? Total) value) => callback(value);
    }
}

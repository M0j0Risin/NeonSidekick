using System.Net;
using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// The Hugging Face calls (2026-12-05) over a stub: the URLs, the key sent to huggingface.co alone (never on the CDN hop), hops capped and
/// held to Hugging Face's hosts, and every failure read as its sentence: refused, 401 by request, 429 with its wait, a bad id unsent.
/// </summary>
public sealed class HfHubTests
{
    private const string Api = "https://huggingface.co/api/models";

    private static HfHub Hub(StubHttpMessageHandler stub, string? key = null) => new(new HttpClient(stub), () => key);

    /// <summary>A body cut off as it is read is no answer, never a throw (2026-12-11, review #11: <c>FileTextAsync</c> promises none).</summary>
    [Fact]
    public async Task FileText_ABodyThatBreaksOff_IsNoAnswer()
    {
        var stub = new StubHttpMessageHandler().Map("https://huggingface.co/a/b/resolve/main/config.json", (_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BreakingStream()) }));
        using var hub = Hub(stub);

        var (text, status, error) = await hub.FileTextAsync(new Uri("https://huggingface.co/a/b/resolve/main/config.json"), withKey: false, CancellationToken.None);

        Assert.Equal((null, null, null), (text, status, error));
    }

    /// <summary>A body that breaks off: its read throws as a reset connection's does.</summary>
    private sealed class BreakingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("The connection was reset.");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromException<int>(new IOException("The connection was reset."));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Search_AsksTheApi_AndReadsTheRepos()
    {
        var stub = new StubHttpMessageHandler().Map(Api, HttpStatusCode.OK, "[" + HfTestData.RepoJson("unsloth/Qwen3-8B-GGUF", ["Qwen3-8B-Q4_K_M.gguf"]) + "]");
        using var hub = Hub(stub);
        var outcome = await hub.SearchAsync(HfSearch.Parse("qwen"), "trendingScore", ggufOnly: true, CancellationToken.None);
        Assert.True(outcome.Ok);
        Assert.Equal("unsloth/Qwen3-8B-GGUF", Assert.Single(outcome.Value!).Id);
        Assert.StartsWith(Api + "?search=qwen&filter=gguf&sort=trendingScore", stub.Requests[0].Uri.AbsoluteUri);
    }

    /// <summary>
    /// A search by a drafter kind alone asks with the kind and without it, and merges the two (2026-12-13, review #6): a repo whose drafter sits in
    /// a folder, no kind in its id, comes from the second answer and passes the local filter; one request failing, the other's repos stand.
    /// </summary>
    [Fact]
    public async Task Search_ByAKindAlone_AsksTwice_AndMerges()
    {
        string folderDrafter = HfTestData.RepoJson("unsloth/Qwen4-35B-A3B-GGUF", ["Qwen4-35B-A3B-Q4_K_M.gguf", "MTP/dflash-Qwen4-35B-A3B-Q8_0.gguf"]);
        string named = HfTestData.RepoJson("a/Model-DFlash-GGUF", ["Model-Q4_K_M.gguf"]);
        var stub = new StubHttpMessageHandler()
            .Map(Api + "?search=dflash", HttpStatusCode.OK, "[" + named + "]")
            .Map(Api, HttpStatusCode.OK, "[" + folderDrafter + "," + named + "]");
        using var hub = Hub(stub);
        var query = HfSearch.Parse("dflash");
        Assert.True(HfSearch.SearchesByKind(query));
        Assert.True(HfSearch.SearchesByKind(HfSearch.Parse("qwen dflash")));   // beside plain words too (2026-12-14, review #26)
        Assert.False(HfSearch.SearchesByKind(HfSearch.Parse("qwen")));

        var outcome = await hub.SearchAsync(query, "trendingScore", ggufOnly: true, CancellationToken.None);

        Assert.True(outcome.Ok);
        Assert.Equal(["a/Model-DFlash-GGUF", "unsloth/Qwen4-35B-A3B-GGUF"], outcome.Value!.Select(r => r.Id));
        Assert.Equal(2, stub.Requests.Count);
        Assert.Contains(stub.Requests, r => r.Uri.AbsoluteUri.StartsWith(Api + "?filter=gguf", StringComparison.Ordinal));
        Assert.Contains("unsloth/Qwen4-35B-A3B-GGUF", outcome.Value!.Where(r => HfSearch.Matches(query, r)).Select(r => r.Id));

        var halfDown = new StubHttpMessageHandler()
            .Map(Api + "?search=dflash", HttpStatusCode.InternalServerError, "{}")
            .Map(Api, HttpStatusCode.OK, "[" + folderDrafter + "]");
        using var halfHub = Hub(halfDown);
        var half = await halfHub.SearchAsync(query, "trendingScore", ggufOnly: true, CancellationToken.None);
        Assert.True(half.Ok);
        Assert.Equal(["unsloth/Qwen4-35B-A3B-GGUF"], half.Value!.Select(r => r.Id));

        using var downHub = Hub(new StubHttpMessageHandler());
        Assert.False((await downHub.SearchAsync(query, "trendingScore", ggufOnly: true, CancellationToken.None)).Ok);
    }

    [Fact]
    public async Task TheKey_GoesToHuggingFace_NeverToTheCdnHop()
    {
        var head = HfTestData.Qwen35().Bytes();
        string? cdnAuthorization = "unset";
        string? range = null;
        var stub = new StubHttpMessageHandler()
            .Map("https://huggingface.co/a/b/resolve/main/b-Q4_K_M.gguf", (request, _) =>
            {
                range = request.Headers.Range?.ToString();
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://cdn-lfs.hf.co/signed/b-Q4_K_M.gguf?sig=1");
                return Task.FromResult(redirect);
            })
            .Map("https://cdn-lfs.hf.co/", (request, _) =>
            {
                cdnAuthorization = request.Headers.Authorization?.ToString();
                return Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.PartialContent, head, "application/octet-stream"));
            });
        using var hub = Hub(stub, key: "hf_secret");
        var outcome = await hub.HeaderAsync("a/b", "b-Q4_K_M.gguf", CancellationToken.None);
        Assert.True(outcome.Ok);
        Assert.Equal("qwen35", outcome.Value!.Architecture);
        Assert.Equal("Bearer hf_secret", stub.Requests[0].Authorization);
        Assert.Null(cdnAuthorization);
        Assert.Equal("bytes=0-" + (HfHub.LayoutCapBytes - 1), range);   // the layout read's cap since 2026-12-11 (64 KB before); it stops at the table's end
    }

    /// <summary>A user's cancel mid-table (2026-12-12 review #17) is a cancel, never a partial header read as Ok: only the time budget gives one.</summary>
    [Fact]
    public async Task ACancelMidTable_IsACancel_NotAPartialLayout()
    {
        var head = HfTestData.Qwen35().Bytes();
        using var cancel = new CancellationTokenSource();
        var stub = new StubHttpMessageHandler().Map("https://huggingface.co/a/b/resolve/main/b-Q4_K_M.gguf", (_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new StreamContent(new CancelAfter(head, head.Length / 2, cancel)) };
            return Task.FromResult(response);
        });
        using var hub = Hub(stub);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => hub.GgufLayoutAsync("a/b", "b-Q4_K_M.gguf", HfHub.LayoutCapBytes, cancel.Token));
    }

    // Hands over the first bytes, then cancels the caller and ends, as a disposed stream does.
    private sealed class CancelAfter(byte[] body, int stop, CancellationTokenSource cancel) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= stop)
            {
                cancel.Cancel();
                return 0;
            }

            int n = Math.Min(count, stop - _position);
            body.AsSpan(_position, n).CopyTo(buffer.AsSpan(offset, n));
            _position += n;
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task AHopOffHuggingFacesHosts_EndsTheChain_AsAFailure()
    {
        var stub = new StubHttpMessageHandler().Map("https://huggingface.co/a/b/raw/main/README.md", (_, _) =>
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri("https://example.com/elsewhere");
            return Task.FromResult(redirect);
        });
        using var hub = Hub(stub, key: "hf_secret");
        var outcome = await hub.CardAsync("a/b", CancellationToken.None);
        Assert.False(outcome.Ok);
        Assert.DoesNotContain(stub.Requests, r => r.Uri.Host == "example.com");
    }

    [Fact]
    public async Task NoKey_NoAuthorization()
    {
        var stub = new StubHttpMessageHandler().Map(Api, HttpStatusCode.OK, "[]");
        using var hub = Hub(stub);
        await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, CancellationToken.None);
        Assert.Null(stub.Requests[0].Authorization);
    }

    [Fact]
    public async Task A401_FromTheApi_IsNotFound_FromTheRepo_IsGated()
    {
        var stub = new StubHttpMessageHandler()
            .Map(Api + "/a/missing", HttpStatusCode.Unauthorized, "{}")
            .Map("https://huggingface.co/meta-llama/Llama/raw/main/README.md", HttpStatusCode.Unauthorized, "");
        using var hub = Hub(stub);
        var repo = await hub.RepoAsync("a/missing", CancellationToken.None);
        Assert.Equal(HfFailure.NotFound, repo.Failure);
        Assert.Equal(HfText.RepoNotFound("a/missing", keySet: false), hub.Sentence(repo, "a/missing"));
        var card = await hub.CardAsync("meta-llama/Llama", CancellationToken.None);
        Assert.Equal(HfFailure.Gated, card.Failure);
        Assert.Equal(HfText.GatedCard(keySet: false), hub.Sentence(card));
        using var keyed = Hub(stub, key: "hf_good");   // a token is set: only the terms are missing (2026-12-31)
        Assert.Equal(HfText.GatedCard(keySet: true), keyed.Sentence(await keyed.CardAsync("meta-llama/Llama", CancellationToken.None)));
        Assert.DoesNotContain("token", HfText.GatedCard(keySet: true));
    }

    [Fact]
    public async Task A429_ReadsTheWait_FromRateLimit()
    {
        var stub = new StubHttpMessageHandler().Map(Api, (_, _) =>
        {
            var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            limited.Headers.TryAddWithoutValidation("RateLimit", "\"api\";r=0;t=42");
            return Task.FromResult(limited);
        });
        using var hub = Hub(stub);
        var outcome = await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, CancellationToken.None);
        Assert.Equal(HfFailure.RateLimited, outcome.Failure);
        Assert.Equal(42, outcome.RetrySeconds);
        Assert.Equal(HfText.RateLimited(42, keySet: false), hub.Sentence(outcome));
    }

    [Fact]
    public async Task A429_WithoutAWait_StillSaysSo()
    {
        var stub = new StubHttpMessageHandler().Map(Api, HttpStatusCode.TooManyRequests, "");
        using var hub = Hub(stub, key: "hf_x");
        var outcome = await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, CancellationToken.None);
        Assert.Null(outcome.RetrySeconds);
        Assert.Equal(HfText.RateLimited(null, keySet: true), hub.Sentence(outcome));
    }

    [Fact]
    public async Task ARefusal_PassesItsOwnSentence()
    {
        var refusal = new NetworkRefusedException("huggingface.co", NetworkRefusal.Internet);
        var stub = new StubHttpMessageHandler().Map(Api, (_, _) => throw refusal);
        using var hub = Hub(stub);
        var outcome = await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, CancellationToken.None);
        Assert.Equal(HfFailure.Refused, outcome.Failure);
        Assert.Equal(refusal.Message, hub.Sentence(outcome));
    }

    [Fact]
    public async Task ATimeout_IsItsOwnFailure()
    {
        var stub = new StubHttpMessageHandler().Map(Api, async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var hub = new HfHub(new HttpClient(stub), () => null, TimeSpan.FromMilliseconds(50));
        var outcome = await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, CancellationToken.None);
        Assert.Equal(HfFailure.Timeout, outcome.Failure);
        Assert.Equal(HfText.TimedOut, hub.Sentence(outcome));
    }

    [Theory]
    [InlineData("no-slash")]
    [InlineData("a/b/c")]
    [InlineData("a/b?x=1")]
    [InlineData("../etc")]
    public async Task ABadId_IsRefused_BeforeAnyRequest(string id)
    {
        var stub = new StubHttpMessageHandler();
        using var hub = Hub(stub);
        Assert.Equal(HfFailure.BadId, (await hub.RepoAsync(id, CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.BadId, (await hub.CardAsync(id, CancellationToken.None)).Failure);
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public void AllowedHops_AreHuggingFaceAndItsCdn_OverHttps()
    {
        Assert.True(HfHub.AllowedHop(new Uri("https://huggingface.co/a/b")));
        Assert.True(HfHub.AllowedHop(new Uri("https://cas-bridge.xethub.hf.co/x")));
        Assert.False(HfHub.AllowedHop(new Uri("http://huggingface.co/a/b")));
        Assert.False(HfHub.AllowedHop(new Uri("https://huggingface.co.evil.com/")));
        Assert.False(HfHub.AllowedHop(new Uri("https://evilhf.co/")));

        // Review #47: the LFS CDN under huggingface.co itself.
        Assert.True(HfHub.AllowedHop(new Uri("https://cdn-lfs-us-1.huggingface.co/repos/x")));
        Assert.False(HfHub.AllowedHop(new Uri("https://evilhuggingface.co/")));
        Assert.False(HfHub.AllowedHop(new Uri("http://cdn-lfs.huggingface.co/x")));
    }

    /// <summary>A 401 with the Hub's headers.</summary>
    private static Task<HttpResponseMessage> Unauthorized(string? message = null, string? code = null)
    {
        var response = StubHttpMessageHandler.Json(HttpStatusCode.Unauthorized, "{}");
        if (message is not null)
        {
            response.Headers.TryAddWithoutValidation("X-Error-Message", message);
        }

        if (code is not null)
        {
            response.Headers.TryAddWithoutValidation("X-Error-Code", code);
        }

        return Task.FromResult(response);
    }

    /// <summary>
    /// A keyed 401 is the key refused only with the Hub's invalid-credentials message (2026-12-07, review #8: the Hub answers 401 for private,
    /// gated and missing repos alike); else its error code names the case, and with neither the old mapping holds (API not found, file gated).
    /// </summary>
    [Fact]
    public async Task AKeyed401_IsTheKeyRefused_OnlyWithTheHubsMessage_ElseItsCodeNamesTheCase()
    {
        var stub = new StubHttpMessageHandler()
            .Map(Api + "/a/missing", (_, _) => Unauthorized(code: "RepoNotFound"))
            .Map(Api + "/a/stale", (_, _) => Unauthorized(message: HfHub.InvalidCredentials))
            .Map(Api + "/a/bare", (_, _) => Unauthorized())
            .Map("https://huggingface.co/g/gated/raw/main/README.md", (_, _) => Unauthorized(code: "GatedRepo"))
            .Map("https://huggingface.co/g/unknown/raw/main/README.md", (_, _) => Unauthorized(code: "GatedRepo",
                message: "Access to model g/unknown is restricted. You must have access to it and be authenticated to access it. Please log in."))
            .Map("https://huggingface.co/g/missing/raw/main/README.md", (_, _) => Unauthorized(code: "RepoNotFound"))
            .Map("https://huggingface.co/g/bare/raw/main/README.md", (_, _) => Unauthorized());
        using var hub = Hub(stub, key: "hf_good");
        Assert.Equal(HfFailure.NotFound, (await hub.RepoAsync("a/missing", CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.KeyRefused, (await hub.RepoAsync("a/stale", CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.NotFound, (await hub.RepoAsync("a/bare", CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.Gated, (await hub.CardAsync("g/gated", CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.KeyRefused, (await hub.CardAsync("g/unknown", CancellationToken.None)).Failure);   // told to log in, with the key sent (2026-12-31)
        Assert.Equal(HfFailure.NotFound, (await hub.CardAsync("g/missing", CancellationToken.None)).Failure);
        using var anonymous = Hub(stub);
        Assert.Equal(HfFailure.Gated, (await anonymous.CardAsync("g/unknown", CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.Gated, (await hub.CardAsync("g/bare", CancellationToken.None)).Failure);
    }

    [Fact]
    public async Task A401_ToARequestCarryingTheKey_IsTheKeyRefused_AndASearchsIsNoEmptyRepo()
    {
        // Review #17: a stale key read as "No such repo…: " with an empty id, or as gated. The Hub's own message marks it (review #8).
        var stub = new StubHttpMessageHandler()
            .Map(Api + "/a/b", (_, _) => Unauthorized(message: HfHub.InvalidCredentials))
            .Map(Api, HttpStatusCode.Unauthorized, "{}");
        using var keyed = Hub(stub, key: "hf_stale");
        var repo = await keyed.RepoAsync("a/b", CancellationToken.None);
        Assert.Equal(HfFailure.KeyRefused, repo.Failure);
        Assert.Equal(HfText.KeyRefused, keyed.Sentence(repo, "a/b"));

        using var anonymous = Hub(stub);
        var search = await anonymous.SearchAsync(HfSearch.Parse("qwen"), "trendingScore", ggufOnly: true, CancellationToken.None);
        Assert.Equal(HfFailure.NotFound, search.Failure);
        Assert.Equal(HfText.SearchNotFound, anonymous.Sentence(search));
    }

    [Fact]
    public async Task ACardPastTheCap_IsCut_AtAWholeCharacter_AndSaysSo()
    {
        // Review #8: a README cut mid-character ended in U+FFFD, said nothing of the cut, and a BOM hid its front matter.
        var body = new List<byte>([0xEF, 0xBB, 0xBF]);
        body.AddRange(System.Text.Encoding.UTF8.GetBytes("---\nlicense: mit\n---\n"));
        while (body.Count < HfCard.MaxReadBytes + 10)
        {
            body.AddRange(System.Text.Encoding.UTF8.GetBytes("é"));
        }

        if (body.Count % 2 == 0)
        {
            body.Add((byte)'x');
        }

        var stub = new StubHttpMessageHandler().Map("https://huggingface.co/a/b/raw/main/README.md", (_, _) =>
            Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, [.. body], "text/plain")));
        using var hub = Hub(stub);
        var card = await hub.CardAsync("a/b", CancellationToken.None);

        Assert.True(card.Cut);
        Assert.StartsWith("---\nlicense: mit\n---\n", card.Value, StringComparison.Ordinal);
        Assert.DoesNotContain('�', card.Value!);
        Assert.Equal("é", HfHub.Decode([0xC3, 0xA9, 0xC3], cut: true));
        Assert.Equal("é�", HfHub.Decode([0xC3, 0xA9, 0xC3], cut: false));
    }

    // ── The catalog fill (2026-12-08, P8 Item #1) ──────────────────────────

    private static NeonSidekick.EmbeddedLlm.EmbeddedModel CatalogModel(string id, string repository) =>
        NeonSidekick.EmbeddedLlm.EmbeddedModelCatalog.Models[0] with { Id = id, Repository = repository };

    private static string RepoUrl(string id) => Api + "/" + id + "?blobs=true";

    private static StubHttpMessageHandler MapRepo(StubHttpMessageHandler stub, string id) =>
        stub.Map(RepoUrl(id), HttpStatusCode.OK, HfTestData.RepoJson(id, ["x-Q4_K_M.gguf"]));

    private static HfRepo Loaded(string id) => HfTestData.Repo(id);

    /// <summary>
    /// Review #29 (2026-12-08): one catalog cache for every caller, the same dictionary each time, emptied when it is older than its age and by
    /// <see cref="HfHub.ClearCatalogCache"/>.
    /// </summary>
    [Fact]
    public void CatalogCache_IsShared_AndEmptiedByAgeOrClear()
    {
        var time = new ManualTimeProvider();
        using var hub = new HfHub(new HttpClient(new StubHttpMessageHandler()), () => null, time: time);
        var cache = hub.CatalogCache();
        cache["unsloth/a"] = Loaded("unsloth/a");
        Assert.Same(cache, hub.CatalogCache());
        Assert.Single(hub.CatalogCache());

        time.Advance(HfHub.CatalogCacheAge - TimeSpan.FromSeconds(1));
        Assert.Single(hub.CatalogCache());
        time.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(hub.CatalogCache());

        hub.CatalogCache()["unsloth/b"] = Loaded("unsloth/b");
        hub.ClearCatalogCache();
        Assert.Empty(hub.CatalogCache());
    }

    private static Dictionary<string, HfRepo> Cache() => new(StringComparer.OrdinalIgnoreCase);

    [Fact]
    public async Task CatalogFill_ReadsEachCatalogRepoTheAnswerLacks_Once()
    {
        var local = new HfLocal(
        [
            CatalogModel("muse-q4", "unsloth/Muse-Glimmer-30B-GGUF"),
            CatalogModel("muse-q8", "unsloth/Muse-Glimmer-30B-GGUF"),
            CatalogModel("qwen-q4", "unsloth/Qwen3-8B-GGUF"),
            CatalogModel("trevor", "TrevorJS/Muse-Glimmer-30B-uncensored-GGUF"),
        ], _ => false);
        var stub = MapRepo(MapRepo(new StubHttpMessageHandler(), "unsloth/Muse-Glimmer-30B-GGUF"), "TrevorJS/Muse-Glimmer-30B-uncensored-GGUF");
        using var hub = Hub(stub);
        var cache = Cache();
        var merged = await hub.CatalogFillAsync([Loaded("unsloth/Qwen3-8B-GGUF")], HfSearch.Parse("catalog"), local, cache, CancellationToken.None);

        // The loaded row first, then the added ones in catalog order; the loaded one never read again.
        Assert.Equal(["unsloth/Qwen3-8B-GGUF", "unsloth/Muse-Glimmer-30B-GGUF", "TrevorJS/Muse-Glimmer-30B-uncensored-GGUF"], merged.Select(r => r.Id));
        Assert.Equal(2, stub.Requests.Count);
        Assert.Equal(2, cache.Count);

        // A second fill over the same cache reads nothing.
        var again = await hub.CatalogFillAsync([Loaded("unsloth/Qwen3-8B-GGUF")], HfSearch.Parse("catalog"), local, cache, CancellationToken.None);
        Assert.Equal(3, again.Count);
        Assert.Equal(2, stub.Requests.Count);
    }

    [Fact]
    public async Task CatalogFill_Installed_ReadsOnlyTheInstalledRepos_AndNoneWithoutTheWords()
    {
        var local = new HfLocal(
            [CatalogModel("muse", "unsloth/Muse-Glimmer-30B-GGUF"), CatalogModel("gemma", "unsloth/gemma-4-12b-it-GGUF")],
            m => m.Id == "gemma");
        var stub = MapRepo(MapRepo(new StubHttpMessageHandler(), "unsloth/Muse-Glimmer-30B-GGUF"), "unsloth/gemma-4-12b-it-GGUF");
        using var hub = Hub(stub);
        var merged = await hub.CatalogFillAsync([], HfSearch.Parse("installed"), local, Cache(), CancellationToken.None);
        Assert.Equal("unsloth/gemma-4-12b-it-GGUF", Assert.Single(merged).Id);
        Assert.Equal(RepoUrl("unsloth/gemma-4-12b-it-GGUF"), Assert.Single(stub.Requests).Uri.AbsoluteUri);

        // Neither word: the loaded list as is, nothing read.
        IReadOnlyList<HfRepo> loaded = [Loaded("a/b-GGUF")];
        Assert.Same(loaded, await hub.CatalogFillAsync(loaded, HfSearch.Parse("muse"), local, Cache(), CancellationToken.None));
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task CatalogFill_ReadsOnlyTheIdsTheSearchsWordsAndOwnerPass()
    {
        var local = new HfLocal(
        [
            CatalogModel("qwen", "unsloth/Qwen3.8-27B-GGUF"),
            CatalogModel("gemma", "unsloth/gemma-4-12b-it-GGUF"),
            CatalogModel("hauhau", "HauhauCS/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF"),
        ], _ => true);
        var stub = MapRepo(MapRepo(MapRepo(new StubHttpMessageHandler(), "unsloth/Qwen3.8-27B-GGUF"), "unsloth/gemma-4-12b-it-GGUF"),
            "HauhauCS/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF");
        using var hub = Hub(stub);

        var qwen = await hub.CatalogFillAsync([], HfSearch.Parse("qwen catalog"), local, Cache(), CancellationToken.None);
        Assert.Equal(["unsloth/Qwen3.8-27B-GGUF", "HauhauCS/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF"], qwen.Select(r => r.Id));
        Assert.DoesNotContain(stub.Requests, r => r.Uri.AbsoluteUri.Contains("gemma", StringComparison.Ordinal));

        stub.Requests.Clear();
        var owner = await hub.CatalogFillAsync([], HfSearch.Parse("@HauhauCS catalog"), local, Cache(), CancellationToken.None);
        Assert.Equal("HauhauCS/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF", Assert.Single(owner).Id);
        Assert.Single(stub.Requests);

        stub.Requests.Clear();
        var excluded = await hub.CatalogFillAsync([], HfSearch.Parse("-qwen catalog"), local, Cache(), CancellationToken.None);
        Assert.Equal("unsloth/gemma-4-12b-it-GGUF", Assert.Single(excluded).Id);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task CatalogFill_AFailedRead_IsSkipped_TheRestLand()
    {
        var local = new HfLocal([CatalogModel("gone", "a/gone-GGUF"), CatalogModel("here", "a/here-GGUF")], _ => false);
        var stub = MapRepo(new StubHttpMessageHandler().Map(RepoUrl("a/gone-GGUF"), HttpStatusCode.NotFound, ""), "a/here-GGUF");
        using var hub = Hub(stub);
        var cache = Cache();
        var merged = await hub.CatalogFillAsync([], HfSearch.Parse("catalog"), local, cache, CancellationToken.None);
        Assert.Equal("a/here-GGUF", Assert.Single(merged).Id);
        Assert.False(cache.ContainsKey("a/gone-GGUF"));
    }

    /// <summary>
    /// Six catalog repos, four read at once: the first answers with <paramref name="first"/> once the fourth has started (so all four are under
    /// way), the other three after a while; the last two then find the fill stopped.
    /// </summary>
    private static async Task<(int Requests, IReadOnlyList<HfRepo> Merged, IReadOnlyList<string> Ids)> StoppedFillAsync(Func<HttpResponseMessage> first)
    {
        var ids = Enumerable.Range(1, 6).Select(i => "a/m" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-GGUF").ToList();
        var local = new HfLocal([.. ids.Select(id => CatalogModel(id, id))], _ => false);
        var fourth = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stub = new StubHttpMessageHandler().Map(RepoUrl(ids[0]), async (_, token) =>
        {
            await fourth.Task.WaitAsync(token);
            return first();
        });
        foreach (string id in ids.Skip(1))
        {
            stub.Map(RepoUrl(id), async (_, token) =>
            {
                if (id == ids[3])
                {
                    fourth.TrySetResult();
                }

                await Task.Delay(300, token);
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, HfTestData.RepoJson(id, ["x-Q4_K_M.gguf"]));
            });
        }

        using var hub = Hub(stub);
        var merged = await hub.CatalogFillAsync([], HfSearch.Parse("catalog"), local, Cache(), CancellationToken.None);
        return (stub.Requests.Count, merged, ids);
    }

    [Fact]
    public async Task CatalogFill_A429_StartsNoMoreReads_WhatWasReadStillLands()
    {
        var (requests, merged, ids) = await StoppedFillAsync(() => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        Assert.Equal(4, requests);
        Assert.Equal(ids.Skip(1).Take(3), merged.Select(r => r.Id));
    }

    [Fact]
    public async Task CatalogFill_ARefusal_StartsNoMoreReads()
    {
        var refusal = new NetworkRefusedException("huggingface.co", NetworkRefusal.Internet);
        var (requests, merged, _) = await StoppedFillAsync(() => throw refusal);
        Assert.Equal(4, requests);
        Assert.Equal(3, merged.Count);
    }

    [Fact]
    public async Task CatalogFill_ACancel_Propagates()
    {
        var local = new HfLocal([CatalogModel("m", "a/m-GGUF")], _ => false);
        var stub = new StubHttpMessageHandler().Map(RepoUrl("a/m-GGUF"), async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var hub = Hub(stub);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => hub.CatalogFillAsync([], HfSearch.Parse("catalog"), local, Cache(), cancel.Token));
    }

    // ── Header paths and the wait (2026-12-08, review fixes #106 and #122) ──

    [Fact]
    public async Task AHeaderPath_WithDotsInAName_IsRead_ADotSegment_IsRefusedWithItsOwnSentence()
    {
        var head = HfTestData.Qwen35().Bytes();
        var stub = new StubHttpMessageHandler().Map("https://huggingface.co/a/b/resolve/main/Model..Q4_K_M.gguf", (_, _) =>
            Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.PartialContent, head, "application/octet-stream")));
        using var hub = Hub(stub);
        Assert.True((await hub.HeaderAsync("a/b", "Model..Q4_K_M.gguf", CancellationToken.None)).Ok);

        foreach (string path in new[] { "../b.gguf", "Q4/../b.gguf", "./b.gguf", "Q4/.", " " })
        {
            var refused = await hub.HeaderAsync("a/b", path, CancellationToken.None);
            Assert.Equal(HfFailure.BadId, refused.Failure);
            Assert.Equal(HfText.BadPath, hub.Sentence(refused));
        }

        Assert.Single(stub.Requests);
        Assert.Equal(HfText.BadId, hub.Sentence(await hub.HeaderAsync("no-slash", "b.gguf", CancellationToken.None)));
    }

    [Fact]
    public void RetrySeconds_ASignedWait_IsNoWait()
    {
        using var negative = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        negative.Headers.TryAddWithoutValidation("RateLimit", "\"api\";r=0;t=-5");
        Assert.Null(HfHub.RetrySeconds(negative));

        using var plus = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        plus.Headers.TryAddWithoutValidation("RateLimit", "\"api\";r=0;t=+5");
        Assert.Null(HfHub.RetrySeconds(plus));

        using var fine = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        fine.Headers.TryAddWithoutValidation("RateLimit", "\"api\";r=0;t=7");
        Assert.Equal(7, HfHub.RetrySeconds(fine));
    }

    [Fact]
    public async Task RepoAt_ReadsTheRepoAtItsCommit_AndRefusesARevisionThatIsntOne()
    {
        const string commit = "0314792d7f1f7e229411f620751375812bb9faf2";
        var stub = new StubHttpMessageHandler().Map(Api + "/unsloth/gemma-4-E2B-it-GGUF/revision/" + commit, HttpStatusCode.OK,
            HfTestData.RepoJson("unsloth/gemma-4-E2B-it-GGUF", ["mmproj-BF16.gguf"]));
        using var hub = Hub(stub);

        var read = await hub.RepoAtAsync("unsloth/gemma-4-E2B-it-GGUF", commit.ToUpperInvariant(), CancellationToken.None);

        Assert.True(read.Ok);
        Assert.Equal(Api + "/unsloth/gemma-4-E2B-it-GGUF/revision/" + commit + "?blobs=true", Assert.Single(stub.Requests).Uri.AbsoluteUri);
        Assert.Equal(HfFailure.BadId, (await hub.RepoAtAsync("unsloth/gemma-4-E2B-it-GGUF", "main", CancellationToken.None)).Failure);
    }
}

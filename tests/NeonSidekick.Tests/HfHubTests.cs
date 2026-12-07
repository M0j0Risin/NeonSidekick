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

    [Fact]
    public async Task Search_AsksTheApi_AndReadsTheRepos()
    {
        var stub = new StubHttpMessageHandler().Map(Api, HttpStatusCode.OK, "[" + HfTestData.RepoJson("unsloth/Qwen3-8B-GGUF", ["Qwen3-8B-Q4_K_M.gguf"]) + "]");
        using var hub = Hub(stub);
        var outcome = await hub.SearchAsync(HfSearch.Parse("qwen"), "trendingScore", ggufOnly: true, null, CancellationToken.None);
        Assert.True(outcome.Ok);
        Assert.Equal("unsloth/Qwen3-8B-GGUF", Assert.Single(outcome.Value!).Id);
        Assert.StartsWith(Api + "?search=qwen&filter=gguf&sort=trendingScore", stub.Requests[0].Uri.AbsoluteUri);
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
        Assert.Equal("bytes=0-65535", range);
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
        await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, null, CancellationToken.None);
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
        Assert.Equal(HfText.GatedCard, hub.Sentence(card));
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
        var outcome = await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, null, CancellationToken.None);
        Assert.Equal(HfFailure.RateLimited, outcome.Failure);
        Assert.Equal(42, outcome.RetrySeconds);
        Assert.Equal(HfText.RateLimited(42, keySet: false), hub.Sentence(outcome));
    }

    [Fact]
    public async Task A429_WithoutAWait_StillSaysSo()
    {
        var stub = new StubHttpMessageHandler().Map(Api, HttpStatusCode.TooManyRequests, "");
        using var hub = Hub(stub, key: "hf_x");
        var outcome = await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, null, CancellationToken.None);
        Assert.Null(outcome.RetrySeconds);
        Assert.Equal(HfText.RateLimited(null, keySet: true), hub.Sentence(outcome));
    }

    [Fact]
    public async Task ARefusal_PassesItsOwnSentence()
    {
        var refusal = new NetworkRefusedException("huggingface.co", NetworkRefusal.Internet);
        var stub = new StubHttpMessageHandler().Map(Api, (_, _) => throw refusal);
        using var hub = Hub(stub);
        var outcome = await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, null, CancellationToken.None);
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
        var outcome = await hub.SearchAsync(HfQuery.Empty, "downloads", ggufOnly: true, null, CancellationToken.None);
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
            .Map("https://huggingface.co/g/missing/raw/main/README.md", (_, _) => Unauthorized(code: "RepoNotFound"))
            .Map("https://huggingface.co/g/bare/raw/main/README.md", (_, _) => Unauthorized());
        using var hub = Hub(stub, key: "hf_good");
        Assert.Equal(HfFailure.NotFound, (await hub.RepoAsync("a/missing", CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.KeyRefused, (await hub.RepoAsync("a/stale", CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.NotFound, (await hub.RepoAsync("a/bare", CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.Gated, (await hub.CardAsync("g/gated", CancellationToken.None)).Failure);
        Assert.Equal(HfFailure.NotFound, (await hub.CardAsync("g/missing", CancellationToken.None)).Failure);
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
        var search = await anonymous.SearchAsync(HfSearch.Parse("qwen"), "trendingScore", ggufOnly: true, null, CancellationToken.None);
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
}

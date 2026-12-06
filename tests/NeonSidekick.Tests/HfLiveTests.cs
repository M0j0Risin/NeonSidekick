using NeonSidekick.HuggingFace;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// The real Hugging Face API (2026-12-05), so a field renamed on its side shows up: a search, a repo's sizes, its quants and a 64 KB header read.
/// Local only (<c>NEONSIDEKICK_TEST_HF=1</c>): CI's runners share an IP's anonymous limit. A 429 skips rather than fails.
/// </summary>
public sealed class HfLiveTests
{
    [LiveHuggingFaceFact]
    public async Task SearchRepoQuantsAndHeader_ReadAsExpected()
    {
        using var hub = new HfHub(WebHttp.Create(new LanPolicy(() => NetworkReach.Internet)), () => null);
        var search = await hub.SearchAsync(HfSearch.Parse("@unsloth qwen"), "downloads", ggufOnly: true, null, CancellationToken.None);
        if (search.Failure == HfFailure.RateLimited)
        {
            return;
        }

        Assert.True(search.Ok, hub.Sentence(search));
        var first = search.Value!.First(r => r.Quants.Quants.Count > 0);
        Assert.Equal("unsloth", first.Owner);
        Assert.NotNull(first.Params);

        var repo = await hub.RepoAsync(first.Id, CancellationToken.None);
        Assert.True(repo.Ok, hub.Sentence(repo, first.Id));
        Assert.All(repo.Value!.Quants.Quants, q => Assert.NotNull(q.Bytes));

        var smallest = repo.Value.Quants.Quants[0];
        var header = await hub.HeaderAsync(first.Id, smallest.Paths[0], CancellationToken.None);
        Assert.True(header.Ok, hub.Sentence(header));
        Assert.False(string.IsNullOrEmpty(header.Value!.Architecture));

        if (repo.Value.BaseModel is { } baseModel)
        {
            var quants = await hub.QuantsOfAsync(baseModel, CancellationToken.None);
            Assert.True(quants.Ok, hub.Sentence(quants));
            Assert.NotEmpty(quants.Value!);
        }
    }
}

/// <summary>Runs only with <c>NEONSIDEKICK_TEST_HF=1</c> (2026-12-05): a local gate, never CI.</summary>
public sealed class LiveHuggingFaceFactAttribute : FactAttribute
{
    public const string Variable = "NEONSIDEKICK_TEST_HF";

    public LiveHuggingFaceFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(Variable)?.Trim() != "1")
        {
            Skip = $"{Variable} is not 1.";
        }
    }
}

using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary><c>/hf</c>'s search language (2026-12-05): every kind of word, the local filter, the server query and the reading line.</summary>
public sealed class HfSearchTests
{
    [Fact]
    public void Parse_ReadsEveryKindOfWord()
    {
        var q = HfSearch.Parse("Qwen -abliterated @unsloth q5_k_m IQ3 fits vision tools uncensored drafter 128k+ open 27b");
        Assert.Equal(["qwen"], q.Words);
        Assert.Equal(["abliterated"], q.Excludes);
        Assert.Equal("unsloth", q.Owner);
        Assert.Equal(["Q5_K_M", "IQ3"], q.Quants);
        Assert.True(q.Fits && q.Vision && q.Tools && q.Uncensored && q.Drafter && q.Open);
        Assert.Equal(128 * 1024, q.MinContext);
        Assert.Equal((long)(27e9 * 0.9), q.MinParams);
        Assert.Equal((long)Math.Ceiling(27e9 * 1.1), q.MaxParams);
        Assert.True(q.AppliesLocally);
    }

    [Fact]
    public void Parse_AQuotedWord_IsAlwaysPlain()
    {
        var q = HfSearch.Parse("\"fits\" \"open coder\"");
        Assert.Equal(["fits", "open", "coder"], q.Words);
        Assert.False(q.Fits);
        Assert.False(q.Open);
    }

    [Theory]
    [InlineData("<32b", null, 32_000_000_000L)]
    [InlineData(">7b", 7_000_000_000L, null)]
    [InlineData("20-40b", 20_000_000_000L, 40_000_000_000L)]
    [InlineData("1m+", null, null)]
    public void Parse_Sizes(string word, long? min, long? max)
    {
        var q = HfSearch.Parse(word);
        Assert.Equal(min, q.MinParams);
        Assert.Equal(max, q.MaxParams);
    }

    [Fact]
    public void Matches_WordsInAnyOrder_AndTheSlashForm()
    {
        var repo = HfTestData.Repo("unsloth/Qwen3-8B-GGUF");
        Assert.True(HfSearch.Matches(HfSearch.Parse("unsloth qwen"), repo));
        Assert.True(HfSearch.Matches(HfSearch.Parse("qwen unsloth"), repo));
        Assert.True(HfSearch.Matches(HfSearch.Parse("unsloth/qwen"), repo));
        Assert.False(HfSearch.Matches(HfSearch.Parse("qwen -unsloth"), repo));
        Assert.False(HfSearch.Matches(HfSearch.Parse("@bartowski"), repo));
    }

    [Fact]
    public void Matches_AQuantWord_ByPrefixAtTheUnderscore_PastUd()
    {
        var repo = HfTestData.Repo("unsloth/X-GGUF", [new HfFile("X-UD-Q5_K_XL.gguf", 1), new HfFile("X-Q8_0.gguf", 1)]);
        Assert.True(HfSearch.Matches(HfSearch.Parse("Q5"), repo));
        Assert.True(HfSearch.Matches(HfSearch.Parse("q8_0"), repo));
        Assert.False(HfSearch.Matches(HfSearch.Parse("Q4"), repo));
        Assert.True(HfSearch.Matches(HfSearch.Parse("Q4 Q8"), repo));   // several: any of them
    }

    [Fact]
    public void Matches_ASizeWord_LeavesOutARepoWithNoCount()
    {
        Assert.False(HfSearch.Matches(HfSearch.Parse("27b"), HfTestData.Repo("a/b", parameters: null)));
        Assert.True(HfSearch.Matches(HfSearch.Parse("27b"), HfTestData.Repo("a/b", parameters: 27_300_000_000)));
    }

    [Fact]
    public void Matches_Fits_UsesTheLocalCheck_AndNothingWithoutOne()
    {
        var repo = HfTestData.Repo("a/b");
        Assert.True(HfSearch.Matches(HfSearch.Parse("fits"), repo, fits: null));
        Assert.False(HfSearch.Matches(HfSearch.Parse("fits"), repo, fits: _ => false));
    }

    [Fact]
    public void ServerQuery_SendsPlainIntegers_For500m()
    {
        var url = HfSearch.ServerQuery(HfSearch.Parse("500m"), "trendingScore", ggufOnly: true).AbsoluteUri;
        Assert.Contains("num_parameters=min%3A450000000%2Cmax%3A550000000", url);
        Assert.Contains("filter=gguf", url);
        Assert.Contains("sort=trendingScore&direction=-1&limit=50", url);
        Assert.Contains("expand%5B%5D=siblings", url);
    }

    [Fact]
    public void ServerQuery_Fits_CapsTheMaximum_AndAsksFor100()
    {
        var url = HfSearch.ServerQuery(HfSearch.Parse("@unsloth qwen fits"), "downloads", ggufOnly: false, fitsCeiling: 60_000_000_000).AbsoluteUri;
        Assert.Contains("search=qwen", url);
        Assert.Contains("author=unsloth", url);
        Assert.Contains("num_parameters=max%3A60000000000", url);
        Assert.DoesNotContain("filter=gguf", url);
        Assert.Contains("limit=100", url);
    }

    [Fact]
    public void Reading_IsEmptyForPlainWords_AndSaysHowKeywordsWereRead()
    {
        Assert.Equal("", HfSearch.Reading(HfSearch.Parse("qwen coder"), "31.5 GiB"));
        string reading = HfSearch.Reading(HfSearch.Parse("qwen fits vision"), "31.5 GiB");
        Assert.Contains("words qwen", reading);
        Assert.Contains("fits (31.5 GiB)", reading);
        Assert.Contains(HfText.FitsNoMarks, HfSearch.Reading(HfSearch.Parse("fits"), null));
    }

    [Fact]
    public void TheSorts_AreTheWireNames_TrendingFirst()
    {
        Assert.Equal(
            [("trending", "trendingScore"), ("downloads", "downloads"), ("likes", "likes"), ("new", "createdAt"), ("updated", "lastModified")],
            HfText.Sorts);
    }
}

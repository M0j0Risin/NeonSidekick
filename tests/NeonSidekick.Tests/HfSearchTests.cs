using NeonSidekick.HuggingFace;
using NeonSidekick.EmbeddedLlm;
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
        Assert.True(HfSearch.Matches(HfSearch.Parse("fits"), repo, mark: null));
        Assert.False(HfSearch.Matches(HfSearch.Parse("fits"), repo, mark: _ => FitMark.WontFit));
        Assert.True(HfSearch.Matches(HfSearch.Parse("fits"), repo, mark: _ => FitMark.Fits));
    }

    [Fact]
    public void TheFitWords_AreOrd_TheRestAnded_TermsTheOppositeOfOpen()
    {
        // 2026-12-06, the legend's filters: any lit fit word's mark passes; the rest still must hold.
        var repo = HfTestData.Repo("a/b", license: "gemma");
        var query = HfSearch.Parse("fits smallctx");
        Assert.True(HfSearch.Matches(query, repo, _ => FitMark.SmallContext));
        Assert.True(HfSearch.Matches(query, repo, _ => FitMark.Fits));
        Assert.False(HfSearch.Matches(query, repo, _ => FitMark.PartlyCpu));
        Assert.False(HfSearch.Matches(HfSearch.Parse("fits vision"), repo, _ => FitMark.Fits));   // no mmproj: no vision
        Assert.True(HfSearch.Matches(HfSearch.Parse("terms"), repo));
        Assert.False(HfSearch.Matches(HfSearch.Parse("terms"), HfTestData.Repo("a/b", license: "mit")));
        Assert.False(HfSearch.Matches(HfSearch.Parse("gated"), repo with { Gated = false }));
        Assert.True(HfSearch.Matches(HfSearch.Parse("gated"), repo with { Gated = true }));
    }

    [Fact]
    public void TheCeiling_OnlyForFitsAndSmallctx()
    {
        Assert.True(HfSearch.Parse("fits").WantsCeiling);
        Assert.True(HfSearch.Parse("smallctx").WantsCeiling);
        Assert.False(HfSearch.Parse("fits nofit").WantsCeiling);
        Assert.False(HfSearch.Parse("cpu").WantsCeiling);
        Assert.Contains("max%3A", HfSearch.ServerQuery(HfSearch.Parse("smallctx"), "trendingScore", true, 30_000_000_000).AbsoluteUri);
        Assert.DoesNotContain("num_parameters", HfSearch.ServerQuery(HfSearch.Parse("nofit"), "trendingScore", true, 30_000_000_000).AbsoluteUri);
        Assert.NotEqual(HfSearch.ServerKey(HfSearch.Parse("fits")), HfSearch.ServerKey(HfSearch.Parse("fits nofit")));
    }

    [Fact]
    public void Reading_JoinsTheFitWordsWithOr_AndNamesTermsAndGated()
    {
        string reading = HfSearch.Reading(HfSearch.Parse("fits smallctx"), "31.5 GiB");
        Assert.Contains("✅ fits or ⚠️ small context only (31.5 GiB)", reading);
        Assert.Equal("⚖️ license terms · 🔒 gated", HfSearch.Reading(HfSearch.Parse("terms gated"), null));
        Assert.Equal(HfText.FitsNoMarks, HfSearch.Reading(HfSearch.Parse("cpu"), null));
        Assert.Equal("fit marks: none here", HfText.FitsNoMarks);
    }

    [Theory]
    [InlineData("", "vision", "vision")]
    [InlineData("qwen", "vision", "qwen vision")]
    [InlineData("qwen ", "vision", "qwen vision")]
    [InlineData("qwen vision", "vision", "qwen")]
    [InlineData("vision qwen", "VISION", "qwen")]
    [InlineData("a vision b", "vision", "a b")]
    [InlineData("\"vision\" -vision", "vision", "\"vision\" -vision vision")]
    public void Toggle_AddsOrTakesOutTheBareWord_LeavingQuotesAndExclusions(string text, string word, string expected) =>
        Assert.Equal(expected, HfSearch.Toggle(text, word));

    [Fact]
    public void Toggle_RoundTrips_AndLitFollowsTypedWords()
    {
        Assert.Equal("qwen", HfSearch.Toggle(HfSearch.Toggle("qwen", "gated"), "gated"));
        Assert.Equal(new HashSet<string> { "fits", "tools", "terms" }, HfSearch.Lit(HfSearch.Parse("qwen fits tools terms")));
        Assert.Equal([(0, 4), (5, 5), (11, 2)], HfSearch.Spans("qwen \"a b\" -x"));
    }

    [Fact]
    public void QuantMarked_ReadsTheBareLabel()
    {
        // Review #58: UD-Q4_K_XL is named by Q4, as the list's filter reads it.
        var repo = HfTestData.Repo("a/b", files: [new HfFile("b-UD-Q4_K_XL.gguf", 1)]);
        var quant = repo.Quants.Quants[0];
        Assert.True(HfSearch.QuantMarked(HfSearch.Parse("Q4"), quant));
        Assert.False(HfSearch.QuantMarked(HfSearch.Parse("Q5"), quant));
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

    [Fact]
    public void Parse_AHugeContextOrSize_NeverThrows_OrGoesNegative()
    {
        // Review #1: "99999999999999999999k+" overflowed long.Parse and crashed the app from the pane.
        var context = HfSearch.Parse("99999999999999999999k+");
        Assert.Null(context.MinContext);
        Assert.Contains("99999999999999999999k+", context.Words);
        Assert.Equal(9_999_999L * 1024, HfSearch.Parse("9999999k+").MinContext);

        var size = HfSearch.Parse("99999999999999999999b");
        Assert.True(size.MinParams > 0 && size.MaxParams > 0);
        Assert.True(HfSearch.Parse("<99999999999999999999b").MaxParams > 0);
    }
}

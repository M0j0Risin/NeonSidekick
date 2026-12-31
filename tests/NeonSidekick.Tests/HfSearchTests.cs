using NeonSidekick.HuggingFace;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary><c>/hf</c>'s search language (2026-12-05): every kind of word, the local filter, the server query and the reading line.</summary>
public sealed class HfSearchTests
{
    /// <summary>
    /// Review #17 (2026-12-08): a quoted exclusion's quotes are gone. It is one phrase (2026-12-11, review #21): a repo goes only when its id holds
    /// every word of it, and the reading quotes it.
    /// </summary>
    [Fact]
    public void Parse_AQuotedExclusion_IsOnePhrase()
    {
        var q = HfSearch.Parse("qwen -\"abliterated uncensored\"");
        Assert.Equal(["abliterated uncensored"], q.Excludes);
        Assert.Equal(["qwen"], q.Words);
        Assert.True(HfSearch.IdMatches(HfSearch.Parse("qwen -\"qwen coder\""), "Qwen/Qwen3-8B"));
        Assert.False(HfSearch.IdMatches(HfSearch.Parse("qwen -\"qwen coder\""), "Qwen/Qwen3-Coder-30B"));
        Assert.False(HfSearch.IdMatches(HfSearch.Parse("qwen -coder"), "Qwen/Qwen3-Coder-30B"));
        Assert.Empty(HfSearch.Parse("qwen -\"  \"").Excludes);
        Assert.Equal("not \"qwen coder\"", HfText.ReadingNot("qwen coder"));
        Assert.Equal("not coder", HfText.ReadingNot("coder"));
    }

    /// <summary>Review #63 (2026-12-08): the unit is picked after the rounding, so no 1024k and no 1000 KB.</summary>
    [Fact]
    public void ContextAndSize_PickTheUnitAfterRounding()
    {
        Assert.Equal("1M", HfRepo.ContextLabel(1_048_575));
        Assert.Equal("128k", HfRepo.ContextLabel(131_072));
        Assert.Equal("40k", HfRepo.ContextLabel(40_960));
        Assert.Equal("1.5M", HfRepo.ContextLabel(1_572_864));
        Assert.Equal("24 KB", HfText.Size(24_000));
        Assert.Equal("1.0 MB", HfText.Size(999_600));
        Assert.Equal("1.0 GB", HfText.Size(999_970_000));
    }

    [Fact]
    public void Parse_ReadsEveryKindOfWord()
    {
        var q = HfSearch.Parse("Qwen -abliterated @unsloth q5_k_m IQ3 vision tools uncensored drafter 128k+ open 27b");
        Assert.Equal(["qwen"], q.Words);
        Assert.Equal(["abliterated"], q.Excludes);
        Assert.Equal("unsloth", q.Owner);
        Assert.Equal(["Q5_K_M", "IQ3"], q.Quants);
        // 2026-12-06: a known owner in the Hub's case, else as typed.
        Assert.Equal("HauhauCS", HfSearch.Parse("@hauhaucs").Owner);
        Assert.Equal("SomeoneElse", HfSearch.Parse("@SomeoneElse").Owner);
        Assert.Contains("author=HauhauCS", HfSearch.ServerQuery(HfSearch.Parse("@hauhaucs"), "trendingScore", true).AbsoluteUri);
        Assert.True(q.Vision && q.Tools && q.Uncensored && q.Drafter && q.Open);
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
    public void FitsNofitSmallctxCpuTerms_ArePlainWords()
    {
        // smallctx, cpu and terms since 2026-12-06; fits and nofit since 2026-12-07 (the user's call: the list's fit went).
        var repo = HfTestData.Repo("a/b", license: "gemma");
        foreach (string word in new[] { "fits", "nofit", "smallctx", "cpu", "terms" })
        {
            Assert.Equal([word], HfSearch.Parse(word).Words);
            Assert.False(HfSearch.Matches(HfSearch.Parse(word), repo));
            Assert.True(HfSearch.Matches(HfSearch.Parse(word), HfTestData.Repo("a/b-" + word + "-GGUF")));
        }

        Assert.False(HfSearch.Matches(HfSearch.Parse("gated"), repo with { Gated = false }));
        Assert.True(HfSearch.Matches(HfSearch.Parse("gated"), repo with { Gated = true }));
    }

    [Fact]
    public void CatalogAndInstalled_FilterOnThisPcsCatalog_NothingWithoutOne()
    {
        // 2026-12-06, the user's ask: 📦 and ✓ as filters, AND'd.
        var model = NeonSidekick.EmbeddedLlm.EmbeddedModelCatalog.Models[0];
        var inCatalog = HfTestData.Repo(model.Repository);
        var outside = HfTestData.Repo("a/b");
        var local = new HfLocal([model], _ => false);
        var installedHere = new HfLocal([model], _ => true);
        var catalog = HfSearch.Parse("catalog");
        var installed = HfSearch.Parse("installed");
        Assert.True(catalog.Catalog && catalog.AppliesLocally && installed.Installed && installed.AppliesLocally);
        Assert.Equal(new HashSet<string> { "catalog", "installed" }, HfSearch.Lit(HfSearch.Parse("catalog installed")));
        Assert.True(HfSearch.Matches(catalog, inCatalog, local));
        Assert.False(HfSearch.Matches(catalog, outside, local));
        Assert.False(HfSearch.Matches(installed, inCatalog, local));
        Assert.True(HfSearch.Matches(installed, inCatalog, installedHere));
        Assert.False(HfSearch.Matches(installed, outside, null));   // no embedded service: nothing matches (2026-12-07, review #17)
        Assert.False(HfSearch.Matches(catalog, outside, null));
        Assert.Equal("📦 catalog · ✓ installed", HfSearch.Reading(HfSearch.Parse("catalog installed")));
    }

    [Fact]
    public void Reading_NamesGated()
    {
        Assert.Equal("🔒 gated", HfSearch.Reading(HfSearch.Parse("gated")));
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
        Assert.Equal(new HashSet<string> { "tools" }, HfSearch.Lit(HfSearch.Parse("qwen fits tools terms")));   // fits a plain word since 2026-12-07
        Assert.Equal([(0, 4), (5, 5), (11, 2)], HfSearch.Spans("qwen \"a b\" -x"));
    }

    /// <summary><c>sort:</c> (2026-12-30, the user's ask): each sort by its title, case ignored, anywhere, the last one winning; quoted it is a plain word.</summary>
    [Fact]
    public void Parse_ASort_IsTheOrder_NeverAnIdWord()
    {
        foreach (var (title, wire) in HfText.Sorts)
        {
            var query = HfSearch.Parse("qwen SORT:" + title.ToUpperInvariant() + " vision");
            Assert.Equal((title, null, (title, wire)), (query.Sort, query.BadSort, query.SortInForce));
            Assert.Equal(["qwen"], query.Words);
        }

        Assert.Equal("likes", HfSearch.Parse("sort:repo sort:foo sort:likes").Sort);
        Assert.Null(HfSearch.Parse("sort:repo sort:foo sort:likes").BadSort);
        Assert.Equal(("downloads", "downloads"), HfSearch.Parse("qwen").SortInForce);
        var quoted = HfSearch.Parse("\"sort:repo\"");
        Assert.Null(quoted.Sort);
        Assert.Equal(["sort:repo"], quoted.Words);

        var good = HfSearch.Parse("qwen sort:repo");
        Assert.False(good.AppliesLocally);
        Assert.Equal("", HfSearch.Reading(good));   // "sorted by repo" says it
    }

    /// <summary>An unknown sort is said, the order the default's, never sent as a name; an unfinished <c>sort:</c> says nothing (2026-12-30).</summary>
    [Fact]
    public void Parse_AnUnknownSort_IsRead_AnUnfinishedOneIsNone()
    {
        var bad = HfSearch.Parse("sort:repo sort:Foo");
        Assert.Equal((null, "foo", "downloads"), (bad.Sort, bad.BadSort, bad.SortInForce.Title));
        Assert.Empty(bad.Words);
        Assert.Equal("no sort \"foo\"", HfSearch.Reading(bad));
        Assert.DoesNotContain("search=", HfSearch.ServerQuery(bad, "downloads", ggufOnly: true).AbsoluteUri);

        var bare = HfSearch.Parse("qwen sort:");
        Assert.Equal((null, null), (bare.Sort, bare.BadSort));
        Assert.Equal(["qwen"], bare.Words);
        Assert.Equal("", HfSearch.Reading(bare));
    }

    [Theory]
    [InlineData("", "sort:repo")]
    [InlineData("qwen", "qwen sort:repo")]
    [InlineData("qwen ", "qwen sort:repo")]
    [InlineData("qwen sort:likes vision", "qwen sort:repo vision")]
    [InlineData("sort:likes qwen Sort:new vision", "qwen sort:repo vision")]
    [InlineData("\"sort:likes\" sort:", "\"sort:likes\" sort:repo")]
    [InlineData("sort:foo", "sort:repo")]
    public void WithSort_ReplacesTheWordInPlace_OrAddsIt(string text, string expected) =>
        Assert.Equal(expected, HfSearch.WithSort(text, "repo"));

    /// <summary><c>aligned</c> (2026-12-30, the user's word): the repos without the mark, by id and tags; <c>-uncensored</c> the same, the last of the two winning.</summary>
    [Fact]
    public void Aligned_LeavesOutEveryMarkedRepo_WhateverItsName()
    {
        var plain = HfTestData.Repo("a/Qwen-GGUF");
        var abliterated = HfTestData.Repo("b/Qwen-abliterated-GGUF");
        var tagged = HfTestData.Repo("c/Qwen-GGUF", tags: ["uncensored"]);
        foreach (string text in new[] { "aligned", "-uncensored", "ALIGNED", "uncensored aligned", "-aligned -uncensored" })
        {
            var query = HfSearch.Parse(text);
            Assert.Equal((true, false, true), (query.Aligned, query.Uncensored, query.AppliesLocally));
            Assert.Empty(query.Excludes);
            Assert.Equal([plain], new[] { plain, abliterated, tagged }.Where(r => HfSearch.Matches(query, r)));
            Assert.Equal("⛓️ aligned", HfSearch.Reading(query));
            Assert.Equal(new HashSet<string> { "aligned" }, HfSearch.Lit(query));
        }

        foreach (string text in new[] { "-aligned", "aligned uncensored" })
        {
            var query = HfSearch.Parse(text);
            Assert.Equal([abliterated, tagged], new[] { plain, abliterated, tagged }.Where(r => HfSearch.Matches(query, r)));
            Assert.Equal("⛓️‍💥 uncensored", HfSearch.Reading(query));   // the word's own title, never the button's 🌗 all
        }

        Assert.Equal(["aligned"], HfSearch.Parse("\"aligned\"").Words);
    }

    /// <summary>
    /// A <c>-</c> before a filter word leaves out the repos that have it, by the property (2026-12-30, the last-15 review's #15: <c>-gated</c> dropped
    /// only ids holding "gated"). The ids here hold none of the words.
    /// </summary>
    [Fact]
    public void AMinusBeforeAFilterWord_LeavesOutWhatHasIt()
    {
        foreach (string word in HfSearch.PropertyWords)
        {
            var query = HfSearch.Parse("qwen -" + word);
            Assert.Equal([word], query.Without);
            Assert.Empty(query.Excludes);
            Assert.True(query.AppliesLocally);
            Assert.Equal("words qwen · not " + word, HfSearch.Reading(query));
            Assert.Empty(HfSearch.Lit(query));   // the legend lights only the plain word
            Assert.DoesNotContain(word, new Uri(HfSearch.ServerQuery(query, "downloads", ggufOnly: true).AbsoluteUri).Query.Replace("expand%5B%5D=gated", "", StringComparison.Ordinal), StringComparison.Ordinal);

            Assert.Empty(HfSearch.Parse("-" + word + " " + word).Without);              // the last typed wins
            Assert.Equal([word], HfSearch.Parse(word + " -" + word.ToUpperInvariant()).Without);
            Assert.Empty(HfSearch.Lit(HfSearch.Parse(word + " -" + word)));
            Assert.Equal([word], HfSearch.Parse("-\"" + word + "\"").Excludes);           // quoted, it's the text
        }

        var plain = HfTestData.Repo("a/Qwen-GGUF", tools: false);
        var gated = plain with { Id = "b/Qwen-GGUF", Gated = true };
        var tools = plain with { Id = "c/Qwen-GGUF", Tools = true };
        Assert.Equal([plain, tools], new[] { plain, gated, tools }.Where(r => HfSearch.Matches(HfSearch.Parse("-gated"), r)));
        Assert.Equal([plain, gated], new[] { plain, gated, tools }.Where(r => HfSearch.Matches(HfSearch.Parse("-tools"), r)));
        Assert.All(new[] { plain, gated, tools }, r => Assert.True(HfSearch.Matches(HfSearch.Parse("-installed -catalog"), r)));   // no embedded service
    }

    [Theory]
    [InlineData("qwen Q4", "qwen Q4 uncensored", "qwen Q4 aligned", "qwen Q4")]
    [InlineData("", "uncensored", "aligned", "")]
    public void StepUncensored_GoesRoundTheThree(string all, string uncensored, string aligned, string back)
    {
        Assert.Equal(uncensored, HfSearch.StepUncensored(all));
        Assert.Equal(aligned, HfSearch.StepUncensored(uncensored));
        Assert.Equal(back, HfSearch.StepUncensored(aligned));
    }

    [Theory]
    [InlineData("qwen uncensored Q4", "qwen aligned Q4")]
    [InlineData("qwen -uncensored Q4", "qwen Q4")]
    [InlineData("-aligned qwen", "aligned qwen")]
    [InlineData("uncensored qwen aligned", "qwen")]
    [InlineData("\"uncensored\"", "\"uncensored\" uncensored")]
    public void StepUncensored_ActsOnTheWordWhereItStands(string text, string expected) =>
        Assert.Equal(expected, HfSearch.StepUncensored(text));

    /// <summary><c>gated</c> goes to the server (2026-12-30: filtered here alone, none of the first 100 repos was gated), on both asks of a drafter kind's search.</summary>
    [Fact]
    public void ServerQuery_Gated_IsAsked_AndAsksAgain()
    {
        static string Url(string text, bool byKind = true) => HfSearch.ServerQuery(HfSearch.Parse(text), "downloads", ggufOnly: true, byKind: byKind).AbsoluteUri;
        Assert.Contains("gated=true", Url("gated"));
        Assert.Contains("gated=true", Url("dflash gated"));
        Assert.Contains("gated=true", Url("dflash gated", byKind: false));
        Assert.All(new[] { "", "qwen", "-gated", "\"gated\"" }, text => Assert.DoesNotContain("gated=true", Url(text)));
        Assert.NotEqual(HfSearch.ServerKey(HfSearch.Parse("vision")), HfSearch.ServerKey(HfSearch.Parse("vision gated")));
        Assert.True(HfSearch.Parse("gated").AppliesLocally);   // the loaded rows still filter at once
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

    /// <summary>A drafter kind beside plain words goes to the server with them, and the search asks again without it (2026-12-14, review #26).</summary>
    [Fact]
    public void ServerQuery_AKindBesidePlainWords_IsSent_AndTheUnnarrowedAskLeavesItOut()
    {
        var query = HfSearch.Parse("qwen3 mtp");
        Assert.Contains("search=qwen3%20mtp&", HfSearch.ServerQuery(query, "trendingScore", ggufOnly: true).AbsoluteUri);
        Assert.Contains("search=qwen3&", HfSearch.ServerQuery(query, "trendingScore", ggufOnly: true, byKind: false).AbsoluteUri);
        Assert.NotEqual(HfSearch.ServerKey(query), HfSearch.ServerKey(HfSearch.Parse("qwen3 dflash")));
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
    public void ServerQuery_Fits_IsAPlainWord_NoCeiling_AndAsksFor50()
    {
        // 2026-12-07 (the user's call): fits is searched for, never a size cap.
        var url = HfSearch.ServerQuery(HfSearch.Parse("@unsloth qwen fits"), "downloads", ggufOnly: false).AbsoluteUri;
        Assert.Contains("search=qwen%20fits", url);
        Assert.Contains("author=unsloth", url);
        Assert.DoesNotContain("num_parameters", url);
        Assert.DoesNotContain("filter=gguf", url);
        Assert.Contains("limit=50", url);
    }

    [Fact]
    public void Reading_IsEmptyForPlainWords_AndSaysHowKeywordsWereRead()
    {
        Assert.Equal("", HfSearch.Reading(HfSearch.Parse("qwen coder")));
        string reading = HfSearch.Reading(HfSearch.Parse("qwen fits vision"));
        Assert.Contains("words qwen fits", reading);   // fits a plain word (2026-12-07)
        Assert.DoesNotContain("fits (", reading);
    }

    [Fact]
    public void TheSorts_AreTheWireNames_DownloadsFirst()
    {
        // Downloads first, the default, since 2026-12-07 (the user's call); trending until then. repo and model last (2026-12-08, P8 Items #4
        // and #5), both asking by downloads and sorted here.
        Assert.Equal(
            [("downloads", "downloads"), ("trending", "trendingScore"), ("likes", "likes"), ("new", "createdAt"), ("updated", "lastModified"),
             ("repo", "downloads"), ("model", "downloads")],
            HfText.Sorts);
        Assert.Equal("downloads", HfText.Sorts[0].Title);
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

    // ── The local sorts and the catalog fill's id test (2026-12-08, P8 Items #1, #4 and #5) ──

    private static HfRepo Dated(string id, long downloads = 0, long likes = 0, int? created = null, int? updated = null) =>
        HfTestData.Repo(id, downloads: downloads, likes: likes) with
        {
            Created = created is { } c ? new DateTimeOffset(2026, 1, c, 0, 0, 0, TimeSpan.Zero) : null,
            Updated = updated is { } u ? new DateTimeOffset(2026, 1, u, 0, 0, 0, TimeSpan.Zero) : null,
        };

    [Fact]
    public void SortLocally_TheServersFields_Descending_ANullDateLast_TrendingAsGiven()
    {
        IReadOnlyList<HfRepo> rows =
        [
            Dated("a/one", downloads: 10, likes: 5, created: 3, updated: null),
            Dated("a/two", downloads: 30, likes: 1, created: null, updated: 9),
            Dated("a/three", downloads: 20, likes: 9, created: 7, updated: 2),
        ];
        Assert.Equal(["a/two", "a/three", "a/one"], HfSearch.SortLocally(rows, "downloads").Select(r => r.Id));
        Assert.Equal(["a/three", "a/one", "a/two"], HfSearch.SortLocally(rows, "likes").Select(r => r.Id));
        Assert.Equal(["a/three", "a/one", "a/two"], HfSearch.SortLocally(rows, "new").Select(r => r.Id));
        Assert.Equal(["a/two", "a/three", "a/one"], HfSearch.SortLocally(rows, "updated").Select(r => r.Id));
        Assert.Equal(["a/one", "a/two", "a/three"], HfSearch.SortLocally(rows, "trending").Select(r => r.Id));

        // Stable: ties keep their order.
        IReadOnlyList<HfRepo> ties = [Dated("a/x", downloads: 5), Dated("a/y", downloads: 5), Dated("a/z", downloads: 5)];
        Assert.Equal(["a/x", "a/y", "a/z"], HfSearch.SortLocally(ties, "downloads").Select(r => r.Id));
    }

    [Fact]
    public void SortLocally_Repo_IsAToZByTheWholeId_CaseIgnored()
    {
        IReadOnlyList<HfRepo> rows =
        [
            Dated("unsloth/Qwen3.8-27B-GGUF"),
            Dated("TrevorJS/Muse-Glimmer-30B-uncensored-GGUF"),
            Dated("esatapedico/Qwen3.8-27B-NVFP4-MTP-GGUF"),
            Dated("HauhauCS/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF"),
        ];
        Assert.Equal(
            ["esatapedico/Qwen3.8-27B-NVFP4-MTP-GGUF", "HauhauCS/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF", "TrevorJS/Muse-Glimmer-30B-uncensored-GGUF",
             "unsloth/Qwen3.8-27B-GGUF"],
            HfSearch.SortLocally(rows, HfText.RepoSort).Select(r => r.Id));
    }

    [Fact]
    public void SortLocally_Model_GroupsOneModelsBuildsAcrossOwners_TheOwnerBreaksATie()
    {
        IReadOnlyList<HfRepo> rows =
        [
            Dated("unsloth/Qwen3.8-27B-GGUF"),
            Dated("TrevorJS/Muse-Glimmer-30B-uncensored-GGUF"),
            Dated("unsloth/Muse-Glimmer-30B-GGUF"),
            Dated("HauhauCS/Gemma-4-E2B-Uncensored-GGUF"),
            Dated("unsloth/gemma-4-12b-it-GGUF"),
            Dated("zeta/Muse-Glimmer-30B-GGUF"),
            Dated("Alpha/Muse-Glimmer-30B-GGUF"),
        ];
        Assert.Equal(
            ["unsloth/gemma-4-12b-it-GGUF", "HauhauCS/Gemma-4-E2B-Uncensored-GGUF", "Alpha/Muse-Glimmer-30B-GGUF", "unsloth/Muse-Glimmer-30B-GGUF",
             "zeta/Muse-Glimmer-30B-GGUF", "TrevorJS/Muse-Glimmer-30B-uncensored-GGUF", "unsloth/Qwen3.8-27B-GGUF"],
            HfSearch.SortLocally(rows, HfText.ModelSort).Select(r => r.Id));
    }

    [Fact]
    public void RepoAndModel_AskTheServerByDownloads()
    {
        foreach (string title in new[] { HfText.RepoSort, HfText.ModelSort })
        {
            string wire = HfText.Sorts.Single(s => s.Title == title).Wire;
            Assert.Contains("sort=downloads&", HfSearch.ServerQuery(HfQuery.Empty, wire, ggufOnly: true).AbsoluteUri);
        }
    }

    [Fact]
    public void IdMatches_TheWords_TheExclusions_AndTheOwner()
    {
        Assert.True(HfSearch.IdMatches(HfSearch.Parse("qwen 27b catalog"), "unsloth/Qwen3.8-27B-GGUF"));   // 27b is a size, applied by Matches
        Assert.True(HfSearch.IdMatches(HfSearch.Parse("qwen catalog"), "unsloth/Qwen3.8-27B-GGUF"));
        Assert.False(HfSearch.IdMatches(HfSearch.Parse("qwen catalog"), "unsloth/gemma-4-12b-it-GGUF"));
        Assert.False(HfSearch.IdMatches(HfSearch.Parse("-qwen"), "unsloth/Qwen3.8-27B-GGUF"));
        Assert.True(HfSearch.IdMatches(HfSearch.Parse("@hauhaucs"), "HauhauCS/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF"));
        Assert.False(HfSearch.IdMatches(HfSearch.Parse("@HauhauCS"), "unsloth/Qwen3.8-27B-GGUF"));
    }

    [Fact]
    public void ServerKey_DiffersWithCatalogOrInstalledOn()
    {
        // gated already asks for 100 repos; catalog then still needs its own search (the fill).
        string gated = HfSearch.ServerKey(HfSearch.Parse("qwen gated"));
        Assert.NotEqual(gated, HfSearch.ServerKey(HfSearch.Parse("qwen gated catalog")));
        Assert.NotEqual(HfSearch.ServerKey(HfSearch.Parse("qwen gated catalog")), HfSearch.ServerKey(HfSearch.Parse("qwen gated installed")));
        Assert.Equal(gated, HfSearch.ServerKey(HfSearch.Parse("qwen gated vision")));
    }

    [Fact]
    public void TheServerQuery_AsksForTheTrendingScore_UnderEverySort()
    {
        // 2026-12-11: listed, the score comes back under any sort, not only the trending one.
        Assert.Contains("trendingScore", HfSearch.Expand);
        Assert.Contains("expand%5B%5D=trendingScore", HfSearch.ServerQuery(HfQuery.Empty, "downloads", true).AbsoluteUri);
    }

    /// <summary>
    /// The drafter kinds (2026-12-12, the user's ask: DFlash as opposed to MTP): each word keeps repos with that kind's file or the kind as a
    /// word of the name; <c>mtp</c> keeps built-in heads and an <c>MTP/</c> folder; several need all; <c>-dflash</c> leaves them out;
    /// <c>"dflash"</c> stays an id word; the first kind goes to the server with the words (2026-12-13, review #6, alone; 2026-12-14, review #26,
    /// beside plain words), the search asking again without it.
    /// </summary>
    [Fact]
    public void DraftKinds_FilterByTheDraftersKind_LocallyOnly()
    {
        var dflashFile = HfTestData.Repo("a/Qwen-27B-GGUF", [new HfFile("Qwen-Q4_K_M.gguf", 1), new HfFile("dflash-Qwen.gguf", 1)]);
        var dflashName = HfTestData.Repo("b/Qwen-27B-DFlash-GGUF", [new HfFile("Qwen-Q4_K_M.gguf", 1)]);
        var versioned = HfTestData.Repo("c/Qwen-27B-MTP-DFlash2", [new HfFile("Qwen-Q4_K_M.gguf", 1)]);
        var builtIn = HfTestData.Repo("d/Qwen-27B-MTP-GGUF", [new HfFile("Qwen-Q4_K_M.gguf", 1)]);
        var folder = HfTestData.Repo("e/Qwen-27B-GGUF", [new HfFile("Qwen-Q4_K_M.gguf", 1), new HfFile("MTP/Qwen-mtp.gguf", 1)]);
        var none = HfTestData.Repo("f/Qwen-27B-GGUF", [new HfFile("Qwen-Q4_K_M.gguf", 1)]);

        Assert.Equal(["dflash"], dflashFile.DraftKinds);
        Assert.Equal(["mtp", "dflash"], versioned.DraftKinds);
        Assert.Equal(["mtp"], builtIn.DraftKinds);
        Assert.Equal(["mtp"], folder.DraftKinds);
        Assert.Empty(none.DraftKinds);
        Assert.True(dflashName.Drafter);   // a kind is a drafter: "drafter dflash" reads as "dflash"

        var dflash = HfSearch.Parse("dflash");
        Assert.Equal(["dflash"], dflash.DraftKinds);
        Assert.Empty(dflash.Words);
        Assert.True(HfSearch.Matches(dflash, dflashFile));
        Assert.True(HfSearch.Matches(dflash, dflashName));
        Assert.True(HfSearch.Matches(dflash, versioned));
        Assert.False(HfSearch.Matches(dflash, builtIn));
        Assert.False(HfSearch.Matches(HfSearch.Parse("mtp"), dflashFile));
        Assert.True(HfSearch.Matches(HfSearch.Parse("mtp"), builtIn));
        Assert.True(HfSearch.Matches(HfSearch.Parse("mtp"), folder));
        Assert.True(HfSearch.Matches(HfSearch.Parse("dflash mtp"), versioned));
        Assert.False(HfSearch.Matches(HfSearch.Parse("dflash mtp"), dflashFile));
        Assert.True(HfSearch.Matches(HfSearch.Parse("drafter dflash"), dflashName));

        var notDflash = HfSearch.Parse("-dflash");
        Assert.Equal(["dflash"], notDflash.ExcludedDraftKinds);
        Assert.Empty(notDflash.Excludes);
        Assert.False(HfSearch.Matches(notDflash, dflashFile));
        Assert.True(HfSearch.Matches(notDflash, builtIn));

        var quoted = HfSearch.Parse("\"dflash\"");
        Assert.Equal(["dflash"], quoted.Words);
        Assert.Empty(quoted.DraftKinds);

        Assert.True(dflash.AppliesLocally);
        Assert.NotEqual(HfSearch.ServerKey(HfSearch.Parse("qwen drafter")), HfSearch.ServerKey(HfSearch.Parse("qwen dflash")));
        Assert.Contains("search=qwen%20dflash", HfSearch.ServerQuery(HfSearch.Parse("qwen dflash"), "downloads", true).AbsoluteUri, StringComparison.Ordinal);
        Assert.DoesNotContain("dflash", HfSearch.ServerQuery(HfSearch.Parse("qwen dflash"), "downloads", true, byKind: false).AbsoluteUri);
        Assert.Equal("words qwen · ⚡ dflash · not mtp", HfSearch.Reading(HfSearch.Parse("qwen dflash -mtp")));

        // A kind alone is sent as the search (2026-12-13, review #6): the 50 most downloaded repos filtered by it gave nothing; -dflash isn't.
        Assert.Contains("search=dflash", HfSearch.ServerQuery(dflash, "downloads", true).AbsoluteUri, StringComparison.Ordinal);
        Assert.NotEqual(HfSearch.ServerKey(HfSearch.Parse("drafter")), HfSearch.ServerKey(dflash));
        Assert.DoesNotContain("search=", HfSearch.ServerQuery(notDflash, "downloads", true).AbsoluteUri, StringComparison.Ordinal);
    }
}

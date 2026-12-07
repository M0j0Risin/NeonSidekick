using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>Quant labels, split joins, side files kept apart and the size estimates (2026-12-05, the Hugging Face plan).</summary>
public sealed class HfQuantsTests
{
    /// <summary>A shared label where one file has nothing after it: that one keeps no tier, the other its own (2026-12-07, review #24).</summary>
    [Fact]
    public void Tiers_OneMemberWithNothingAfter_KeepsNone_TheOtherItsOwn()
    {
        var set = HfQuants.Group([new HfFile("X-NVFP4.gguf", 8), new HfFile("X-NVFP4-ORIG.gguf", 9)]);
        Assert.Equal([null, "ORIG"], set.Quants.Select(q => q.Tier));
    }

    /// <summary>
    /// <c>prism-ml/Ternary-Bonsai-27B-gguf</c>'s files as the Hub lists them (2026-12-07, the user's find): F16, the 2-bit packs (Q2_0 and PQ2_0
    /// need the PrismML fork; Q2_g64 is upstream's), the DSpark drafter in two precisions and two projectors.
    /// </summary>
    internal static IReadOnlyList<HfFile> BonsaiFiles() =>
    [
        new("Ternary-Bonsai-27B-F16.gguf", 53_800_000_000),
        new("Ternary-Bonsai-27B-PQ2_0.gguf", 7_170_000_000),
        new("Ternary-Bonsai-27B-Q2_0.gguf", 7_170_000_000),
        new("Ternary-Bonsai-27B-Q2_g64.gguf", 7_590_000_000),
        new("Ternary-Bonsai-27B-dspark-Q4_1.gguf", 1_900_000_000),
        new("Ternary-Bonsai-27B-dspark-bf16.gguf", 7_300_000_000),
        new("mmproj-Ternary-Bonsai-27B-F16.gguf", 900_000_000),
        new("mmproj-Ternary-Bonsai-27B-Q8_0.gguf", 600_000_000),
        new("README.md", 9_000),
    ];

    [Fact]
    public void ADsparkDrafter_IsADrafter_AndThe2BitPacksAreQuants()
    {
        // 2026-12-07 (the user's find): the dspark files read as Q4_1 and BF16 quants, the 2-bit packs as 21.9 GB of "other".
        var set = HfQuants.Group(BonsaiFiles());
        Assert.Equal(["PQ2_0", "Q2_0", "Q2_G64", "F16"], set.Quants.Select(q => q.Label));
        Assert.Equal(2, set.Drafters.Count);
        Assert.All(set.Drafters, d => Assert.Contains("dspark", d.Path, StringComparison.Ordinal));
        Assert.Equal(["README.md"], set.Other.Select(f => f.Path));
        Assert.Equal("PQ2_0–Q2_G64 · F16", HfQuants.Range(set));
        var repo = HfTestData.Repo("prism-ml/Ternary-Bonsai-27B-gguf", files: BonsaiFiles(), parameters: 27_000_000_000);
        Assert.True(repo.Drafter);
        Assert.Equal(2.125, HfQuants.Bits("Q2_0"));
        Assert.Equal(2.125, HfQuants.Bits("PQ2_0"));
        Assert.Equal(2.25, HfQuants.Bits("q2_g64"));
    }

    [Theory]
    [InlineData("X-Q2_0.gguf", "Q2_0")]
    [InlineData("X-PQ2_0.gguf", "PQ2_0")]   // never Q2_0 inside it
    [InlineData("X-Q2_g64.gguf", "Q2_G64")]
    public void Label_ReadsThe2BitPacks(string path, string label) => Assert.Equal(label, HfQuants.Label(path));

    [Fact]
    public void TheDrafterRule_AndTheTagCandidates_ShareOneSidecarList()
    {
        // 2026-12-07: one list, so the two can't drift apart again.
        foreach (string sidecar in HfQuants.Sidecars)
        {
            string path = "X-" + sidecar + "Q8_0.gguf";
            Assert.True(HfQuants.IsDrafter(path), path);
            Assert.Empty(HfReport.TagCandidates([path]));
        }

        Assert.Equal(["mtp-", "dflash-", "eagle3-", "dspark-"], HfQuants.Sidecars);
        Assert.True(HfQuants.IsDrafter("MTP/X-Q8_0.gguf"));
        Assert.False(HfQuants.IsDrafter("X-Q8_0.gguf"));
    }

    [Fact]
    public void ForkOnlyQuants_NoMark_NeverTheBestFit_AndQ2G64Marked()
    {
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("prism-ml/Ternary-Bonsai-27B-gguf", files: BonsaiFiles(), parameters: 27_000_000_000);
        var quants = fit.Quants(repo);
        Assert.All(quants.Where(q => q.ForkOnly), q => Assert.Null(q.Mark));
        Assert.Equal(["PQ2_0", "Q2_0"], quants.Where(q => q.ForkOnly).Select(q => q.Quant.Label));
        Assert.NotNull(quants.Single(q => q.Quant.Label == "Q2_G64").Mark);
        Assert.Equal("Q2_G64", fit.Best(repo)!.Quant.Label);
        var forkOnly = quants.First(q => q.ForkOnly);
        Assert.Equal((null, null), fit.RowFor(repo, forkOnly, new HfKvShape(1024, 0), 262_144));
        Assert.Equal(["PQ2_0", "Q2_0"], HfQuants.ForkOnly.Order(StringComparer.Ordinal));
        Assert.Equal("needs a llama.cpp fork", HfText.ForkOnlyNote);
        Assert.Contains(HfText.ForkOnlyNote, HfReport.QuantLine(repo, forkOnly, fit, null, null, s => s));
    }

    [Fact]
    public void ARepoOfOnlyForkOnlyQuants_HasNoBestFit_AndHidesUnderTheFitWords()
    {
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("a/only-fork-gguf", files: [new HfFile("X-Q2_0.gguf", 7_170_000_000), new HfFile("X-PQ2_0.gguf", 7_170_000_000)]);
        Assert.Null(fit.Best(repo));
        Assert.Null(fit.BestMark(repo));
        Assert.Equal(("", ""), HfReport.BestParts(null));
        Assert.False(HfSearch.Matches(HfSearch.Parse("fits"), repo, fit.BestMark));
        Assert.False(HfSearch.Matches(HfSearch.Parse("nofit"), repo, fit.BestMark));
        Assert.True(HfSearch.Matches(HfSearch.Parse(""), repo, fit.BestMark));
    }

    [Theory]
    [InlineData("pq2_0", "PQ2_0")]
    [InlineData("q2_0", "Q2_0")]
    [InlineData("q2_g64", "Q2_G64")]
    public void The2BitPacks_AreQuantWords_AndFilterToTheRepo(string word, string label)
    {
        var query = HfSearch.Parse(word);
        Assert.Equal([word.ToUpperInvariant()], query.Quants.Select(q => q.ToUpperInvariant()));
        Assert.Empty(query.Words);
        var bonsai = HfTestData.Repo("prism-ml/Ternary-Bonsai-27B-gguf", files: BonsaiFiles());
        var other = HfTestData.Repo("a/Other-GGUF", files: [new HfFile("X-Q4_K_M.gguf", 5)]);
        Assert.True(HfSearch.Matches(query, bonsai));
        Assert.False(HfSearch.Matches(query, other));
        Assert.Contains(label, HfQuants.Labels(bonsai));
    }

    [Fact]
    public void The2BitFamily_HasItsOwnLegendLine_AfterTheIQuants()
    {
        var set = HfQuants.Group(BonsaiFiles());
        Assert.Equal(["2", "F"], HfQuants.Families(set));
        Assert.Equal("Q2_0/PQ2_0/Q2_G64: 2-bit packs for ternary models; PQ2_0 and Q2_0 need a llama.cpp fork", HfText.QuantFamilies["2"]);
        Assert.Equal(["K", "I", "2", "0", "F"], HfQuants.Families(HfQuants.Group(
            [new HfFile("X-Q4_K_M.gguf", 1), new HfFile("X-IQ3_XXS.gguf", 1), new HfFile("X-Q2_0.gguf", 1), new HfFile("X-Q4_0.gguf", 1), new HfFile("X-F16.gguf", 1)])));
    }

    [Theory]
    [InlineData("Qwen3-8B-Q4_K_M.gguf", "Q4_K_M")]
    [InlineData("Qwen3-8B-UD-Q5_K_XL.gguf", "UD-Q5_K_XL")]
    [InlineData("gpt-oss-20b-MXFP4_MOE.gguf", "MXFP4_MOE")]
    [InlineData("Qwen3-8B-iq3_xxs.gguf", "IQ3_XXS")]
    [InlineData("BF16/Qwen3-8B-BF16-00001-of-00002.gguf", "BF16")]
    [InlineData("Qwen3-8B-Q8_0.gguf", "Q8_0")]
    [InlineData("README.md", null)]
    [InlineData("tokenizer.gguf", null)]
    public void Label_ReadsTheQuant(string path, string? label) => Assert.Equal(label, HfQuants.Label(path));

    [Fact]
    public void Group_JoinsSplitParts_AndKeepsSideFilesApart()
    {
        var set = HfQuants.Group(
        [
            new HfFile("BF16/X-BF16-00001-of-00002.gguf", 10),
            new HfFile("BF16/X-BF16-00002-of-00002.gguf", 6),
            new HfFile("X-Q4_K_M.gguf", 5),
            new HfFile("X.mmproj-Q8_0.gguf", 1),   // mradermacher's naming: never a Q8_0 weight
            new HfFile("mmproj-F16.gguf", 2),
            new HfFile("MTP/mtp-X-Q8_0.gguf", 1),
            new HfFile("imatrix_unsloth.gguf", 1),
            new HfFile("README.md", 1),
        ]);
        Assert.Equal(["Q4_K_M", "BF16"], set.Quants.Select(q => q.Label));
        var bf16 = set.Quants[1];
        Assert.Equal(16, bf16.Bytes);
        Assert.Equal(2, bf16.Paths.Count);
        Assert.Equal("BF16/ (2 parts)", bf16.Shown);
        Assert.Equal(2, set.Mmproj.Count);
        Assert.Single(set.Drafters);
        Assert.Equal(["imatrix_unsloth.gguf", "README.md"], set.Other.Select(f => f.Path));
        Assert.Equal(1, set.MmprojBytes);
    }

    [Fact]
    public void Bits_TheTable_AndAnUnlistedLabelFromItsFamily()
    {
        Assert.Equal(4.85, HfQuants.Bits("Q4_K_M"));
        Assert.Equal(4.85, HfQuants.Bits("UD-Q4_K_M"));
        Assert.Equal(4.85 * HfQuants.UnlistedFactor, HfQuants.Bits("UD-Q4_K_XL")!.Value, 6);
        Assert.Equal(2.96 * HfQuants.UnlistedFactor, HfQuants.Bits("Q2_K_XL")!.Value, 6);   // Q2_K, the family's only one
        Assert.Equal(8.5 * HfQuants.UnlistedFactor, HfQuants.Bits("Q8_K_XL")!.Value, 6);    // Q8_0
        Assert.Null(HfQuants.Bits("Q9_X"));
    }

    [Fact]
    public void Estimate_IsParametersTimesBitsOverEight()
    {
        // 27.32B at Q4_K_M: about 16.6 GB, within 2 % of the live file's size.
        long estimate = HfQuants.Estimate(27_320_000_000, "Q4_K_M")!.Value;
        Assert.InRange(estimate, 16_400_000_000, 16_700_000_000);
        Assert.Equal(2 * HfQuants.Estimate(1_000_000_000, "Q8_0"), HfQuants.Estimate(2_000_000_000, "Q8_0"));
    }

    /// <summary>The nine weight files of a repo whose every quant is NVFP4 (esatapedico's), sized in this order.</summary>
    public static readonly string[] NvfpTiers = ["VERY-LOW", "COMPACT-LOW", "LOW", "MEDIUM", "HIGH", "VERY-HIGH", "HIGHER", "HIGHEST", "ORIG"];

    public static IReadOnlyList<HfFile> NvfpFiles() =>
        NvfpTiers.Select((tier, i) => new HfFile("Qwen3.8-27B-NVFP4-MTP-" + tier + ".gguf", 15_000_000_000 + i * 1_000_000_000L)).ToList();

    [Fact]
    public void Group_ASharedLabel_GetsEachItsTier_FromTheTextAfterIt()
    {
        // 2026-12-06, the user's ask: nine files read NVFP4 nine times. LOW and VERY-LOW both stay whole.
        var set = HfQuants.Group(NvfpFiles());
        Assert.Equal(NvfpTiers, set.Quants.Select(q => q.Tier));
        Assert.Equal("NVFP4 VERY-LOW", set.Quants[0].Title);
        Assert.Equal("NVFP4", set.Quants[0].Label);
        Assert.Equal("NVFP4", HfQuants.Range(set));   // one shared label, not NVFP4–NVFP4

        // A label alone in its repo has none.
        var plain = HfQuants.Group([new HfFile("X-Q4_K_M.gguf", 1), new HfFile("X-Q8_0.gguf", 2)]);
        Assert.All(plain.Quants, q => Assert.Null(q.Tier));
        Assert.Equal("Q4_K_M", plain.Quants[0].Title);
    }

    [Fact]
    public void Group_NothingAfter_TakesTheTextBefore_ElseNone()
    {
        var before = HfQuants.Group([new HfFile("X-Q4_K_M.gguf", 1), new HfFile("X-Instruct-Q4_K_M.gguf", 2)]);
        Assert.Equal([null, "Instruct"], before.Quants.Select(q => q.Tier));

        // The same name in two folders: nothing tells them apart, so no tier.
        var none = HfQuants.Group([new HfFile("a/X-Q4_K_M.gguf", 1), new HfFile("X-Q4_K_M.gguf", 2)]);
        Assert.All(none.Quants, q => Assert.Null(q.Tier));
    }

    [Fact]
    public void Group_ASplitTieredFile_KeepsOneTier_ItsFolderNeverATier()
    {
        var set = HfQuants.Group([
            new HfFile("Q8_0/X-Q8_0-HIGH-00001-of-00002.gguf", 5), new HfFile("Q8_0/X-Q8_0-HIGH-00002-of-00002.gguf", 5),
            new HfFile("X-Q8_0-LOW.gguf", 3)]);
        Assert.Equal(["LOW", "HIGH"], set.Quants.Select(q => q.Tier));
        Assert.Equal("X-Q8_0", HfQuants.Stem("Q8_0/X-Q8_0-00001-of-00002.gguf"));
    }

    [Fact]
    public void Range_Families_AndTheImatrixRule()
    {
        var set = HfQuants.Group([new HfFile("X-Q2_K.gguf", 1), new HfFile("X-IQ3_XXS.gguf", 2), new HfFile("X-Q8_0.gguf", 3), new HfFile("X-BF16.gguf", 4)]);
        Assert.Equal("Q2_K–Q8_0 · BF16", HfQuants.Range(set));
        Assert.Equal(["K", "I", "0", "F"], HfQuants.Families(set));
        Assert.True(HfQuants.TakesImatrix("UD-Q4_K_XL"));
        Assert.False(HfQuants.TakesImatrix("Q8_0"));
        Assert.False(HfQuants.TakesImatrix("BF16"));
    }
}

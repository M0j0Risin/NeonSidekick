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
    public void ForkOnlyQuants_NoMark_AndQ2G64Marked()
    {
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("prism-ml/Ternary-Bonsai-27B-gguf", files: BonsaiFiles(), parameters: 27_000_000_000);
        var quants = fit.Quants(repo);
        Assert.All(quants.Where(q => q.ForkOnly), q => Assert.Null(q.Mark));
        Assert.Equal(["PQ2_0", "Q2_0"], quants.Where(q => q.ForkOnly).Select(q => q.Quant.Label));
        Assert.NotNull(quants.Single(q => q.Quant.Label == "Q2_G64").Mark);
        var forkOnly = quants.First(q => q.ForkOnly);
        Assert.Equal((null, null), fit.RowFor(repo, forkOnly, new HfKvShape(1024, 0), 262_144));
        Assert.Equal(["PQ2_0", "Q2_0"], HfQuants.ForkOnly.Order(StringComparer.Ordinal));
        Assert.Equal("needs a llama.cpp fork", HfText.ForkOnlyNote);
        Assert.Contains(HfText.ForkOnlyNote, HfReport.QuantLine(repo, forkOnly, fit, null, null, s => s));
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

    /// <summary>
    /// The range's ends go by bits per weight (2026-12-08, review fix #52): the list's order mixed an exact byte count with a bits estimate, so a
    /// tiny exact Q8_0 sorted before an unsized Q2_K and the range read backwards.
    /// </summary>
    [Fact]
    public void Range_TheEndsGoByBits_NotTheListsMixedOrder()
    {
        var set = HfQuants.Group([new HfFile("X-Q8_0.gguf", 1), new HfFile("X-Q2_K.gguf", null), new HfFile("X-Q4_K_M.gguf", null)]);
        Assert.Equal("Q8_0", set.Quants[0].Label);   // the list's own order: the exact byte first
        Assert.Equal("Q2_K–Q8_0", HfQuants.Range(set));
    }

    /// <summary>
    /// A folder with no quant label in its name holds quants as the top level does (2026-12-12, the user's find: nerkyor's <c>GGUF/</c>); one
    /// named after another quant still files the GGUF under the rest, and a split quant folder stays one quant.
    /// </summary>
    [Fact]
    public void Group_APlainFolder_HoldsQuants_AnotherQuantsFolderDoesNot()
    {
        var set = HfQuants.Group(
        [
            new HfFile("GGUF/X-Q6_K-MTP.gguf", 22),
            new HfFile("gguf/X-Q8_0.gguf", 28),
            new HfFile("Q4_K_M/X-Q8_0.gguf", 28),
            new HfFile("BF16/X-BF16-00001-of-00002.gguf", 30),
            new HfFile("BF16/X-BF16-00002-of-00002.gguf", 24),
        ]);
        Assert.Equal(["Q6_K", "Q8_0", "BF16"], set.Quants.Select(q => q.Label));
        Assert.All(set.Quants, q => Assert.False(q.Custom));
        Assert.Equal("BF16/ (2 parts)", set.Quants[2].Shown);
        Assert.Equal(["Q4_K_M/X-Q8_0.gguf"], set.Other.Select(f => f.Path));
    }

    /// <summary>
    /// A GGUF with no known label is a quant of its own (2026-12-12, the user's find: <c>Q2LynnStyle</c>): labeled from its first quant-like
    /// word, sized and sorted as any, never a range end while a label has bits, never offered by the completion; side files go where they went.
    /// </summary>
    [Fact]
    public void Group_ACustomQuantName_IsAQuantOfItsOwn()
    {
        Assert.Equal("Q2LynnStyle-MTP", HfQuants.CustomLabel("GGUF/Qwen3.8-27B-Coder390-EfficientThink-Q2LynnStyle-MTP.gguf"));
        Assert.Equal("Q4LynnStyle-Q8MTP", HfQuants.CustomLabel("GGUF/Qwen3.8-27B-Coder390-Q4LynnStyle-Q8MTP.gguf"));
        Assert.Equal("my-model", HfQuants.CustomLabel("my-model.gguf"));

        var set = HfQuants.Group(
        [
            new HfFile("GGUF/X-EfficientThink-Q2LynnStyle-MTP.gguf", 11),
            new HfFile("GGUF/X-Q4LynnStyle-Q8MTP.gguf", 17),
            new HfFile("GGUF/X-Q6_K-MTP.gguf", 22),
            new HfFile("GGUF/X-Q8_0-MTP.gguf", 28),
            new HfFile("mmproj-X-F16.gguf", 1),
            new HfFile("mtp-X.gguf", 1),
            new HfFile("imatrix.gguf", 1),
            new HfFile("X.ninfer", 5),
        ]);
        Assert.Equal(["Q2LynnStyle-MTP", "Q4LynnStyle-Q8MTP", "Q6_K", "Q8_0"], set.Quants.Select(q => q.Label));
        Assert.Equal([true, true, false, false], set.Quants.Select(q => q.Custom));
        Assert.Equal(11, set.Quants[0].Bytes);
        Assert.Single(set.Mmproj);
        Assert.Single(set.Drafters);
        Assert.Equal(["imatrix.gguf", "X.ninfer"], set.Other.Select(f => f.Path));
        Assert.Equal("Q6_K–Q8_0", HfQuants.Range(set));
        Assert.Equal(["K", "0"], HfQuants.Families(set));

        var repo = HfTestData.Repo("nerkyor/X-GGUF", files: [new HfFile("GGUF/X-Q2LynnStyle-MTP.gguf", 11), new HfFile("GGUF/X-Q6_K.gguf", 22)]);
        Assert.Equal(["Q6_K"], HfQuants.Labels(repo));

        // Customs alone: the range still says something.
        Assert.Equal("Q2LynnStyle-MTP", HfQuants.Range(HfQuants.Group([new HfFile("X-Q2LynnStyle-MTP.gguf", 11)])));
    }

    /// <summary>
    /// The drafter's kind reads the file name before its folder (2026-12-13: Qwen4 35B A3B's <c>MTP/dflash-…</c> is DFlash); a folder named
    /// for a kind marks its files (review #4); only MTP and DFlash launch (review #17).
    /// </summary>
    [Theory]
    [InlineData("MTP/dflash-Qwen4-35B-A3B-Q8_0.gguf", "dflash", "DFlash")]
    [InlineData("MTP/Model-Q8_0.gguf", "mtp", "Mtp")]
    [InlineData("mtp-X.gguf", "mtp", "Mtp")]
    [InlineData("X-dflash-Q8_0.gguf", "dflash", "DFlash")]
    [InlineData("dflash/Model-Q8_0.gguf", "dflash", "DFlash")]
    [InlineData("DFlash2/Model-Q8_0.gguf", "dflash", "DFlash")]
    [InlineData("EAGLE3/Model-Q8_0.gguf", "eagle3", null)]
    [InlineData("eagle3-X.gguf", "eagle3", null)]
    [InlineData("X-dspark-Q4_1.gguf", "dspark", null)]
    [InlineData("Q8_0/Model-Q8_0.gguf", null, null)]
    [InlineData("GGUF/Model-Q8_0.gguf", null, null)]
    [InlineData("X-NVFP4-MTP-HIGH.gguf", null, null)]
    [InlineData("MTP/DFlash-Model-Q8_0.gguf", "dflash", "DFlash")]   // a kind leading the name, any case (2026-12-14, review #5)
    [InlineData("EAGLE3-X.gguf", "eagle3", null)]
    [InlineData("MTP-X.gguf", "mtp", "Mtp")]
    [InlineData("dflash/config.json", null, null)]
    [InlineData("eagle3/README.md", null, null)]
    public void DraftKind_TheNameFirst_ThenAKindFolder_AndOnlyTwoLaunch(string path, string? kind, string? launch)
    {
        Assert.Equal(kind, HfQuants.DraftKind(path));
        Assert.Equal(kind is not null, HfQuants.IsDrafter(path));
        Assert.Equal(launch, HfQuants.LaunchKind(path)?.ToString());
    }

    /// <summary>A plain folder beside top-level weights is the rest (2026-12-13, review #4): <c>original/</c> never makes a second Q8_0.</summary>
    [Fact]
    public void Group_APlainFolder_BesideTopLevelWeights_IsTheRest()
    {
        var set = HfQuants.Group(
        [
            new HfFile("Model-Q4_K_M.gguf", 20),
            new HfFile("Model-Q8_0.gguf", 30),
            new HfFile("original/Model-Q8_0.gguf", 30),
            new HfFile("dflash/Model-Q8_0.gguf", 2),
        ]);
        Assert.Equal(["Model-Q4_K_M.gguf", "Model-Q8_0.gguf"], set.Quants.Select(q => q.Paths[0]));
        Assert.Equal(["dflash/Model-Q8_0.gguf"], set.Drafters.Select(f => f.Path));
        Assert.Equal(["original/Model-Q8_0.gguf"], set.Other.Select(f => f.Path));
    }

    /// <summary>A label-less GGUF with no word that starts like a quant is the rest (2026-12-13, review #20); <c>Q2LynnStyle</c> stays custom.</summary>
    [Fact]
    public void Group_ALabelLessGguf_WithNoQuantWord_IsTheRest()
    {
        var set = HfQuants.Group(
        [
            new HfFile("Model-Q4_K_M.gguf", 20),
            new HfFile("Model-DFlash.gguf", 2),
            new HfFile("Model-FastMTP-32K.gguf", 2),
            new HfFile("vocab.gguf", 1),
            new HfFile("Model-Q2LynnStyle.gguf", 9),
        ]);
        Assert.Equal(["Q2LynnStyle", "Q4_K_M"], set.Quants.Select(q => q.Label));
        Assert.Equal(["Model-DFlash.gguf", "Model-FastMTP-32K.gguf", "vocab.gguf"], set.Other.Select(f => f.Path));
    }

    /// <summary>
    /// A plain folder beside top-level weights keeps its own quants (2026-12-13, review #11): only a label the top level repeats, or none, is the
    /// rest, so <c>quants/</c> beside a BF16 lists three.
    /// </summary>
    [Fact]
    public void Group_APlainFolder_BesideTopLevelWeights_KeepsItsOwnLabels()
    {
        var set = HfQuants.Group(
        [
            new HfFile("Model-BF16.gguf", 60),
            new HfFile("quants/Model-Q4_K_M.gguf", 20),
            new HfFile("quants/Model-Q8_0.gguf", 30),
            new HfFile("quants/Model-BF16.gguf", 60),
            new HfFile("quants/notes.gguf", 1),
        ]);
        Assert.Equal(["Q4_K_M", "Q8_0", "BF16"], set.Quants.Select(q => q.Label));
        Assert.Equal(["quants/Model-BF16.gguf", "quants/notes.gguf"], set.Other.Select(f => f.Path));
    }

    /// <summary>
    /// A repo whose GGUFs give no quant offers each plain one as a custom quant (2026-12-13, review #2: <c>model.gguf</c> alone offered nothing),
    /// never imatrix data or a vocabulary; <c>fp16</c> starts like a quant.
    /// </summary>
    [Fact]
    public void Group_NoQuantAtAll_OffersThePlainGgufs()
    {
        var alone = HfQuants.Group([new HfFile("model.gguf", 10), new HfFile("imatrix.gguf", 1), new HfFile("vocab.gguf", 1), new HfFile("README.md", 1)]);
        Assert.Equal(["model"], alone.Quants.Select(q => q.Label));
        Assert.True(alone.Quants[0].Custom);
        Assert.Equal(["imatrix.gguf", "vocab.gguf", "README.md"], alone.Other.Select(f => f.Path));

        var both = HfQuants.Group([new HfFile("Model-fp16.gguf", 20), new HfFile("Model-Q4_K_M.gguf", 5)]);
        Assert.Equal(["Q4_K_M", "fp16"], both.Quants.Select(q => q.Label));
    }

    /// <summary>A non-GGUF under a kind folder is no drafter (2026-12-13, review #12): the MTP heads in the weights are still counted.</summary>
    [Fact]
    public void AKindFoldersOtherFiles_LeaveTheBuiltInHeads()
    {
        var repo = HfTestData.Repo("a/X-MTP-GGUF", files: [new HfFile("X-Q4_K_M.gguf", 10), new HfFile("dflash/config.json", 1), new HfFile("dflash/model.safetensors", 5)]);
        Assert.True(repo.BuiltInHeads);
        Assert.Equal(["mtp"], repo.DraftKinds);
        Assert.Empty(repo.Quants.Drafters);
    }

    /// <summary>
    /// The fit counts a drafter only when a start would load one (2026-12-13, review #15/#17): a kind in the name alone adds nothing, nor an
    /// EAGLE3/DSpark file; an MTP file adds its size and draft context.
    /// </summary>
    [Fact]
    public void LoadBytes_CountsOnlyALoadableDrafter()
    {
        var fit = new HfFit(HfTestData.Effective(), null, EmbeddedLlm.LlamaBackend.Cuda, service: true);
        long Load(HfRepo repo) => fit.LoadBytes(repo, 10_000_000_000);
        var plain = HfTestData.Repo("a/Model-GGUF", files: [new HfFile("Model-Q4_K_M.gguf", 10_000_000_000)]);
        var named = HfTestData.Repo("a/Model-DFlash-GGUF", files: [new HfFile("Model-Q4_K_M.gguf", 10_000_000_000)]);
        var dspark = HfTestData.Repo("a/Bonsai-GGUF", files: [new HfFile("Model-Q4_K_M.gguf", 10_000_000_000), new HfFile("Model-dspark-Q4_1.gguf", 500_000_000)]);
        var mtp = HfTestData.Repo("a/Gemma-GGUF", files: [new HfFile("Model-Q4_K_M.gguf", 10_000_000_000), new HfFile("mtp-Model.gguf", 100_000_000)]);
        Assert.True(named.Drafter);
        Assert.Equal(Load(plain), Load(named));
        Assert.Equal(Load(plain), Load(dspark));
        Assert.Empty(dspark.Quants.Loadable);
        Assert.Equal(Load(plain) + 100_000_000 + ((long)EmbeddedLlm.LlamaArguments.MtpDraftContextMiB << 20), Load(mtp));
    }
}

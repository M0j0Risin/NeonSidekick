using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded catalog as files (2026-12-09, Item #16) and the sampling cards as a file (Item #17): every shipped file loads clean, the order and
/// a few entries pinned, and each loader rule leaves a broken file, build or card out with a problem while the rest still load.
/// </summary>
public sealed class EmbeddedCatalogFileTests
{
    private const string Hex40 = "fc034cfff751157913579611efad8462ac1be606";
    private static readonly string Hex64 = new('a', 64);

    private static string File(string repository = "owner/repo-GGUF", string card = "Gemma 4", string revision = Hex40, string? sha = null, string id = "repo-q4",
        string? second = null) =>
        "{ \"repository\": \"" + repository + "\", \"revision\": \"" + revision + "\", \"display\": \"Repo 4B\", \"card\": \"" + card + "\","
        + " \"mmproj\": { \"name\": \"mmproj-F16.gguf\", \"bytes\": 10, \"sha256\": \"" + Hex64 + "\" },"
        + " \"builds\": [ { \"id\": \"" + id + "\", \"quant\": \"Q4_K_M\", \"file\": { \"name\": \"repo-Q4_K_M.gguf\", \"bytes\": 100, \"sha256\": \"" + (sha ?? Hex64) + "\" } }"
        + (second is null ? "" : ", { \"id\": \"" + second + "\", \"quant\": \"Q5_K_M\", \"file\": { \"name\": \"repo-Q5_K_M.gguf\", \"bytes\": 50, \"sha256\": \"" + Hex64 + "\" } }")
        + " ] }";

    [Fact]
    public void EveryShippedFile_LoadsClean_InTheCatalogsOrder()
    {
        var (models, problems) = EmbeddedCatalogFile.Load(EmbeddedCatalogFile.BuiltInResources());

        Assert.Empty(problems);
        Assert.Equal(EmbeddedModelCatalog.Models.Select(m => m.Id), models.Select(m => m.Id));
        Assert.Equal(41, models.Count);   // 39 until Gemma 4 31B's Q2 and Q3 (2027-01-01); 50 until the uncensored builds left (2026-12-12); Qwen4 35B A3B's three in, Qwen3.6 35B A3B's two out (2026-12-13)
        Assert.Equal("gemma-4-12b", models[0].Id);
        Assert.Equal("qwen4-35b-a3b", models[^1].Id);   // the uncensored Qwen3.8 Q5 until 2026-12-12, Qwen3.8's NVFP4 HIGHEST until 2026-12-13
        Assert.Equal(models.Count, models.Select(m => m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(models, m => Assert.NotNull(m.Card));
        // Each name's builds together, smallest first.
        foreach (var group in models.GroupBy(m => m.Display))
        {
            var sizes = group.Select(m => m.Model.Bytes).ToList();
            Assert.Equal(sizes.Order(), sizes);
        }

        Assert.Equal(8, models.Count(m => m.Nvfp4));
        Assert.Equal(33, models.Count(m => !m.Nvfp4));   // a Mac's list (31 until 2027-01-01; 42 until the uncensored builds left, 2026-12-12; 30 until Qwen4, 2026-12-13)
    }

    [Fact]
    public void AFewEntries_ArePinnedWhole()
    {
        var gemma = EmbeddedModelCatalog.Find("gemma-4-12b")!;
        Assert.Equal(("Gemma 4 12B", "UD-Q4_K_XL", "unsloth/gemma-4-12b-it-GGUF", Hex40), (gemma.Display, gemma.Quant, gemma.Repository, gemma.Revision));
        Assert.Equal(new EmbeddedFile("gemma-4-12b-it-UD-Q4_K_XL.gguf", 7_366_423_360, "90fd944d227e9d9b68e7e2c7d5b57b79d4c66ed521b0919fbbd932cf834f6f8e") { CpuBytes = 0 }, gemma.Model);   // tied embeddings: all on the GPU (2026-12-11)
        Assert.Equal(1_614_807_040, EmbeddedModelCatalog.Find("gemma-4-e2b")!.CatalogCpuBytes);   // E2B's per-layer embeddings, measured (2026-12-11, plan Item #6)
        Assert.Equal(new EmbeddedFile("mmproj-F16.gguf", 175_115_840, "91f086971e56d7a7d8d39e271873fccdb49541bd259d6e02c401a4f1cb7a219e"), gemma.Mmproj);
        Assert.Equal("mtp-gemma-4-12b-it.gguf", gemma.Drafter!.Name);
        Assert.Equal(SamplingCards.Gemma4, gemma.Card);
        Assert.Equal(DraftKind.Mtp, gemma.Draft);

        Assert.Null(EmbeddedModelCatalog.Find("gemma-4-12b-qat-uncensored"));   // the uncensored builds left the built-in catalog on 2026-12-12 (the user's ask)
        Assert.DoesNotContain(EmbeddedModelCatalog.Models, m => m.Uncensored);
        var muse = EmbeddedModelCatalog.Find("muse-glimmer-30b")!;
        Assert.Equal((DraftKind.DFlash, "dflash-kquant.gguf"), (muse.Draft, muse.Drafter!.Name));
        Assert.Equal(SamplingCards.Muse, muse.Card);
        var qwen = EmbeddedModelCatalog.Find("qwen3.8-27b")!;
        Assert.True(qwen.MtpHead);
        Assert.Null(qwen.Drafter);
        Assert.Equal(SamplingCards.Qwen38, qwen.Card);
        Assert.Null(EmbeddedModelCatalog.Find("qwen3.6-35b-a3b"));   // retired 2026-12-13 (the user's call): Qwen4 35B A3B takes its place
        var qwen4 = EmbeddedModelCatalog.Find("qwen4-35b-a3b")!;
        Assert.Equal(SamplingCards.Qwen4, qwen4.Card);
        Assert.Equal(("UD-Q4_K_XL", DraftKind.DFlash, "MTP/dflash-Qwen4-35B-A3B-Q8_0.gguf"), (qwen4.Quant, qwen4.Draft, qwen4.Drafter!.Name));
        var tier = EmbeddedModelCatalog.Find("qwen3.8-27b-nvfp4-highest")!;
        Assert.True(tier.Nvfp4);
        Assert.Equal("HIGHEST", tier.Quant);
    }

    [Fact]
    public void AGoodFile_Loads_ItsBuildsBySize()
    {
        var (models, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string> { ["owner/repo-GGUF.json"] = File(second: "repo-q5") });

        Assert.Empty(problems);
        Assert.Equal(["repo-q5", "repo-q4"], models.Select(m => m.Id));   // 50 bytes before 100
        Assert.Equal(SamplingCards.Gemma4.Launch, models[0].Sampling);
    }

    [Theory]
    [InlineData("owner/repo-GGUF.json", "{ not json", "not a catalog file")]
    [InlineData("other/place.json", null, "isn't at owner/repo-GGUF.json")]
    [InlineData("owner/repo-GGUF.json", "card", "no sampling card named Nobody")]
    [InlineData("owner/repo-GGUF.json", "revision", "no 40-hex commit")]
    public void ABrokenFile_IsLeftOut_WithAProblem_TheOthersLoad(string path, string? broken, string problem)
        => BrokenFile(path, broken, problem);

    /// <summary>A null where a value must be is a bad file with a problem, never a crash later (2026-12-11, review #17).</summary>
    [Theory]
    [InlineData("\"builds\": [", "\"builds\": null, \"x\": [", "not a catalog file")]
    [InlineData("\"builds\": [", "\"builds\": [ null, ", "a build is null")]
    [InlineData("\"repository\": \"owner/repo-GGUF\"", "\"repository\": null", "not a catalog file")]
    [InlineData("\"file\": { \"name\": \"repo-Q4_K_M.gguf\"", "\"parts\": [ null ], \"file\": { \"name\": \"repo-Q4_K_M.gguf\"", "a part is null")]
    [InlineData("\"bytes\": 100, \"sha256\": \"" + "a", "\"bytes\": 100, \"sha256\": null, \"x\": \"" + "a", "not a catalog file")]
    public void ANull_IsABadFile_WithAProblem(string from, string to, string problem)
    {
        string text = File();
        Assert.Contains(from, text, StringComparison.Ordinal);
        int at = text.IndexOf(from, StringComparison.Ordinal);
        BrokenFile("owner/repo-GGUF.json", text[..at] + to + text[(at + from.Length)..], problem);
    }

    private static void BrokenFile(string path, string? broken, string problem)
    {
        string text = broken switch
        {
            null => File(),
            "card" => File(card: "Nobody"),
            "revision" => File(revision: "main"),
            _ => broken,
        };
        var (models, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string>
        {
            [path] = text,
            ["good/one.json"] = File(repository: "good/one", id: "good-q4"),
        });

        Assert.Equal(["good-q4"], models.Select(m => m.Id));
        Assert.Contains(problem, Assert.Single(problems), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("_shared")]
    [InlineData("_catalog")]
    [InlineData("Upper-Case")]
    public void ABadId_LeavesTheBuildOut(string id)
    {
        var (models, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string> { ["owner/repo-GGUF.json"] = File(id: id, second: "repo-q5") });

        Assert.Equal(["repo-q5"], models.Select(m => m.Id));
        Assert.Single(problems);
    }

    [Fact]
    public void ABadHash_AndATakenId_EachLeaveTheirBuildOut()
    {
        var (models, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string>
        {
            ["owner/repo-GGUF.json"] = File(sha: "ABC"),
            ["good/one.json"] = File(repository: "good/one", id: "good-q4"),
            ["good/two.json"] = File(repository: "good/two", id: "good-q4"),
        });

        Assert.Equal(["good-q4"], models.Select(m => m.Id));
        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Contains("SHA-256", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("the id is taken", StringComparison.Ordinal));
    }

    /// <summary>A split build (2026-12-09, Item #18): its parts in order, the model's file standing for the whole; one part alone is refused.</summary>
    [Fact]
    public void ASplitBuild_LoadsItsParts_AndOnePartAloneIsRefused()
    {
        string Parts(int count) => "[ " + string.Join(", ", Enumerable.Range(1, count).Select(i =>
            "{ \"name\": \"repo-Q8_0-0000" + i + "-of-0000" + count + ".gguf\", \"bytes\": " + (i * 100) + ", \"sha256\": \"" + new string((char)('a' + i), 64) + "\" }")) + " ]";
        string Split(int count, string id) => File(id: id).Replace(
            "\"file\": { \"name\": \"repo-Q4_K_M.gguf\", \"bytes\": 100, \"sha256\": \"" + Hex64 + "\" }", "\"parts\": " + Parts(count), StringComparison.Ordinal);

        var (models, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string> { ["owner/repo-GGUF.json"] = Split(2, "repo-q8") });
        var model = Assert.Single(models);
        Assert.Empty(problems);
        Assert.Equal(["repo-Q8_0-00001-of-00002.gguf", "repo-Q8_0-00002-of-00002.gguf"], model.Parts.Select(p => p.Name));
        Assert.Equal(("repo-Q8_0-00001-of-00002.gguf", 300L), (model.Model.Name, model.Model.Bytes));
        Assert.Equal(model.Parts, model.WeightFiles);

        var (none, why) = EmbeddedCatalogFile.Load(new Dictionary<string, string> { ["owner/repo-GGUF.json"] = Split(1, "repo-q8") });
        Assert.Empty(none);
        Assert.Contains("a split needs two parts or more", Assert.Single(why), StringComparison.Ordinal);
    }

    [Fact]
    public void AWrittenFile_ReadsBackTheSame()
    {
        var model = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var file = new CatalogRepoFile
        {
            Repository = model.Repository,
            Revision = model.Revision,
            Display = model.Display,
            Card = model.Card!.Name,
            Mmproj = new CatalogFileEntry { Name = model.Mmproj!.Name, Bytes = model.Mmproj!.Bytes, Sha256 = model.Mmproj!.Sha256 },
            Builds = [new CatalogBuild { Id = model.Id, Quant = model.Quant, File = new CatalogFileEntry { Name = model.Model.Name, Bytes = model.Model.Bytes, Sha256 = model.Model.Sha256, CpuBytes = model.Model.CpuBytes } }],
        };

        var (models, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string> { [model.Repository + ".json"] = EmbeddedCatalogFile.Write(file) });

        Assert.Empty(problems);
        var back = Assert.Single(models);
        Assert.Equal((model.Id, model.Model, model.Mmproj), (back.Id, back.Model, back.Mmproj));
        Assert.DoesNotContain("\r", EmbeddedCatalogFile.Write(file));
    }

    // ── The sampling cards file (Item #17) ──

    [Fact]
    public void TheShippedCards_LoadClean_NineInTheRulesOrder()
    {
        Assert.Equal(["Gemma 4", "Muse Glimmer", "Qwen3.5", "Qwen3.6", "Qwen3.8", "Qwen4", "Qwen3 Thinking", "Qwen3 Instruct", "Qwen3"],
            SamplingCards.All.Select(c => c.Name));
        Assert.Same(SamplingCards.Qwen38, SamplingCards.ByName("qwen3.8"));
        Assert.Null(SamplingCards.ByName("Nobody"));
        Assert.Same(SamplingCards.Gemma4.Thinking, SamplingCards.Gemma4.NoThinking);   // a one-set card
        Assert.Equal(0.7, SamplingCards.Qwen3.NoThinking.Temperature);
    }

    [Fact]
    public void ABrokenCard_IsLeftOut_WithAProblem_TheOthersLoad()
    {
        const string json = """
            { "cards": [
              { "name": "Good", "match": ["^good"], "thinking": { "temperature": 1.0 } },
              { "name": "good", "match": [], "thinking": { "temperature": 1.0 } },
              { "name": "Bad Pattern", "match": ["(unclosed"], "thinking": { "temperature": 1.0 } },
              { "name": "Too Hot", "match": [], "thinking": { "temperature": 3.0 } },
              { "name": "No Set", "match": [] }
            ] }
            """;

        var (cards, rules, problems) = SamplingCards.Load(json);

        Assert.Equal(["Good"], cards.Select(c => c.Name));
        Assert.Single(rules);
        Assert.Equal(4, problems.Count);
        Assert.Contains(problems, p => p.Contains("won't compile", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("temperature", StringComparison.Ordinal));
        Assert.Single(SamplingCards.Load("{ nope").Problems);
    }
}

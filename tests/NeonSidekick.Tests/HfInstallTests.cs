using System.Net;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The install from <c>/hf</c> (2026-12-09, Item #18): the parse keeps each LFS file's SHA-256 and the commit; a quant is installable only with
/// both; the review page's defaults (the name, the projector, the drafter); the sampling chain, each step winning in turn; the entry the
/// choices write (a file or its parts, a card by name or the entry's own set) loads back as yours.
/// </summary>
public sealed class HfInstallTests
{
    private const string Commit = "fc034cfff751157913579611efad8462ac1be606";
    private static readonly string ShaA = new('a', 64), ShaB = new('b', 64), ShaC = new('c', 64), ShaD = new('d', 64);

    private static HfRepo Acme(string? baseModel = null, bool gated = false, string? revision = Commit, bool hashed = true) =>
        HfTestData.Repo("acme/Acme-7B-GGUF", [
            new HfFile("Acme-7B-Q4_K_M.gguf", 4_000, hashed ? ShaA : null),
            new HfFile("Q8_0/Acme-7B-Q8_0-00001-of-00002.gguf", 5_000, ShaB),
            new HfFile("Q8_0/Acme-7B-Q8_0-00002-of-00002.gguf", 3_000, ShaC),
            new HfFile("mmproj-BF16.gguf", 900, ShaD),
            new HfFile("mmproj-F16.gguf", 900, ShaD.Replace('d', 'e')),
            new HfFile("mmproj-F32.gguf", 1_800, ShaD.Replace('d', 'f')),
            new HfFile("mtp-Acme-7B-Q8_0.gguf", 200, ShaD.Replace('d', '1')),
            new HfFile("dflash-Acme-7B.gguf", 150, ShaD.Replace('d', '2')),
        ], gated: gated, baseModel: baseModel) with { Revision = revision };

    private static HfQuant Quant(HfRepo repo, string label) => repo.Quants.Quants.Single(q => q.Label == label);

    [Fact]
    public void TheParse_KeepsEachLfsFilesHash_AndTheCommit()
    {
        string json = "{\"id\":\"a/b-GGUF\",\"sha\":\"" + Commit.ToUpperInvariant() + "\",\"siblings\":["
            + "{\"rfilename\":\"b-Q4_K_M.gguf\",\"size\":5000,\"lfs\":{\"size\":5000,\"sha256\":\"" + ShaA + "\"}},"
            + "{\"rfilename\":\"README.md\",\"size\":10}]}";
        var repo = HfParse.Repo(json)!;

        Assert.Equal(Commit, repo.Revision);
        Assert.Equal([ShaA, null], repo.Files.Select(f => f.Sha256));
        Assert.Null(HfParse.Repo("{\"id\":\"a/b\",\"sha\":\"main\"}")!.Revision);   // 40 hex only
    }

    /// <summary>A gated repository's file is asked for afresh at its commit (2026-12-31): each refusal's sentence, null once it is given; one that isn't gated asks nothing.</summary>
    [Fact]
    public async Task AGatedRepository_AsksHuggingFace_EachRefusalItsSentence()
    {
        var gated = Acme(gated: true);
        var quant = Quant(gated, "Q4_K_M");
        static HttpResponseMessage NoAccess()
        {
            var refused = new HttpResponseMessage(HttpStatusCode.Forbidden);
            refused.Headers.TryAddWithoutValidation("X-Error-Code", "GatedRepo");
            return refused;
        }

        var answer = NoAccess();
        var stub = new StubHttpMessageHandler().Map("https://huggingface.co/" + gated.Id + "/resolve/" + Commit + "/", (_, _) => Task.FromResult(answer));
        string? key = null;
        using var hub = new HfHub(new HttpClient(stub), () => key);
        Task<string?> Ask(HfRepo repo) => HfInstall.AccessProblemAsync(hub, repo, quant, CancellationToken.None);

        Assert.Null(await Ask(Acme()));
        Assert.Empty(stub.Requests);
        Assert.Equal(HfText.GatedNoToken, await Ask(gated));
        key = "hf_x";
        answer = NoAccess();
        Assert.Equal(HfText.GatedNoAccess, await Ask(gated));
        answer = new(HttpStatusCode.Unauthorized);
        answer.Headers.TryAddWithoutValidation("X-Error-Message", HfHub.InvalidCredentials);
        Assert.Equal(HfText.GatedTokenRefused, await Ask(gated));
        answer = StubHttpMessageHandler.Bytes(HttpStatusCode.PartialContent, [1]);
        Assert.Null(await Ask(gated));
        Assert.Equal("Bearer hf_x", stub.Requests[^1].Authorization);
        answer = new(HttpStatusCode.InternalServerError);
        Assert.Equal(HfText.Failed(HfText.HttpStatus(500)), await Ask(gated));
    }

    [Fact]
    public void AQuant_IsInstallableOnlyWithAHashAndACommit_AndNotCatalogued()
    {
        var repo = Acme();
        Assert.Null(HfInstall.Problem(repo, Quant(repo, "Q4_K_M"), HfLocal.None));
        Assert.Null(HfInstall.Problem(repo, Quant(repo, "Q8_0"), HfLocal.None));   // a split, both parts hashed
        Assert.Null(HfInstall.Problem(Acme(gated: true), Quant(repo, "Q4_K_M"), HfLocal.None));   // Hugging Face is asked instead (2026-12-31)
        Assert.Equal(HfText.InstallNoRevision, HfInstall.Problem(Acme(revision: null), Quant(repo, "Q4_K_M"), HfLocal.None));
        var bare = Acme(hashed: false);
        Assert.Equal(HfText.InstallNoHash, HfInstall.Problem(bare, Quant(bare, "Q4_K_M"), HfLocal.None));
    }

    [Fact]
    public void TheDefaults_NameIdProjectorAndDrafter()
    {
        var repo = Acme();
        Assert.Equal("Acme 7B", HfInstall.DefaultName(repo.Id));
        Assert.Equal("Qwen4 35B A3B", HfInstall.DefaultName("unsloth/Qwen4-35B-A3B-GGUF"));
        Assert.Equal("acme-7b-q4-k-m", HfInstall.IdOf("Acme 7B", "Q4_K_M"));
        Assert.Equal("gemma-4-12b-2", HfInstall.UniqueId("gemma-4-12b", EmbeddedModelCatalog.Models));
        Assert.Equal("mmproj-F16.gguf", HfInstall.SuggestedVision(repo.Quants.Mmproj)!.Path);   // F16 before BF16 and F32
        Assert.Equal("BF16", HfInstall.Precision("mmproj-BF16.gguf"));
        Assert.Equal("mtp-Acme-7B-Q8_0.gguf", HfInstall.SuggestedDrafter(repo.Quants.Drafters, Quant(repo, "Q4_K_M"))!.Path);
        Assert.Equal("dflash-Acme-7B.gguf", HfInstall.SuggestedDrafter([new HfFile("dflash-Acme-7B.gguf", 150)], Quant(repo, "Q4_K_M"))!.Path);
        Assert.Null(HfInstall.SuggestedDrafter([], Quant(repo, "Q4_K_M")));
        // Only the kinds the app launches (2026-12-13, review #17): EAGLE3 never; a mid-name dflash and Qwen4's MTP/dflash-… are DFlash.
        Assert.Null(HfInstall.SuggestedDrafter([new HfFile("eagle3-Acme-7B.gguf", 150)], Quant(repo, "Q4_K_M")));
        Assert.True(HfInstall.IsDFlash("Acme-7B-dflash-Q8_0.gguf"));
        Assert.True(HfInstall.IsDFlash("MTP/dflash-Qwen4-35B-A3B-Q8_0.gguf"));
        Assert.False(HfInstall.IsDFlash("MTP/Acme-7B-Q8_0.gguf"));
        Assert.Equal(DraftKind.DFlash, (new HfInstallPlan(repo, Quant(repo, "Q4_K_M"), "x", "x", null, new HfFile("MTP/dflash-Qwen4-35B-A3B-Q8_0.gguf", 1), HfInstall.Defaults())).DraftKind);
    }

    [Fact]
    public void TheEntry_WritesTheParts_AndLoadsBackAsYours()
    {
        var repo = Acme();
        var plan = new HfInstallPlan(repo, Quant(repo, "Q8_0"), "Acme 7B", "acme-7b-q8-0", HfInstall.SuggestedVision(repo.Quants.Mmproj), null, HfInstall.Defaults());
        var entry = HfInstall.Entry(plan);

        Assert.Equal(Commit, entry.Revision);
        Assert.Null(entry.Builds[0].File);
        // The repository path kept (the parts sit in Q8_0/): the URL escapes each segment, the disk keeps the bare name.
        Assert.Equal(["Q8_0/Acme-7B-Q8_0-00001-of-00002.gguf", "Q8_0/Acme-7B-Q8_0-00002-of-00002.gguf"], entry.Builds[0].Parts!.Select(p => p.Name));
        Assert.Equal(HfText.LlamaDefaultsName, entry.Sampling!.Name);
        Assert.Equal("", entry.Card);
        var (models, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string> { ["acme/Acme-7B-GGUF.json"] = EmbeddedCatalogFile.Write(entry) });
        Assert.Empty(problems);
        var model = Assert.Single(models);
        Assert.Equal((8_000L, 2, 900L), (model.Model.Bytes, model.Parts.Count, model.Mmproj!.Bytes));
        Assert.Equal("https://huggingface.co/acme/Acme-7B-GGUF/resolve/" + Commit + "/Q8_0/Acme-7B-Q8_0-00002-of-00002.gguf", EmbeddedModelCatalog.Url(model, model.Parts[1]).AbsoluteUri);
        Assert.Equal(Path.Combine("m", "acme-7b-q8-0", "Acme-7B-Q8_0-00001-of-00002.gguf"), EmbeddedModelCatalog.WeightsSpec("m", model).Path);
        Assert.Equal("Acme-7B-Q8_0-00002-of-00002.gguf", EmbeddedModelCatalog.DiskName(model.Parts[1]));
        Assert.Same(model, new HfLocal([model], _ => false).EntryFor(repo, Quant(repo, "Q8_0")));   // /hf finds it by the bare name
        Assert.Equal(new EmbeddedSampling(0.8, 0.95, 40), model.Sampling);   // llama.cpp's own, never "none"
        Assert.Equal(8_000 + 900, HfInstall.DownloadBytes(plan, _ => false, drafter: true));
        Assert.Equal(8_000, HfInstall.DownloadBytes(plan, _ => true, drafter: true));   // a shared projector already on disk counts zero
        var drafted = plan with { Drafter = new HfFile("mtp.gguf", 300, new string('d', 64)) };
        Assert.Equal(8_000 + 900 + 300, HfInstall.DownloadBytes(drafted, _ => false, drafter: true));
        Assert.Equal(8_000 + 900, HfInstall.DownloadBytes(drafted, _ => false, drafter: false));   // Embedded drafter off: never downloaded (review #35)
    }

    /// <summary>A shared drafter's kind from the catalog (2026-12-12 review #15): a plainly named DFlash drafter is DFlash in the fit and the entry.</summary>
    [Fact]
    public void AKnownDraftKind_WinsOverTheName_AndIsWrittenToTheEntry()
    {
        var repo = Acme();
        var plain = new HfFile("drafter-Q8_0.gguf", 300, new string('d', 64));
        var plan = new HfInstallPlan(repo, Quant(repo, "Q4_K_M"), "Acme 7B", "acme-7b-q4", null, plain, HfInstall.Defaults());
        Assert.Equal(DraftKind.Mtp, plan.DraftKind);
        Assert.Null(HfInstall.Entry(plan).Drafter!.Kind);

        var known = plan with { KnownDraft = DraftKind.DFlash };
        Assert.Equal(DraftKind.DFlash, known.DraftKind);
        Assert.Equal("dflash", HfInstall.Entry(known).Drafter!.Kind);
    }

    [Fact]
    public void ATextOnlyPick_WritesNoProjector()
    {
        var repo = Acme();
        var entry = HfInstall.Entry(new HfInstallPlan(repo, Quant(repo, "Q4_K_M"), "Acme 7B", "acme-7b-q4", null, null, HfInstall.Defaults()));
        Assert.Null(entry.Mmproj);
        Assert.Equal("Acme-7B-Q4_K_M.gguf", entry.Builds[0].File!.Name);
    }

    [Fact]
    public async Task TheChain_TheNameFirst()
    {
        var repo = HfTestData.Repo("unsloth/Qwen3-8B-GGUF", [new HfFile("Qwen3-8B-Q4_K_M.gguf", 5_000, ShaA)]);
        using var hub = new HfHub(new HttpClient(new StubHttpMessageHandler()), () => null);

        var found = await HfInstall.FindSamplingAsync(hub, repo, repo.Quants.Quants[0], CancellationToken.None);

        Assert.Equal(HfSamplingFrom.Name, found.From);
        Assert.NotNull(found.BuiltInCard);
    }

    [Fact]
    public async Task TheChain_TheBaseModelsName_FollowingTheHops()
    {
        var repo = Acme(baseModel: "acme/Acme-7B-Tuned");
        var stub = new StubHttpMessageHandler()
            .Map(HfHub.Root + "api/models/acme/Acme-7B-Tuned", HttpStatusCode.OK, "{\"id\":\"acme/Acme-7B-Tuned\",\"cardData\":{\"base_model\":\"Qwen/Qwen3-8B\"}}");
        using var hub = new HfHub(new HttpClient(stub), () => null);

        var found = await HfInstall.FindSamplingAsync(hub, repo, Quant(repo, "Q4_K_M"), CancellationToken.None);

        Assert.Equal((HfSamplingFrom.BaseName, "Qwen/Qwen3-8B"), (found.From, found.Detail));
    }

    [Fact]
    public async Task TheChain_TheBasesGenerationConfig_ThenLlamaDefaults()
    {
        var repo = Acme(baseModel: "acme/Acme-7B");
        var stub = new StubHttpMessageHandler()
            .Map(HfHub.Root + "api/models/acme/Acme-7B", HttpStatusCode.OK, "{\"id\":\"acme/Acme-7B\"}")
            .Map(HfHub.Root + "acme/Acme-7B/resolve/main/generation_config.json", HttpStatusCode.OK, "{\"temperature\":0.6,\"top_p\":0.9,\"top_k\":30}");
        using var hub = new HfHub(new HttpClient(stub), () => null);

        var found = await HfInstall.FindSamplingAsync(hub, repo, Quant(repo, "Q4_K_M"), CancellationToken.None);

        Assert.Equal(HfSamplingFrom.GenerationConfig, found.From);
        Assert.Equal((0.6, 0.9, 30), (found.Thinking.Temperature, found.Thinking.TopP, found.Thinking.TopK));
        Assert.Contains("generation_config.json", HfText.SamplingFromWords(found), StringComparison.Ordinal);

        using var bare = new HfHub(new HttpClient(new StubHttpMessageHandler()), () => null);
        var none = await HfInstall.FindSamplingAsync(bare, Acme(), Quant(repo, "Q4_K_M"), CancellationToken.None);
        Assert.Equal((HfSamplingFrom.LlamaDefaults, HfText.LlamaDefaultsName), (none.From, none.Name));
    }

    /// <summary>
    /// A header's values are read as a server's are (2026-12-10, review #63): one out of its field's range, not finite, or a top_k too big for an
    /// int is left out, not saved as it came.
    /// </summary>
    [Fact]
    public void TheGgufsOwnValues_OutOfRange_AreLeftOut()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "llama")
            .F32("general.sampling.temp", 1e30f)
            .F32("general.sampling.top_p", float.NaN)
            .U64("general.sampling.top_k", 3_000_000_000)
            .F32("general.sampling.min_p", 0.05f)
            .Header();
        var set = HfInstall.FromGguf(header)!;
        Assert.Equal((null, null, null, 0.05), (set.Temperature, set.TopP, set.TopK, set.MinP));

        var none = new HfTestData.Gguf().Str("general.architecture", "llama").F32("general.sampling.temp", float.PositiveInfinity).Header();
        Assert.Null(HfInstall.FromGguf(none));
    }

    /// <summary>
    /// A fork-only quant is refused (2026-12-10, review #52), and a picked projector or drafter without a hash is named (review #10); the page
    /// offers only side files a download can be checked against.
    /// </summary>
    [Fact]
    public void AForkOnlyQuant_AndAnUncheckableSideFile_AreRefused()
    {
        var repo = HfTestData.Repo("acme/Tern-GGUF", [
            new HfFile("Tern-Q2_0.gguf", 4_000, ShaA),
            new HfFile("Tern-Q4_K_M.gguf", 4_000, ShaB),
            new HfFile("mmproj-F16.gguf", 900, null),
        ]) with { Revision = Commit };
        Assert.Equal(HfText.InstallForkOnly, HfInstall.Problem(repo, Quant(repo, "Q2_0"), HfLocal.None));

        var quant = Quant(repo, "Q4_K_M");
        var sampling = HfInstall.Defaults();
        var plan = new HfInstallPlan(repo, quant, "Tern", "tern-q4", repo.Quants.Mmproj[0], null, sampling);
        Assert.False(HfInstall.Checkable(repo.Quants.Mmproj[0]));
        Assert.Equal(HfText.InstallSideNoHash("mmproj-F16.gguf"), HfInstall.PlanProblem(plan, HfLocal.None));
        Assert.Null(HfInstall.PlanProblem(plan with { Vision = null }, HfLocal.None));
    }

    /// <summary>An NVFP4 build's entry marks the build, not the file (2026-12-10, review #64), so a second quant in the same repository stays plain.</summary>
    [Fact]
    public void AnNvfp4Entry_MarksItsBuildOnly()
    {
        var repo = HfTestData.Repo("acme/Acme-NVFP4", [new HfFile("Acme-NVFP4.gguf", 4_000, ShaA)]) with { Revision = Commit };
        var plan = new HfInstallPlan(repo, Quant(repo, "NVFP4"), "Acme", "acme-nvfp4", null, null, HfInstall.Defaults());
        var entry = HfInstall.Entry(plan);

        Assert.Null(entry.Nvfp4);
        Assert.True(Assert.Single(entry.Builds).Nvfp4);
        Assert.Null(HfInstall.Entry(Plan(Acme(), "Q4_K_M")).Builds[0].Nvfp4);
    }

    /// <summary>A repository uncensored by a tag alone writes the flag (2026-12-10, the user's pick), and its model loads uncensored under a plain name.</summary>
    [Fact]
    public void AnUncensoredByTagRepo_WritesTheFlag_AndAnOrdinaryOneNone()
    {
        var repo = HfTestData.Repo("acme/Acme-7B-GGUF", [new HfFile("Acme-7B-Q4_K_M.gguf", 4_000, ShaA)], tags: ["abliterated"]) with { Revision = Commit };
        Assert.True(repo.Uncensored);
        var entry = HfInstall.Entry(Plan(repo, "Q4_K_M"));
        Assert.True(entry.Uncensored);
        Assert.Contains("\"uncensored\": true", EmbeddedCatalogFile.Write(entry), StringComparison.Ordinal);
        var (models, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string> { ["acme/Acme-7B-GGUF.json"] = EmbeddedCatalogFile.Write(entry) });
        Assert.Empty(problems);
        Assert.True(Assert.Single(models).Uncensored);

        var ordinary = HfInstall.Entry(Plan(Acme(), "Q4_K_M"));
        Assert.Null(ordinary.Uncensored);
        Assert.DoesNotContain("uncensored", EmbeddedCatalogFile.Write(ordinary), StringComparison.Ordinal);
    }

    private static HfInstallPlan Plan(HfRepo repo, string label) => new(repo, Quant(repo, label), "Acme 7B", "acme-q4", null, null, HfInstall.Defaults());

    [Fact]
    public void TheGgufsOwnValues_AndAGenerationConfig_ReadAsSets()
    {
        Assert.Null(HfInstall.FromGguf(null));
        Assert.Null(HfInstall.FromGenerationConfig("{\"max_new_tokens\":10}", "a/b"));
        Assert.Equal(0.7, HfInstall.FromGenerationConfig("{\"temperature\":0.7}", "a/b")!.Temperature);
        Assert.Equal("0.6 · 0.95 · 20 · –", HfInstall.SetWords(new LlmSamplingEntry { Temperature = 0.6, TopP = 0.95, TopK = 20 }));
    }

    /// <summary>
    /// A found set is held to the cards' range (2026-12-11, review #13): a temperature the server takes but no card holds is dropped, top_k -1 reads
    /// as 0 (both mean off), and the entry the install writes loads.
    /// </summary>
    [Fact]
    public void AFoundSet_IsHeldToTheCardsRange_AndItsEntryLoads()
    {
        var set = HfInstall.FromGenerationConfig("{\"temperature\":2.5,\"top_k\":-1,\"top_p\":0.9}", "a/b")!;
        Assert.Equal((null, 0, 0.9), (set.Temperature, set.TopK, set.TopP));
        Assert.Null(HfInstall.FromGenerationConfig("{\"temperature\":2.5}", "a/b"));
        Assert.Null(SamplingCards.RangeProblem(set));
        Assert.Equal("temperature must be 0 to 2", SamplingCards.RangeProblem(new LlmSamplingEntry { Temperature = 2.5 }));
        Assert.Equal("top_k must be 0 or more", SamplingCards.RangeProblem(new LlmSamplingEntry { TopK = -1 }));
    }

    [Fact]
    public void TheWontFitQuestion_NamesTheSettings_AndTheVramOnlySentenceOnlyWhileOn()
    {
        var on = new AppSettingsData { EmbeddedVramOnly = true, EmbeddedVramBudget = 91 };
        string asked = EmbeddedLlmText.WontFitQuestion(31L << 30, on, 33_100_000_000);
        Assert.Contains("🚫 Won't fit on this GPU (31.0 GiB) under your settings: ", asked, StringComparison.Ordinal);
        Assert.Contains("VRAM only on, VRAM budget 91%.", asked, StringComparison.Ordinal);
        Assert.Contains("With VRAM only off it would run partly on the CPU", asked, StringComparison.Ordinal);
        Assert.DoesNotContain("With VRAM only off", EmbeddedLlmText.WontFitQuestion(31L << 30, new AppSettingsData { EmbeddedVramOnly = false }, 1), StringComparison.Ordinal);
        Assert.EndsWith("Install anyway?", asked, StringComparison.Ordinal);
    }
}

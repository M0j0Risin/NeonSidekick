using NeonSidekick.Llm;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Speech;

using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded model's pure parts (2026-09-29): the sentinel endpoint, the catalog and the llama.cpp pins, the backend
/// choice, the command line, the settings' ranges and the wording.
/// </summary>
public class EmbeddedLlmCoreTests
{
    // ── The sentinel ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("embedded", true)]
    [InlineData(" EMBEDDED ", true)]
    [InlineData("http://embedded.localhost/v1", true)]
    [InlineData("http://EMBEDDED.LOCALHOST/v1/", true)]
    [InlineData("http://127.0.0.1:8080/v1", false)]
    [InlineData("local", false)]                        // the name of 2026-09-29 before the rename, no synonym kept
    [InlineData("http://local-llm.invalid/v1", false)]
    [InlineData("http://embedded-llm.invalid/v1", false)]  // the sentinel until later on 2026-09-29, no synonym kept either
    [InlineData("http://localhost/v1", false)]
    [InlineData("localhost", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsEmbedded_KnowsTheAliasAndTheSentinel(string? url, bool embedded)
    {
        Assert.Equal(embedded, EmbeddedEndpoint.IsEmbedded(url));
    }

    [Fact]
    public void TheSentinel_IsPinned_AndTheAliasNormalisesToIt()
    {
        Assert.Equal("http://embedded.localhost/v1", EmbeddedEndpoint.BaseUrl.AbsoluteUri);
        Assert.Equal(EmbeddedEndpoint.BaseUrl, LlmEndpoint.NormalizeBaseUrl("embedded"));
        Assert.Equal(EmbeddedEndpoint.BaseUrl, LlmEndpoint.NormalizeBaseUrl(" Embedded "));
        Assert.Equal("Embedded", EmbeddedEndpoint.ServerName);
        Assert.True(EmbeddedEndpoint.ServerName.Length <= App.SettingsMenu.ServerNameWidth);
        Assert.False(EmbeddedEndpoint.IsEmbedded((Uri?)null));
    }

    [Fact]
    public void AnEndpoint_PostsToItsLiveUrl_WhenItHasOne()
    {
        var plain = new LlmEndpoint(new Uri("http://127.0.0.1:1234/v1"), "m", "k", "configured");
        Assert.Equal(plain.BaseUrl, plain.WireUrl);

        var embedded = new LlmEndpoint(EmbeddedEndpoint.BaseUrl, "gemma-4-e2b", "k", "embedded") { LiveUrl = new Uri("http://127.0.0.1:5000/v1") };
        Assert.Equal(new Uri("http://127.0.0.1:5000/v1"), embedded.WireUrl);
        Assert.Equal(embedded.LiveUrl, (embedded with { ModelId = "x" }).LiveUrl);   // a bot's borrowed copy keeps it

        using var client = new OpenAICompatibleChatClient(embedded, TimeSpan.FromSeconds(5));
        Assert.Equal(EmbeddedEndpoint.BaseUrl, client.Endpoint.BaseUrl);          // what the user sees stays the sentinel
        Assert.Equal(new Uri("http://127.0.0.1:5000/v1"), client.Endpoint.WireUrl);
    }

    // ── The catalog ─────────────────────────────────────────────────────────

    [Fact]
    public void TheCatalog_IsTheUsersFortyOne_InOrder_PinnedToACommit()
    {
        // Alphabetical by name, so each model's builds sit together (2026-09-29, the user's call); one name's builds by size.
        // The eleven of the morning, then the 26B A4B and 31B builds and the Qwens of later that day (the user's picks), then
        // esatapedico's NVFP4 tiers, in their size order (which is their tiers' order); Unsloth's Muse Glimmer 30B pair on 2026-09-30;
        // the E2B's and E4B's Q5/Q6/Q8/BF16 builds on 2026-10-05. The uncensored builds (HauhauCS's, TrevorJS's Muse Glimmer) left on 2026-12-12
        // (the user's ask: /hf installs them); the fifty until then. Qwen4 35B A3B's three replaced Qwen3.6 35B A3B's two on 2026-12-13 (the user's call).
        // Gemma 4 31B's Q2 and Q3 on 2027-01-01 (the user's ask): its smallest build was 18.8 GB until then.
        Assert.Equal(
            ["gemma-4-12b", "gemma-4-12b-q5", "gemma-4-12b-q6", "gemma-4-12b-bf16", "gemma-4-12b-qat",
             "gemma-4-26b-a4b", "gemma-4-26b-a4b-q5", "gemma-4-26b-a4b-q6", "gemma-4-26b-a4b-qat",
             "gemma-4-31b-q2", "gemma-4-31b-q3", "gemma-4-31b", "gemma-4-31b-q5", "gemma-4-31b-qat",
             "gemma-4-e2b", "gemma-4-e2b-q5", "gemma-4-e2b-q6", "gemma-4-e2b-q8", "gemma-4-e2b-bf16",
             "gemma-4-e4b", "gemma-4-e4b-q5", "gemma-4-e4b-q6", "gemma-4-e4b-q8", "gemma-4-e4b-bf16", "gemma-4-e4b-qat",
             "muse-glimmer-30b", "muse-glimmer-30b-q5",
             "qwen3.8-27b", "qwen3.8-27b-q5", "qwen3.8-27b-q6",
             "qwen3.8-27b-nvfp4-very-low", "qwen3.8-27b-nvfp4-compact-low", "qwen3.8-27b-nvfp4-low", "qwen3.8-27b-nvfp4-medium", "qwen3.8-27b-nvfp4-mid-high", "qwen3.8-27b-nvfp4-high", "qwen3.8-27b-nvfp4-very-high", "qwen3.8-27b-nvfp4-highest",
             "qwen4-35b-a3b-q2", "qwen4-35b-a3b-q3", "qwen4-35b-a3b"],
            EmbeddedModelCatalog.Models.Select(m => m.Id));
        foreach (var name in EmbeddedModelCatalog.Models.GroupBy(m => m.Display))
        {
            Assert.Equal(name.Select(m => m.Model.Bytes).Order(), name.Select(m => m.Model.Bytes));
        }

        Assert.Equal(EmbeddedModelCatalog.Models.Select(m => m.Display).Order(StringComparer.Ordinal), EmbeddedModelCatalog.Models.Select(m => m.Display));
        foreach (var model in EmbeddedModelCatalog.Models)
        {
            Assert.Matches("^[a-z0-9.-]+$", model.Id);
            Assert.Matches("^[0-9a-f]{40}$", model.Revision);
            Assert.Matches("^[0-9a-f]{64}$", model.Model.Sha256);
            Assert.EndsWith(".gguf", model.Model.Name);
            Assert.True(model.Model.Bytes > 1_000_000_000, model.Model.Name);
            Assert.Matches("^[0-9a-f]{64}$", model.Mmproj!.Sha256);   // every model reads images (Qwen3.8, text only, left the same day)
            Assert.EndsWith(".gguf", model.Mmproj.Name);
            Assert.Contains("mmproj", model.Mmproj.Name, StringComparison.OrdinalIgnoreCase);
            Assert.True(model.Mmproj.Bytes > 100_000_000, model.Mmproj.Name);
            Assert.Same(model, EmbeddedModelCatalog.Find(model.Id.ToUpperInvariant()));
        }

        string[] qatBalanced = ["gemma-4-12b-qat-uncensored", "gemma-4-26b-a4b-qat-uncensored", "gemma-4-31b-qat-uncensored"];
        Assert.All(EmbeddedModelCatalog.Models.Where(m => m.Id.StartsWith("gemma-4-", StringComparison.Ordinal) && !qatBalanced.Contains(m.Id)), m => Assert.Equal(new EmbeddedSampling(1.0, 0.95, 64), m.Sampling));
        Assert.All(qatBalanced, id => Assert.Null(EmbeddedModelCatalog.Find(id)));   // HauhauCS's QAT Balanced builds and their card left on 2026-12-12 (the user's ask); 0.6/0.9/64 until then
        Assert.All(EmbeddedModelCatalog.Models.Where(m => m.Id.StartsWith("qwen", StringComparison.Ordinal)), m => Assert.Equal(new EmbeddedSampling(1.0, 0.95, 20), m.Sampling));   // Qwen's "thinking, general"
        Assert.All(EmbeddedModelCatalog.Models.Where(m => m.Id.StartsWith("muse-", StringComparison.Ordinal)), m => Assert.Equal(new EmbeddedSampling(1.0, 0.95, 64), m.Sampling));   // Meta's card
        Assert.Null(EmbeddedModelCatalog.Find("qwen3.8-9b"));   // left the catalog (2026-09-29, the user's call); the 27B came back later that day

        // MTP (2026-09-29, "using the drafters where available"): a drafter per Gemma 4 repository that ships one, the
        // Qwen3.8 builds' head in their weights; every built-in has one since Qwen3.6 35B A3B, which had none, retired on 2026-12-13.
        Assert.DoesNotContain(EmbeddedModelCatalog.Models, m => !m.HasMtp);
        Assert.Equal(["qwen3.8-27b", "qwen3.8-27b-q5", "qwen3.8-27b-q6", "qwen3.8-27b-nvfp4-very-low", "qwen3.8-27b-nvfp4-compact-low", "qwen3.8-27b-nvfp4-low", "qwen3.8-27b-nvfp4-medium", "qwen3.8-27b-nvfp4-mid-high", "qwen3.8-27b-nvfp4-high", "qwen3.8-27b-nvfp4-very-high", "qwen3.8-27b-nvfp4-highest"], EmbeddedModelCatalog.Models.Where(m => m.MtpHead).Select(m => m.Id));
        Assert.All(EmbeddedModelCatalog.Models.Where(m => m.MtpHead), m => Assert.Null(m.Drafter));   // one or the other
        foreach (var model in EmbeddedModelCatalog.Models.Where(m => m.Drafter is not null && m.Draft == DraftKind.Mtp))
        {
            Assert.StartsWith("mtp-gemma-4-", model.Drafter!.Name, StringComparison.Ordinal);
            Assert.Matches("^[0-9a-f]{64}$", model.Drafter.Sha256);
            Assert.InRange(model.Drafter.Bytes, 50_000_000, 600_000_000);
        }

        // DFlash (2026-09-30): Muse Glimmer's block-diffusion drafter, a file of its own, never a head; Qwen4 35B A3B's under MTP/ (2026-12-13).
        Assert.Equal(["muse-glimmer-30b", "muse-glimmer-30b-q5", "qwen4-35b-a3b-q2", "qwen4-35b-a3b-q3", "qwen4-35b-a3b"], EmbeddedModelCatalog.Models.Where(m => m.Draft == DraftKind.DFlash).Select(m => m.Id));
        foreach (var model in EmbeddedModelCatalog.Models.Where(m => m.Draft == DraftKind.DFlash))
        {
            Assert.False(model.MtpHead);
            Assert.StartsWith("dflash-", EmbeddedModelCatalog.DiskName(model.Drafter!), StringComparison.Ordinal);
            Assert.Matches("^[0-9a-f]{64}$", model.Drafter!.Sha256);
            Assert.InRange(model.Drafter.Bytes, 100_000_000, 2_000_000_000);   // Qwen4's is 431 MB
        }

        Assert.Null(EmbeddedModelCatalog.Find("gemma-3"));
        Assert.Null(EmbeddedModelCatalog.Find(null));
    }

    [Fact]
    public void TheCatalogsUrls_AndSizes_ArePinned()
    {
        var e4b = EmbeddedModelCatalog.Find("gemma-4-e4b-qat")!;
        Assert.Equal("https://huggingface.co/unsloth/gemma-4-E4B-it-qat-GGUF/resolve/8c5a9e4fd5482e2be20fe0bf013b4c262a8f4265/gemma-4-E4B-it-qat-UD-Q4_K_XL.gguf", EmbeddedModelCatalog.Url(e4b, e4b.Model).AbsoluteUri);
        Assert.Equal("https://huggingface.co/unsloth/gemma-4-E4B-it-qat-GGUF/resolve/8c5a9e4fd5482e2be20fe0bf013b4c262a8f4265/mmproj-F16.gguf", EmbeddedModelCatalog.Url(e4b, e4b.Mmproj!).AbsoluteUri);
        Assert.Equal("https://huggingface.co/unsloth/gemma-4-E4B-it-qat-GGUF/resolve/8c5a9e4fd5482e2be20fe0bf013b4c262a8f4265/mtp-gemma-4-E4B-it.gguf", EmbeddedModelCatalog.Url(e4b, e4b.Drafter!).AbsoluteUri);
        Assert.Equal(4_215_695_776L + 990_372_672L + 59_678_016L, EmbeddedModelCatalog.TotalBytes(e4b));   // the drafter counts (2026-09-29)
        Assert.Equal("5.3 GB", ModelStore.SizeLabel(EmbeddedModelCatalog.TotalBytes(e4b)));

        var uncensored = FixtureCatalog.Model("gemma-4-e4b-uncensored");   // a fixture since 2026-12-12, as an /hf install would be
        Assert.Equal("https://huggingface.co/HauhauCS/Gemma-4-E4B-Uncensored-HauhauCS-Aggressive/resolve/45b6a334b4bcd1d7f37179df58b3b1d66a184e5d/Gemma-4-E4B-Uncensored-HauhauCS-Aggressive-Q4_K_P.gguf", EmbeddedModelCatalog.Url(uncensored, uncensored.Model).AbsoluteUri);
        Assert.Equal("Q4_K_P", uncensored.Quant);
        Assert.Equal("6.4 GB", ModelStore.SizeLabel(EmbeddedModelCatalog.TotalBytes(uncensored)));

        // The ones of later on 2026-09-29, the 12B's three more builds last, each with its drafter.
        Assert.Equal(["6.2 GB", "8 GB", "7.1 GB", "7.8 GB", "9.2 GB", "11.3 GB", "24.5 GB"],
            new[] { "gemma-4-e4b", "gemma-4-12b", "gemma-4-12b-qat", "gemma-4-12b-qat-uncensored", "gemma-4-12b-q5", "gemma-4-12b-q6", "gemma-4-12b-bf16" }.Select(id => ModelStore.SizeLabel(EmbeddedModelCatalog.TotalBytes(EmbeddedModelCatalog.Find(id, FixtureCatalog.WithBuiltIns)!))));
        // The big ones of later still: the 26B A4B and 31B with drafters, the 26B A4B Balanced and the Qwens without a file.
        Assert.Equal(["18.7 GB", "15.7 GB", "18.2 GB", "18.1 GB", "20.5 GB", "20.2 GB", "24.3 GB", "18.5 GB", "18.9 GB"],
            new[] { "gemma-4-26b-a4b", "gemma-4-26b-a4b-qat", "gemma-4-26b-a4b-qat-uncensored", "gemma-4-26b-a4b-uncensored", "gemma-4-31b", "gemma-4-31b-qat-uncensored", "qwen3.6-35b-a3b-uncensored", "qwen3.8-27b", "qwen3.8-27b-uncensored" }.Select(id => ModelStore.SizeLabel(EmbeddedModelCatalog.TotalBytes(EmbeddedModelCatalog.Find(id, FixtureCatalog.WithBuiltIns)!))));
        var qwen = FixtureCatalog.Model("qwen3.8-27b-uncensored");
        Assert.Equal("https://huggingface.co/HauhauCS/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF/resolve/993a5971fda8f30dd1b7eb2654792ba4415c7460/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-Q4_K_P.gguf", EmbeddedModelCatalog.Url(qwen, qwen.Model).AbsoluteUri);
        // esatapedico's NVFP4 tiers (later still): the repository's tier word as the quant, one shared BF16 projector.
        Assert.Equal(["15.8 GB", "17.3 GB", "24.1 GB"],
            new[] { "qwen3.8-27b-nvfp4-very-low", "qwen3.8-27b-nvfp4-medium", "qwen3.8-27b-nvfp4-highest" }.Select(id => ModelStore.SizeLabel(EmbeddedModelCatalog.TotalBytes(EmbeddedModelCatalog.Find(id)!))));
        var nvfp4 = EmbeddedModelCatalog.Find("qwen3.8-27b-nvfp4-compact-low")!;
        Assert.Equal(("Qwen3.8 27B NVFP4", "COMPACT-LOW"), (nvfp4.Display, nvfp4.Quant));
        Assert.Equal("https://huggingface.co/esatapedico/Qwen3.8-27B-NVFP4-MTP-GGUF/resolve/eabbe50f64837c4056ecd62f6348e0a0a2c572bb/Qwen3.8-27B-NVFP4-MTP-COMPACT-LOW.gguf", EmbeddedModelCatalog.Url(nvfp4, nvfp4.Model).AbsoluteUri);
        Assert.Equal("https://huggingface.co/esatapedico/Qwen3.8-27B-NVFP4-MTP-GGUF/resolve/eabbe50f64837c4056ecd62f6348e0a0a2c572bb/mmproj-BF16.gguf", EmbeddedModelCatalog.Url(nvfp4, nvfp4.Mmproj!).AbsoluteUri);
        Assert.All(EmbeddedModelCatalog.Models.Where(m => m.Repository == nvfp4.Repository), m => Assert.Equal(nvfp4.Mmproj, m.Mmproj));
        var gemma31 = FixtureCatalog.Model("gemma-4-31b-qat-uncensored");
        Assert.Equal("https://huggingface.co/HauhauCS/Gemma4-31B-QAT-Uncensored-HauhauCS-Balanced-MTP/resolve/9654466e82d83f5ebfe1518a369bc5900873abb1/mtp-gemma-4-31B-it.gguf", EmbeddedModelCatalog.Url(gemma31, gemma31.Drafter!).AbsoluteUri);
        Assert.All(EmbeddedModelCatalog.Models.Where(m => m.Repository == "unsloth/gemma-4-26B-A4B-it-GGUF"), m => Assert.Equal(EmbeddedModelCatalog.Find("gemma-4-26b-a4b")!.Drafter, m.Drafter));   // one repository, one drafter
        var balanced = FixtureCatalog.Model("gemma-4-12b-qat-uncensored");
        Assert.Equal("https://huggingface.co/HauhauCS/Gemma4-12B-QAT-Uncensored-HauhauCS-Balanced/resolve/ae8045ac2bd216293ca49a3065da2c942dde4b68/mmproj-Gemma4-12B-QAT-Uncensored-HauhauCS-Balanced-BF16.gguf", EmbeddedModelCatalog.Url(balanced, balanced.Mmproj!).AbsoluteUri);
        var bf16 = EmbeddedModelCatalog.Find("gemma-4-12b-bf16")!;
        Assert.Equal("https://huggingface.co/unsloth/gemma-4-12b-it-GGUF/resolve/fc034cfff751157913579611efad8462ac1be606/gemma-4-12b-it-BF16.gguf", EmbeddedModelCatalog.Url(bf16, bf16.Model).AbsoluteUri);
        Assert.Equal(("BF16", "UD-Q5_K_XL", "UD-Q6_K_XL"), (bf16.Quant, EmbeddedModelCatalog.Find("gemma-4-12b-q5")!.Quant, EmbeddedModelCatalog.Find("gemma-4-12b-q6")!.Quant));
        Assert.All(EmbeddedModelCatalog.Models.Where(m => m.Repository == "unsloth/gemma-4-12b-it-GGUF"), m => Assert.Equal(EmbeddedModelCatalog.Find("gemma-4-12b")!.Mmproj, m.Mmproj));   // one repository, one projector

        // Muse Glimmer 30B (2026-09-30): Unsloth's Q4/Q5 with the Q8_0 projector and the DFlash drafter, all three counted.
        var muse = EmbeddedModelCatalog.Find("muse-glimmer-30b")!;
        const string museBase = "https://huggingface.co/unsloth/Muse-Glimmer-30B-GGUF/resolve/faa5b025c584459c13febfa5c59883516710ae39/";
        Assert.Equal(museBase + "Muse-Glimmer-30B-UD-Q4_K_XL.gguf", EmbeddedModelCatalog.Url(muse, muse.Model).AbsoluteUri);
        Assert.Equal(museBase + "mmproj-Muse-Glimmer-30B-Q8_0.gguf", EmbeddedModelCatalog.Url(muse, muse.Mmproj!).AbsoluteUri);
        Assert.Equal(museBase + "dflash-kquant.gguf", EmbeddedModelCatalog.Url(muse, muse.Drafter!).AbsoluteUri);
        Assert.Equal(15_878_222_368L + 2_051_685_088L + 1_631_205_312L, EmbeddedModelCatalog.TotalBytes(muse));
        Assert.Equal(["19.6 GB", "25.5 GB"],
            new[] { "muse-glimmer-30b", "muse-glimmer-30b-q5" }.Select(id => ModelStore.SizeLabel(EmbeddedModelCatalog.TotalBytes(EmbeddedModelCatalog.Find(id)!))));
        Assert.Equal(("Muse Glimmer 30B", "UD-Q5_K_XL"), (EmbeddedModelCatalog.Find("muse-glimmer-30b-q5")!.Display, EmbeddedModelCatalog.Find("muse-glimmer-30b-q5")!.Quant));
        Assert.All(EmbeddedModelCatalog.Models.Where(m => m.Repository == muse.Repository), m => Assert.Equal((muse.Mmproj, muse.Drafter), (m.Mmproj, m.Drafter)));   // one repository, one projector and drafter

        // TrevorJS's uncensored Muse Glimmer (2026-11-06): its own repository's weights and F16 projector, no drafter.
        var museUncensored = FixtureCatalog.Model("muse-glimmer-30b-uncensored");
        const string trevorBase = "https://huggingface.co/TrevorJS/Muse-Glimmer-30B-uncensored-GGUF/resolve/ce4ff13f8b7794f558f5655a17fdefae19fa0200/";
        Assert.Equal(trevorBase + "Muse-Glimmer-30B-abliterated-s1.0-Q4_K_M.gguf", EmbeddedModelCatalog.Url(museUncensored, museUncensored.Model).AbsoluteUri);
        Assert.Equal(trevorBase + "mmproj-Muse-Glimmer-30B-abliterated-s1.0-F16.gguf", EmbeddedModelCatalog.Url(museUncensored, museUncensored.Mmproj!).AbsoluteUri);
        Assert.Null(museUncensored.Drafter);
        Assert.True(museUncensored.Uncensored);
        Assert.True(museUncensored.ToolCalls);
        Assert.Equal(EmbeddedModelCatalog.Find("muse-glimmer-30b")!.Sampling, museUncensored.Sampling);
        Assert.Equal("20.8 GB", ModelStore.SizeLabel(EmbeddedModelCatalog.TotalBytes(museUncensored)));

        // The E2B's and E4B's four more builds (2026-10-05): the pinned commits, each name's projector and drafter shared.
        Assert.Equal(["5.4 GB", "5.8 GB", "6.4 GB", "10.4 GB", "7.7 GB", "8.5 GB", "9.8 GB", "16.1 GB"],
            new[] { "gemma-4-e2b-q5", "gemma-4-e2b-q6", "gemma-4-e2b-q8", "gemma-4-e2b-bf16", "gemma-4-e4b-q5", "gemma-4-e4b-q6", "gemma-4-e4b-q8", "gemma-4-e4b-bf16" }.Select(id => ModelStore.SizeLabel(EmbeddedModelCatalog.TotalBytes(EmbeddedModelCatalog.Find(id)!))));
        var e2bQ8 = EmbeddedModelCatalog.Find("gemma-4-e2b-q8")!;
        Assert.Equal(("Gemma 4 E2B", "UD-Q8_K_XL"), (e2bQ8.Display, e2bQ8.Quant));
        Assert.Equal("https://huggingface.co/unsloth/gemma-4-E2B-it-GGUF/resolve/0314792d7f1f7e229411f620751375812bb9faf2/gemma-4-E2B-it-UD-Q8_K_XL.gguf", EmbeddedModelCatalog.Url(e2bQ8, e2bQ8.Model).AbsoluteUri);
        var e4bBf16 = EmbeddedModelCatalog.Find("gemma-4-e4b-bf16")!;
        Assert.Equal("https://huggingface.co/unsloth/gemma-4-E4B-it-GGUF/resolve/bfc15c382204943c3a8fff0c750b94ae2364d7a3/gemma-4-E4B-it-BF16.gguf", EmbeddedModelCatalog.Url(e4bBf16, e4bBf16.Model).AbsoluteUri);
        foreach (string id in new[] { "gemma-4-e2b", "gemma-4-e4b" })
        {
            var first = EmbeddedModelCatalog.Find(id)!;
            Assert.Equal(5, EmbeddedModelCatalog.Models.Count(m => m.Repository == first.Repository));
            Assert.All(EmbeddedModelCatalog.Models.Where(m => m.Repository == first.Repository), m => Assert.Equal((first.Revision, first.Mmproj, first.Drafter), (m.Revision, m.Mmproj, m.Drafter)));
        }
    }

    /// <summary>
    /// Each model's weights in its own folder; its projector and drafter in _shared, one path per file (2026-10-06): the builds
    /// of one repository share theirs, and the many mmproj-F16.gguf of different repositories never collide.
    /// </summary>
    [Fact]
    public void EachModel_HasItsOwnFolder_SoTheTwoMmprojF16sNeverCollide()
    {
        string dir = Path.Combine("C:", "home", "models", "llm");
        var weightsPaths = EmbeddedModelCatalog.Models.Select(m => EmbeddedModelCatalog.WeightsSpec(dir, m).Path).ToList();
        Assert.Equal(41, weightsPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count());   // 50 until the uncensored builds left (2026-12-12); 38 until Qwen4 (2026-12-13); 39 until the 31B's Q2 and Q3 (2027-01-01)
        var shared = EmbeddedModelCatalog.Models
            .SelectMany(m => new[] { (m.Mmproj!, EmbeddedModelCatalog.MmprojSpec(dir, m)!.Path), (m.Drafter, EmbeddedModelCatalog.DrafterSpec(dir, m)?.Path) })
            .Where(f => f.Item1 is not null)
            .Select(f => (Sha: f.Item1!.Sha256, Path: f.Item2!))
            .ToList();
        Assert.Equal(41 + 30, shared.Count);   // the projectors and the 30 drafters (39 + 28 until the 31B's Q2 and Q3, 2027-01-01; 50 + 28 until the uncensored builds left, 2026-12-12; Qwen4's three in, 2026-12-13) (Muse Glimmer's two DFlash ones since 2026-09-30, the E2B's and E4B's eight more builds' since 2026-10-05)
        Assert.All(shared, f => Assert.StartsWith(EmbeddedModelCatalog.SharedFolder(dir) + Path.DirectorySeparatorChar, f.Path, StringComparison.Ordinal));
        int files = shared.Select(f => f.Sha).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Assert.Equal(files, shared.Select(f => f.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());   // a path per file, and a file per path
        Assert.True(files < shared.Count);

        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var weights = EmbeddedModelCatalog.WeightsSpec(dir, e2b);
        Assert.Equal(Path.Combine(dir, "gemma-4-e2b", "gemma-4-E2B-it-UD-Q4_K_XL.gguf"), weights.Path);
        Assert.Equal(ModelFormat.Gguf, weights.Format);
        Assert.True(weights.Resumable);
        Assert.Equal(e2b.Model.Sha256, weights.Sha256);
        Assert.Equal(e2b.Model.Bytes, weights.ApproxBytes);
        Assert.Equal("Gemma 4 E2B vision", EmbeddedModelCatalog.MmprojSpec(dir, e2b)!.Display);
        var drafter = EmbeddedModelCatalog.DrafterSpec(dir, e2b)!;
        Assert.Equal(Path.Combine(dir, "_shared", e2b.Drafter!.Sha256[..16] + "-mtp-gemma-4-E2B-it.gguf"), drafter.Path);
        Assert.Equal(("Gemma 4 E2B MTP", e2b.Drafter!.Sha256, true), (drafter.Display, drafter.Sha256, drafter.Resumable));
        Assert.Null(EmbeddedModelCatalog.DrafterSpec(dir, EmbeddedModelCatalog.Find("qwen3.8-27b")!));   // its head is in the weights
        var museModel = EmbeddedModelCatalog.Find("muse-glimmer-30b")!;
        var muse = EmbeddedModelCatalog.DrafterSpec(dir, museModel)!;
        Assert.Equal((EmbeddedModelCatalog.SharedPath(dir, museModel.Drafter!), "Muse Glimmer 30B DFlash"), (muse.Path, muse.Display));
        Assert.EndsWith("-dflash-kquant.gguf", muse.Path, StringComparison.Ordinal);
    }

    // ── The llama.cpp pins ──────────────────────────────────────────────────

    [Fact]
    public void TheRelease_IsPinned_PerBackend()
    {
        Assert.Matches("^b[0-9]+$", LlamaRelease.Tag);
        Assert.Equal(["llama-b13146-bin-win-cuda-13.5-x64.zip", "cudart-llama-bin-win-cuda-13.5-x64.zip"], LlamaRelease.Assets(LlamaBackend.Cuda).Select(a => a.Name));
        Assert.Equal(["llama-b13146-bin-win-vulkan-x64.zip"], LlamaRelease.Assets(LlamaBackend.Vulkan).Select(a => a.Name));
        Assert.Equal(["llama-b13146-bin-win-cpu-x64.zip"], LlamaRelease.Assets(LlamaBackend.Cpu).Select(a => a.Name));
        foreach (var backend in Enum.GetValues<LlamaBackend>())
        {
            Assert.All(LlamaRelease.Assets(backend), a => Assert.Matches("^[0-9a-f]{64}$", a.Sha256));
            Assert.Contains(LlamaRelease.ServerFile(backend), LlamaRelease.RequiredFiles(backend));
            Assert.Contains(backend == LlamaBackend.Metal ? "libmtmd.1.dylib" : "mtmd.dll", LlamaRelease.RequiredFiles(backend));
        }

        Assert.Contains("cudart64_13.dll", LlamaRelease.RequiredFiles(LlamaBackend.Cuda));
        Assert.Contains("ggml-vulkan.dll", LlamaRelease.RequiredFiles(LlamaBackend.Vulkan));
        Assert.Equal("https://github.com/ggml-org/llama.cpp/releases/download/b13146/llama-b13146-bin-win-vulkan-x64.zip", LlamaRelease.Url(LlamaRelease.Assets(LlamaBackend.Vulkan)[0]).AbsoluteUri);
        Assert.Equal(Path.Combine("C:", "home", "llama", LlamaRelease.Tag + "-cuda"), LlamaRelease.Folder(Path.Combine("C:", "home", "llama"), LlamaBackend.Cuda));
        Assert.Equal("662 MB", ModelStore.SizeLabel(LlamaRelease.Bytes(LlamaBackend.Cuda)));
        Assert.Equal("llama.cpp " + LlamaRelease.Tag + " (vulkan)", EmbeddedLlmText.RuntimeDisplay(LlamaBackend.Vulkan));

        var spec = LlamaRelease.Spec(Path.Combine("C:", "llama"), LlamaBackend.Cuda);
        Assert.Equal(2, spec.Parts.Count);
        Assert.Equal(LlamaRelease.RequiredFiles(LlamaBackend.Cuda), spec.RequiredFiles);
    }

    // ── The backend ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("32.0.16.1088", 610, 88)]
    [InlineData("32.0.15.6094", 560, 94)]
    [InlineData("32.0.15.8000", 580, 0)]
    [InlineData("31.0.15.3623", 536, 23)]
    public void DriverVersion_ReadsNvcudasFileVersion(string fileVersion, int major, int minor)
    {
        Assert.Equal((major, minor), LlamaBackendDetect.DriverVersion(fileVersion));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("32.0.16")]
    [InlineData("a.b.c.d")]
    public void DriverVersion_IsNull_ForAnythingElse(string? fileVersion)
    {
        Assert.Null(LlamaBackendDetect.DriverVersion(fileVersion));
    }

    private static BackendChoice Choose(string setting, bool nvidia, string? version, bool vulkan) =>
        LlamaBackendDetect.Choose(
            setting,
            path => path.EndsWith("nvcuda.dll", StringComparison.Ordinal) ? nvidia : path.EndsWith("vulkan-1.dll", StringComparison.Ordinal) && vulkan,
            _ => version,
            @"C:\Windows\System32");

    [Fact]
    public void Auto_PicksCuda_ForANewEnoughNvidiaDriver()
    {
        Assert.Equal(new BackendChoice(LlamaBackend.Cuda, "NVIDIA driver 610.88"), Choose("auto", true, "32.0.16.1088", true));
    }

    [Fact]
    public void Auto_FallsToVulkan_ForAnOldDriver_OrNoNvidia()
    {
        Assert.Equal(new BackendChoice(LlamaBackend.Vulkan, "NVIDIA driver 560.94 is older than 580"), Choose("auto", true, "32.0.15.6094", true));
        Assert.Equal(new BackendChoice(LlamaBackend.Vulkan, "no NVIDIA driver; Vulkan present"), Choose("auto", false, null, true));
        Assert.Equal(new BackendChoice(LlamaBackend.Vulkan, "NVIDIA driver version unreadable"), Choose("auto", true, null, true));
    }

    [Fact]
    public void Auto_FallsToTheCpu_WithNoGpuDriver()
    {
        Assert.Equal(new BackendChoice(LlamaBackend.Cpu, "no GPU driver found"), Choose("auto", false, null, false));
        Assert.Equal(LlamaBackend.Cpu, Choose("auto", true, "32.0.15.6094", false).Backend);
    }

    [Theory]
    [InlineData("cuda", LlamaBackend.Cuda)]
    [InlineData(" Vulkan ", LlamaBackend.Vulkan)]
    [InlineData("CPU", LlamaBackend.Cpu)]
    public void AForcedBackend_Wins_WhateverTheMachine(string setting, LlamaBackend backend)
    {
        Assert.Equal(new BackendChoice(backend, "forced in settings"), Choose(setting, false, null, false));
        Assert.True(EmbeddedBackends.IsValid(setting, mac: false));
        Assert.False(EmbeddedBackends.IsValid(setting, mac: true));
        Assert.Null(EmbeddedBackends.Forced(setting, mac: true));
    }

    [Fact]
    public void AnUnknownBackend_ReadsAsAuto()
    {
        Assert.Null(EmbeddedBackends.Forced("rocm", mac: false));
        Assert.False(EmbeddedBackends.IsValid("rocm", mac: false));
        Assert.Equal(LlamaBackend.Cuda, Choose("rocm", true, "32.0.16.1088", true).Backend);
        Assert.Equal(["auto", "cuda", "vulkan", "cpu"], EmbeddedBackends.WindowsNames);
        Assert.Null(EmbeddedBackends.Forced("metal", mac: false));   // a Mac's name reads as auto on Windows
        Assert.Equal("must be auto, cuda, vulkan or cpu", EmbeddedBackends.WindowsError);
    }

    // ── A Mac (2026-10-07) ──────────────────────────────────────────────────

    [Theory]
    [InlineData("auto", "Apple Silicon GPU")]
    [InlineData("", "Apple Silicon GPU")]
    [InlineData("cuda", "Apple Silicon GPU")]   // a Windows name in a shared profile reads as auto
    [InlineData(" Metal ", "forced in settings")]
    public void AMac_RunsMetal_WhateverTheSetting(string setting, string reason)
    {
        Assert.Equal(new BackendChoice(LlamaBackend.Metal, reason), LlamaBackendDetect.ChooseMac(setting));
    }

    [Fact]
    public void AMac_OffersAutoAndMetal()
    {
        Assert.Equal(["auto", "metal"], EmbeddedBackends.MacNames);
        Assert.True(EmbeddedBackends.IsValid("METAL", mac: true));
        Assert.False(EmbeddedBackends.IsValid("vulkan", mac: true));
        Assert.Equal(LlamaBackend.Metal, EmbeddedBackends.Forced("metal", mac: true));
        Assert.Equal("must be auto or metal", EmbeddedBackends.MacError);
        Assert.Equal(OperatingSystem.IsMacOS() ? EmbeddedBackends.MacNames : EmbeddedBackends.WindowsNames, EmbeddedBackends.Names);
    }

    [Fact]
    public void TheMetalBuild_IsPinned_WithItsLinksAndTheirFiles()
    {
        var tarball = Assert.Single(LlamaRelease.Assets(LlamaBackend.Metal));
        Assert.Equal(new LlamaAsset("llama-b13146-bin-macos-arm64.tar.gz", 17_276_688, "e00958feecabd205a904fe6a3bab7083ec39bd47ee2915cb926d810cda1f8c32"), tarball);
        Assert.Equal(Speech.ModelFormat.TarGz, Speech.ModelStore.ArchiveFormat(tarball.Name));
        Assert.Equal("metal", LlamaRelease.Name(LlamaBackend.Metal));
        Assert.Equal("llama-server", LlamaRelease.ServerFile(LlamaBackend.Metal));
        Assert.Equal("llama-server.exe", LlamaRelease.ServerFile(LlamaBackend.Cuda));
        Assert.EndsWith(Path.Combine(LlamaRelease.Tag + "-metal", "llama-server"), LlamaRelease.Executable("llama", LlamaBackend.Metal), StringComparison.Ordinal);
        var files = LlamaRelease.RequiredFiles(LlamaBackend.Metal);

        // Every .1 link dyld loads by (b13146's load commands, 2026-12-10), and the versioned file it points at: a dangling link still passes File.Exists.
        foreach (var library in new[] { "libllama-common", "libllama", "libmtmd" })
        {
            Assert.Contains(library + ".1.dylib", files);
            Assert.Contains(library + ".1.1.1.dylib", files);
        }

        foreach (var library in new[] { "libggml", "libggml-base", "libggml-cpu", "libggml-blas", "libggml-metal", "libggml-rpc" })
        {
            Assert.Contains(library + ".1.dylib", files);
            Assert.Contains(library + ".1.2.0.dylib", files);
        }

        Assert.Contains("libllama-server-impl.dylib", files);
    }

    // ── The command line ────────────────────────────────────────────────────

    private static LlamaLaunch Launch(string? mmproj = @"C:\m\mmproj-F16.gguf", int context = 32768, string layers = "auto") =>
        new(@"C:\llama\b12262-cuda\llama-server.exe", LlamaBackend.Cuda, @"C:\m\model.gguf", mmproj, "gemma-4-e2b", context, layers, new EmbeddedSampling(1.0, 0.95, 64));

    [Fact]
    public void Arguments_ArePinned_WithVision()
    {
        Assert.Equal(
            ["-m", @"C:\m\model.gguf", "--mmproj", @"C:\m\mmproj-F16.gguf", "--alias", "gemma-4-e2b", "--host", "127.0.0.1", "--port", "51234", "--api-key", "secret",
             "--jinja", "-c", "32768", "-ngl", "auto", "--parallel", "1", "--no-webui", "--log-colors", "off", "--temp", "1", "--top-p", "0.95", "--top-k", "64",
             "-b", "2048", "-ub", "2048", "-lv", "4"],   // -lv 4 on every start since 2026-12-04: the layer split
            LlamaArguments.Build(Launch(), 51234, "secret"));
    }

    // ── The batch and the KV cache (2026-12-02) ─────────────────────────────

    /// <summary>
    /// <c>-b 2048 -ub 2048</c> on CUDA alone (measured +5% there, nowhere else); a quantized cache's <c>-ctk</c>/<c>-ctv</c>, none for f16
    /// (llama.cpp's default); and either setting in the launch, so a change restarts the server.
    /// </summary>
    [Fact]
    public void Arguments_TheBatchOnCudaAlone_AndAQuantizedCachesTypes()
    {
        var cuda = LlamaArguments.Build(Launch(), 1, "k");
        Assert.Equal(["-b", "2048", "-ub", "2048"], cuda.Skip(cuda.ToList().IndexOf("-b")).Take(4));
        foreach (var backend in new[] { LlamaBackend.Vulkan, LlamaBackend.Cpu, LlamaBackend.Metal })
        {
            var other = LlamaArguments.Build(Launch() with { Backend = backend }, 1, "k");
            Assert.DoesNotContain("-b", other);
            Assert.DoesNotContain("-ub", other);
        }

        Assert.DoesNotContain("-ctk", cuda);
        Assert.Equal(["-ctk", "q8_0", "-ctv", "q8_0", "-lv", "4"], LlamaArguments.Build(Launch(), 1, "k", KvPrecision.Eight).TakeLast(6));
        Assert.Equal(["-ctk", "q4_0", "-ctv", "q4_0", "-lv", "4"], LlamaArguments.Build(Launch() with { Backend = LlamaBackend.Vulkan }, 1, "k", KvPrecision.Four).TakeLast(6));
        Assert.Equal(["-ctk", "q8_0", "-ctv", "q8_0", "-lv", "4"], LlamaArguments.Build(Launch(layers: "all") with { VramOnly = true }, 1, "k", KvPrecision.Eight).TakeLast(6));

        Assert.Equal(Launch(), Launch() with { KvCache = EmbeddedKvCache.Sixteen, FitContext = EmbeddedFitContext.Default });
        Assert.NotEqual(Launch(), Launch() with { KvCache = EmbeddedKvCache.Fit });
        Assert.NotEqual(Launch() with { KvCache = EmbeddedKvCache.Fit }, Launch() with { KvCache = EmbeddedKvCache.Fit, FitContext = 65_536 });
    }

    /// <summary>
    /// The fit probe's line: what changes memory and nothing the tool refuses (no projector, drafter, spec type or server flag); the shared flags
    /// (<c>-m</c>, <c>-c</c>, <c>-ngl</c>, <c>--parallel</c>, the batch) as the server's own; the cache types always named.
    /// </summary>
    [Fact]
    public void FitProbe_MirrorsTheLaunchsMemory_AndNothingTheToolRefuses()
    {
        var launch = Launch(layers: "all") with { DrafterPath = @"C:\m\mtp.gguf", Mtp = true, FitTargetMiB = 819 };
        var probe = LlamaArguments.FitProbe(launch, KvPrecision.Eight, 2000);
        Assert.Equal(["-m", @"C:\m\model.gguf", "-c", "32768", "-ngl", "all", "--fit-target", "2000", "--parallel", "1", "-b", "2048", "-ub", "2048", "-ctk", "q8_0", "-ctv", "q8_0"], probe);
        foreach (string refused in new[] { "--mmproj", "-md", "-ngld", "--spec-type", "--alias", "--port", "--host", "--api-key", "--jinja", "--no-webui" })
        {
            Assert.DoesNotContain(refused, probe);
        }

        var server = LlamaArguments.Build(launch, 1, "k", KvPrecision.Eight).ToList();
        foreach (string shared in new[] { "-m", "-c", "-ngl", "--parallel", "-b", "-ub", "-ctk", "-ctv" })
        {
            Assert.Equal(server[server.IndexOf(shared) + 1], probe[probe.ToList().IndexOf(shared) + 1]);
        }

        var fitted = LlamaArguments.FitProbe(Launch(context: 0) with { Backend = LlamaBackend.Vulkan }, KvPrecision.Sixteen, 1024);
        Assert.DoesNotContain("-c", fitted);   // fit's own context
        Assert.DoesNotContain("-b", fitted);
        Assert.Equal(["-ctk", "f16", "-ctv", "f16"], fitted.TakeLast(4));
    }

    /// <summary>
    /// The server's own margin counts the draft model (2026-12-02, the user's screenshot: an 89% budget ran at ~93%): the budget's, or llama.cpp's
    /// 1024 MiB, plus the draft context and a drafter file; nothing more without drafting; none passed on the CPU or with neither. No draft
    /// micro-batch or draft cache flag is passed (option B, the user's pick).
    /// </summary>
    [Fact]
    public void TheServersFitTarget_CountsTheDraftModel()
    {
        Assert.Equal(819, LlamaArguments.ServerFitTargetMiB(Launch() with { FitTargetMiB = 819 }, 0));
        Assert.Equal(819 + 1344, LlamaArguments.ServerFitTargetMiB(Launch() with { FitTargetMiB = 819, Mtp = true }, 0));
        Assert.Equal(1024 + 1344 + 465, LlamaArguments.ServerFitTargetMiB(Launch() with { Mtp = true, DrafterPath = @"C:\m\mtp.gguf" }, 465L << 20));   // budget off
        Assert.Null(LlamaArguments.ServerFitTargetMiB(Launch(), 0));   // neither: llama.cpp's own default
        Assert.Null(LlamaArguments.ServerFitTargetMiB(Launch() with { Backend = LlamaBackend.Cpu, Mtp = true }, 0));

        var args = LlamaArguments.Build(Launch() with { FitTargetMiB = 3541, Mtp = true }, 1, "k").ToList();
        Assert.Equal("4885", args[args.IndexOf("--fit-target") + 1]);
        Assert.DoesNotContain(args, a => a.StartsWith("--spec-draft-", StringComparison.Ordinal) || a is "-ctkd" or "-ctvd");
    }

    /// <summary>The probe's margin: the launch's (or 1024 MiB) plus the projector's file and compute, and the draft model's share.</summary>
    [Fact]
    public void FitProbe_Margin_CountsWhatTheToolCantSee()
    {
        Assert.Equal(1024, KvFitPicker.MarginMiB(Launch(mmproj: null), 999L << 20, 0));
        Assert.Equal(819 + 900 + 307, KvFitPicker.MarginMiB(Launch() with { FitTargetMiB = 819 }, 900L << 20, 0));
        Assert.Equal(1024 + 1344, KvFitPicker.MarginMiB(Launch(mmproj: null) with { Mtp = true }, 0, 0));   // a head's context (2026-12-02)
        Assert.Equal(1024 + 1344 + 400, KvFitPicker.MarginMiB(Launch(mmproj: null) with { Mtp = true, DrafterPath = @"C:\m\mtp.gguf" }, 0, 400L << 20));
        Assert.Equal(1024, KvFitPicker.MarginMiB(Launch(mmproj: null) with { DrafterPath = @"C:\m\mtp.gguf" }, 0, 400L << 20));   // drafting off
        Assert.Equal(12800, KvFitPicker.FittedContext("-c 12800 -ngl -2\n"));
        Assert.Equal(460_544, KvFitPicker.FittedContext("-c 460544 -ngl -2\n"));   // b13146's whole stdout, Qwen4 35B A3B on an RTX 5090 (2026-12-10)
        Assert.Null(KvFitPicker.FittedContext("failed to fit"));
        Assert.Null(KvFitPicker.FittedContext("-ngl -2"));
    }

    /// <summary>A fake <c>llama-fit-params</c>: each precision's answer by its <c>-ctk</c>, the runs counted.</summary>
    private sealed class FakeFitProbe(Func<string, FitProbeResult> answer) : IFitProbe
    {
        public List<string> Tried { get; } = [];

        public Task<FitProbeResult> RunAsync(string executable, string workingDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            string type = arguments[arguments.ToList().IndexOf("-ctk") + 1];
            Tried.Add(type);
            return Task.FromResult(answer(type));
        }
    }

    private static FitProbeResult Fitted(int context) => new(0, "-c " + context.ToString(System.Globalization.CultureInfo.InvariantCulture) + " -ngl -2");

    private static Task<KvFitPicker.Pick> PickAsync(FakeFitProbe probe, LlamaLaunch launch, string? tool = @"C:\llama\llama-fit-params.exe") =>
        KvFitPicker.PickAsync(probe, tool, launch, 1024, CancellationToken.None);

    /// <summary>
    /// <c>fit</c>'s pick (2026-12-02, option A): full when it reaches the target; else 8-bit when it fits more, stopping at the target; else 4-bit
    /// the same; a lower precision that fits no more means the window is reached, and the more precise one keeps it.
    /// </summary>
    [Fact]
    public async Task ThePick_TheMostPreciseCacheThatReachesTheTarget()
    {
        var target = Launch(context: 0) with { KvCache = EmbeddedKvCache.Fit, FitContext = 131_072 };

        var fullReaches = new FakeFitProbe(_ => Fitted(140_000));
        Assert.Equal(KvPrecision.Sixteen, (await PickAsync(fullReaches, target)).Precision);
        Assert.Equal(["f16"], fullReaches.Tried);

        var eightReaches = new FakeFitProbe(type => Fitted(type == "f16" ? 73_472 : type == "q8_0" ? 138_240 : 250_000));
        var eight = await PickAsync(eightReaches, target);
        Assert.Equal(KvPrecision.Eight, eight.Precision);
        Assert.Equal(["f16", "q8_0"], eightReaches.Tried);
        Assert.False(eight.Warn);
        Assert.Equal("Embedded KV cache fit: 16-bit 73,472, 8-bit 138,240 → 8-bit (context target 128k)", eight.Reason);
        Assert.Equal("138,240 tokens, reaches 128k", eight.Why);   // the settings row's reason (2026-12-02)

        // Within 95% of the target counts (2026-12-02, the user's call): full at 129,792 of 131,072 stays full; at 124,518 it goes on.
        var close = new FakeFitProbe(type => Fitted(type == "f16" ? 129_792 : 232_192));
        Assert.Equal(KvPrecision.Sixteen, (await PickAsync(close, target)).Precision);
        Assert.Equal(["f16"], close.Tried);
        Assert.True(KvFitPicker.Reaches(124_519, 131_072));
        Assert.False(KvFitPicker.Reaches(124_518, 131_072));

        var none = new FakeFitProbe(type => Fitted(type == "f16" ? 40_000 : type == "q8_0" ? 70_000 : 110_000));
        var most = await PickAsync(none, target);
        Assert.Equal(KvPrecision.Four, most.Precision);   // short everywhere: the most context
        Assert.Equal("the most it holds, 110,000 of 128k", most.Why);

        var window = new FakeFitProbe(type => Fitted(type == "f16" ? 32_768 : 32_768));   // a 32k model: the window reached at full
        var held = await PickAsync(window, target);
        Assert.Equal(KvPrecision.Sixteen, held.Precision);
        Assert.Equal(["f16", "q8_0"], window.Tried);   // stopped once 8-bit fit no more
        Assert.Equal("the model's whole window, 32,768 tokens", held.Why);
    }

    /// <summary>A set length: the first precision that holds it (exit 0); a failed run or none at all, full with a warning; a missing tool, full with a warning.</summary>
    [Fact]
    public async Task ThePick_ASetLength_FailuresAndAMissingTool()
    {
        var set = Launch(context: 200_000) with { KvCache = EmbeddedKvCache.Fit };
        var holds = new FakeFitProbe(type => new FitProbeResult(type == "f16" ? 1 : 0, "-c 200000 -ngl -2"));
        var pick = await PickAsync(holds, set);
        Assert.Equal(KvPrecision.Eight, pick.Precision);
        Assert.Equal("Embedded KV cache fit: 16-bit doesn't, 8-bit holds it → 8-bit (context length 200,000)", pick.Reason);
        Assert.Equal("holds 200,000 tokens", pick.Why);

        var nothing = new FakeFitProbe(_ => new FitProbeResult(1, ""));
        var failed = await PickAsync(nothing, set);
        Assert.Equal((KvPrecision.Sixteen, true), (failed.Precision, failed.Warn));
        var unfit = await PickAsync(new FakeFitProbe(_ => new FitProbeResult(-1, "")), Launch(context: 0) with { KvCache = EmbeddedKvCache.Fit });
        Assert.Equal((KvPrecision.Sixteen, true), (unfit.Precision, unfit.Warn));
        Assert.Contains("none reached the context target 128k", unfit.Reason, StringComparison.Ordinal);
        Assert.Equal("none reaches 128k", unfit.Why);
        Assert.Equal("none holds 200,000 tokens", failed.Why);

        var missing = new FakeFitProbe(_ => Fitted(1));
        var gone = await PickAsync(missing, set, tool: null);
        Assert.Equal((KvPrecision.Sixteen, true, EmbeddedLlmText.FitToolMissing), (gone.Precision, gone.Warn, gone.Reason));
        Assert.Empty(missing.Tried);
    }

    /// <summary>
    /// The KV cache row (2026-12-02, the user's ask: as the backend row shows auto's pick): a fixed value as saved; fit with the running server's
    /// pick and why, or "chosen at the next start" with none (or one started under a fixed value).
    /// </summary>
    [Fact]
    public void TheKvCacheRow_ShowsFitsPickAndWhy()
    {
        Assert.Equal("fit 128k (8-bit: 141,568 tokens, reaches 128k)", EmbeddedLlmText.KvRowValue("fit", 131_072, false, new KvChoice(KvPrecision.Eight, EmbeddedLlmText.KvWhyReaches(141_568, 131_072))));
        Assert.Equal("fit 64k (chosen at the next start)", EmbeddedLlmText.KvRowValue("fit", 65_536, false, null));
        Assert.Equal("fit 128k (chosen at the next start)", EmbeddedLlmText.KvRowValue("fit", 131_072, false, new KvChoice(KvPrecision.Four, null)));
        Assert.Equal("fit (8-bit: holds 65,536 tokens)", EmbeddedLlmText.KvRowValue("fit", 131_072, true, new KvChoice(KvPrecision.Eight, EmbeddedLlmText.KvWhyHolds(65_536))));   // a set length is the target   // started under a fixed value
        Assert.Equal("fit 128k (16-bit: the CPU backend)", EmbeddedLlmText.KvRowValue("bogus", 131_072, false, new KvChoice(KvPrecision.Sixteen, EmbeddedLlmText.KvWhyCpu)));   // a bad value is fit
        Assert.Equal("4-bit", EmbeddedLlmText.KvRowValue("4-bit", 131_072, false, new KvChoice(KvPrecision.Eight, "x")));
        Assert.Equal("fit 128k (16-bit: llama-fit-params is missing)", EmbeddedLlmText.KvRowValue("fit", 131_072, false, new KvChoice(KvPrecision.Sixteen, EmbeddedLlmText.KvWhyMissing)));
    }

    /// <summary>The settings' words and values: the fixed ones, fit's order, the factors, the fit target's labels; bad values read as the defaults.</summary>
    [Fact]
    public void TheKvSettings_AreReadAsTheLaunchReadsThem()
    {
        Assert.Equal([EmbeddedKvCache.Fit, EmbeddedKvCache.Sixteen, EmbeddedKvCache.Eight, EmbeddedKvCache.Four], EmbeddedKvCache.Names);
        Assert.Equal(EmbeddedKvCache.Fit, EmbeddedKvCache.Default);
        Assert.Equal(EmbeddedKvCache.Fit, new Settings.AppSettingsData().EmbeddedKvCache);
        Assert.Null(EmbeddedKvCache.Fixed("fit"));
        Assert.Null(EmbeddedKvCache.Fixed("nonsense"));
        Assert.Equal(KvPrecision.Eight, EmbeddedKvCache.Fixed(" 8-BIT "));
        Assert.Equal("16-bit", EmbeddedKvCache.Sixteen);   // "full" until later on 2026-12-02 (the user's call), still read
        Assert.Equal(KvPrecision.Sixteen, EmbeddedKvCache.Fixed("full"));
        Assert.Equal(EmbeddedKvCache.Sixteen, EmbeddedKvCache.Effective("FULL"));
        Assert.Equal(KvPrecision.Four, EmbeddedKvCache.Fixed("q4_0"));
        Assert.Equal(("f16", "q8_0", "q4_0"), (EmbeddedKvCache.CacheType(KvPrecision.Sixteen), EmbeddedKvCache.CacheType(KvPrecision.Eight), EmbeddedKvCache.CacheType(KvPrecision.Four)));
        Assert.Equal((1.0, 8.5 / 16, 4.5 / 16), (EmbeddedKvCache.Factor(KvPrecision.Sixteen), EmbeddedKvCache.Factor(KvPrecision.Eight), EmbeddedKvCache.Factor(KvPrecision.Four)));

        Assert.Equal(131_072, new Settings.AppSettingsData().EmbeddedFitContext);
        Assert.Equal(["32k", "64k", "128k", "192k", "256k"], EmbeddedFitContext.Values.Select(EmbeddedFitContext.Label));
        Assert.Equal(EmbeddedFitContext.Default, EmbeddedFitContext.Effective(100_000));
        Assert.Equal(65_536, EmbeddedFitContext.Parse("64k"));
        Assert.Equal(196_608, EmbeddedFitContext.Parse("196608"));
        Assert.Null(EmbeddedFitContext.Parse("100k"));
        Assert.Equal("llama-fit-params.exe", LlamaRelease.FitParamsFile(LlamaBackend.Cuda));
        Assert.Equal("llama-fit-params", LlamaRelease.FitParamsFile(LlamaBackend.Metal));
    }

    /// <summary>
    /// llama.cpp's refusal of a quantized V cache without flash attention (b12262's line has neither "error" nor "fail", so it is read from the raw
    /// lines): which setting to change; a full cache never gets the words.
    /// </summary>
    [Fact]
    public void AnEarlyExit_AQuantizedCacheWithoutFlashAttention_SaysWhichSettingToChange()
    {
        string raw = "llama_init_from_model: quantized V cache requires flash_attn to be enabled";
        var refused = LlamaServerHost.EarlyExit(1, "the last lines", raw: raw, kv: KvPrecision.Eight);
        Assert.Contains(EmbeddedLlmText.KvNeedsFlashAttention("8-bit"), refused.Message, StringComparison.Ordinal);
        Assert.Equal("Embedded KV cache 8-bit needs flash attention, which this backend doesn't offer; set it to 16-bit or fit", EmbeddedLlmText.KvNeedsFlashAttention("8-bit"));
        Assert.DoesNotContain("flash attention", LlamaServerHost.EarlyExit(1, "the last lines", raw: raw, kv: KvPrecision.Sixteen).Message, StringComparison.Ordinal);
        Assert.DoesNotContain("flash attention", LlamaServerHost.EarlyExit(1, "the last lines", raw: "other", kv: KvPrecision.Four).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The user's Qwen4 35B A3B on b12262 (2026-12-10, CUDA; their log, paths shortened): the lines llama-server printed before it exited. The
    /// three "failed to load model" lines after the cause pushed it out of the error tail.
    /// </summary>
    private static readonly string[] Qwen4OnB12262 =
    [
        "0.00.384.520 I llama_prepare_model_devices: using device CUDA0 (NVIDIA GeForce RTX 5090) (0000:01:00.0) - 30991 MiB free",
        "0.00.456.008 E llama_model_load: error loading model: error loading model vocabulary: unknown pre-tokenizer type: 'qwen4'",
        "0.00.456.015 E llama_model_load_from_file_impl: failed to load model",
        @"0.00.456.018 E cmn  common_init_: failed to load model 'C:\m\Qwen4-35B-A3B-UD-IQ2_XS-00001-of-00002.gguf'",
        @"0.00.456.020 E srv    load_model: failed to load model, 'C:\m\Qwen4-35B-A3B-UD-IQ2_XS-00001-of-00002.gguf'",
        "0.00.456.109 I srv    operator(): operator(): cleaning up before exit...",
        "0.00.457.509 E srv  server_run_i: exiting due to model loading error",
    ];

    /// <summary>
    /// A drafter llama.cpp can't read is named as the drafter, with the setting that leaves it out (2026-12-11, review #27). The draft line is built
    /// from b13146's format string (<c>failed to load draft model, '%s'</c>), not read off a run.
    /// </summary>
    [Fact]
    public void AnEarlyExit_ADrafterTheRuntimeCantRead_NamesTheDrafter()
    {
        string[] lines =
        [
            "0.01.200.001 E llama_model_load: error loading model: error loading model architecture: unknown model architecture: 'dflash2'",
            "0.01.200.002 E llama_model_load_from_file_impl: failed to load model",
            @"0.01.200.003 E srv    load_model: " + LlamaServerHost.DraftLoadRefusal + @", 'C:\m\_shared\drafter.gguf'",
            "0.01.200.004 E srv  server_run_i: exiting due to model loading error",
        ];
        string raw = string.Join("\n", lines);
        var unreadable = LlamaServerHost.EarlyExit(1, LlamaServerHost.ErrorLines(lines), raw: raw, model: "Muse Glimmer");
        Assert.True(unreadable.ModelUnreadable);
        Assert.Equal("the embedded model did not start: " + EmbeddedLlmText.DrafterUnreadable("Muse Glimmer", "unknown model architecture: 'dflash2'"), unreadable.Message);
        Assert.Contains("Embedded drafter", unreadable.Message, StringComparison.Ordinal);
    }

    /// <summary>b12262's <c>llama-fit-params</c> on the same model (2026-12-10, its stderr on a console, so colored).</summary>
    private const string Qwen4FitErrorsOnB12262 =
        "\u001b[34m0.00.288.805\u001b[0m \u001b[31mE llama_model_load: error loading model: error loading model vocabulary: unknown pre-tokenizer type: 'qwen4'\u001b[0m\n"
        + "\u001b[34m0.00.288.811\u001b[0m \u001b[31mE llama_model_load_from_file_impl: failed to load model\u001b[0m\n"
        + "\u001b[34m0.00.288.852\u001b[0m \u001b[31mE common_fit_params: encountered an error while trying to fit params to free device memory: failed to load model\u001b[0m\n"
        + "\u001b[34m0.00.288.855\u001b[0m \u001b[31mE llama_fit_params: failed to fit CLI arguments to free memory, exiting...\u001b[0m\n";

    /// <summary>
    /// A model the runtime can't read (2026-12-10, the user's Qwen4 on b12262): the start says why, names the build, and is marked unreadable so
    /// auto keeps CUDA; an allocation llama.cpp words the same way, or a load report that saw memory run out, stays an ordinary early exit.
    /// </summary>
    [Fact]
    public void AnEarlyExit_AModelTheRuntimeCantRead_SaysWhy_AndIsUnreadable()
    {
        string raw = string.Join("\n", Qwen4OnB12262);
        string tail = LlamaServerHost.ErrorLines(Qwen4OnB12262);
        Assert.StartsWith(Qwen4OnB12262[1] + " / ", tail, StringComparison.Ordinal);   // the cause leads
        Assert.EndsWith(Qwen4OnB12262[^1], tail, StringComparison.Ordinal);
        Assert.Equal("unknown pre-tokenizer type: 'qwen4'", LlamaServerHost.LoadFailure(raw));

        var unreadable = LlamaServerHost.EarlyExit(1, tail, raw: raw, model: "Qwen4 35B A3B");
        Assert.True(unreadable.ModelUnreadable);
        Assert.False(unreadable.PortInUse);
        Assert.Equal("the embedded model did not start: llama.cpp " + LlamaRelease.Tag + " can't load Qwen4 35B A3B: unknown pre-tokenizer type: 'qwen4' (a newer llama.cpp may be needed)",
            unreadable.Message);
        Assert.Equal("llama.cpp " + LlamaRelease.Tag + " can't load the model: x (a newer llama.cpp may be needed)", EmbeddedLlmText.ModelUnreadable(null, "x"));

        // The load report saw memory run out: the old early exit, the fallback kept.
        var memory = LlamaServerHost.EarlyExit(1, tail, raw: raw, model: "Qwen4 35B A3B", outOfMemory: true);
        Assert.False(memory.ModelUnreadable);
        Assert.Contains(Qwen4OnB12262[1], memory.Message, StringComparison.Ordinal);

        foreach (string line in new[]
        {
            "E llama_model_load: error loading model: unable to allocate CUDA0 buffer",
            "error loading model: cudaMalloc failed: out of memory",
            "error loading model: failed to allocate Vulkan0 buffer of size 1073741824",
            "error loading model: ggml_backend_dev_init failed",
        })
        {
            Assert.Null(LlamaServerHost.LoadFailure(line));
            Assert.False(LlamaServerHost.EarlyExit(1, line, raw: line, model: "m").ModelUnreadable);
        }

        // The fit tool's colored stderr reads the same; nothing, or no load line, is no reason.
        Assert.Equal("unknown pre-tokenizer type: 'qwen4'", LlamaServerHost.LoadFailure(Qwen4FitErrorsOnB12262));
        Assert.Null(LlamaServerHost.LoadFailure(null));
        Assert.Null(LlamaServerHost.LoadFailure("main: loading model\nexiting due to HTTP server error"));

        // Without a load line the tail is what it was: the last three error lines, else the last three.
        Assert.Equal("a error / b fail", LlamaServerHost.ErrorLines(["x", "a error", "b fail"]));
        Assert.Equal("x / y / z", LlamaServerHost.ErrorLines(["w", "x", "y", "z"]));
    }

    /// <summary>
    /// A model <c>llama-fit-params</c> can't read (2026-12-10: Qwen4 on b12262 read as "16-bit no fit, 8-bit no fit, 4-bit no fit"): one try, then
    /// 16-bit with the reason, for a set length and the target alike; an allocation's words go on through the precisions.
    /// </summary>
    [Fact]
    public async Task ThePick_AModelTheToolCantRead_StopsAtOnce_InBothBranches()
    {
        foreach (var launch in new[] { Launch(context: 0) with { KvCache = EmbeddedKvCache.Fit }, Launch(context: 200_000) with { KvCache = EmbeddedKvCache.Fit } })
        {
            var probe = new FakeFitProbe(_ => new FitProbeResult(1, "", Qwen4FitErrorsOnB12262));
            var pick = await PickAsync(probe, launch);
            Assert.Equal((KvPrecision.Sixteen, true), (pick.Precision, pick.Warn));
            Assert.Equal("Embedded KV cache fit: llama-fit-params couldn't read the model (unknown pre-tokenizer type: 'qwen4'), so the cache is 16-bit.", pick.Reason);
            Assert.Equal("the model didn't load", pick.Why);
            Assert.Single(probe.Tried);
        }

        var memory = new FakeFitProbe(_ => new FitProbeResult(1, "", "E llama_model_load: error loading model: unable to allocate CUDA0 buffer"));
        var none = await PickAsync(memory, Launch(context: 0) with { KvCache = EmbeddedKvCache.Fit });
        Assert.Equal(EmbeddedKvCache.FitOrder.Length, memory.Tried.Count);
        Assert.Equal("none reaches 128k", none.Why);
    }

    [Fact]
    public void Arguments_WithMtp_DraftWithTheFile_OrTheWeightsOwnHead()
    {
        // A Gemma 4 drafter (2026-09-29): -md and the type, right after the projector.
        var drafted = LlamaArguments.Build(Launch() with { DrafterPath = @"C:\m\mtp-gemma-4-E2B-it.gguf", Mtp = true }, 1, "k");
        Assert.Equal(["-m", @"C:\m\model.gguf", "--mmproj", @"C:\m\mmproj-F16.gguf", "-md", @"C:\m\mtp-gemma-4-E2B-it.gguf", "--spec-type", "draft-mtp", "--alias"], drafted.Take(9));

        // Qwen3.8's head in its weights: the type alone, llama-server drafts on the target's own weights.
        var headed = LlamaArguments.Build(Launch() with { Mtp = true }, 1, "k");
        Assert.DoesNotContain("-md", headed);
        Assert.Equal(["--spec-type", "draft-mtp"], headed.Skip(4).Take(2));

        // Off (or a model without MTP): neither, and a drafter path alone does nothing.
        Assert.DoesNotContain("--spec-type", LlamaArguments.Build(Launch(), 1, "k"));
        Assert.DoesNotContain("-md", LlamaArguments.Build(Launch() with { DrafterPath = @"C:\m\d.gguf" }, 1, "k"));

        // Toggling Embedded drafter changes the launch, so the server restarts.
        Assert.NotEqual(Launch(), Launch() with { Mtp = true });

        // Muse Glimmer's DFlash drafter (2026-09-30): -md and draft-dflash in the same place.
        var dflash = LlamaArguments.Build(Launch() with { DrafterPath = @"C:\m\dflash-kquant.gguf", Mtp = true, Draft = DraftKind.DFlash }, 1, "k");
        Assert.Equal(["-md", @"C:\m\dflash-kquant.gguf", "--spec-type", "draft-dflash", "--alias"], dflash.Skip(4).Take(5));
        Assert.Equal(("draft-mtp", "draft-dflash"), (LlamaArguments.SpecType(DraftKind.Mtp), LlamaArguments.SpecType(DraftKind.DFlash)));
        Assert.NotEqual(Launch() with { Mtp = true }, Launch() with { Mtp = true, Draft = DraftKind.DFlash });
    }

    [WindowsFact]
    public void Arguments_WithoutVision_LeaveTheProjectorOut()
    {
        var args = LlamaArguments.Build(Launch(mmproj: null, context: 0, layers: "all"), 1, "k");
        Assert.DoesNotContain("--mmproj", args);
        Assert.DoesNotContain("-c", args);   // fit (2026-09-30): -c left out, since llama.cpp reads -c 0 as the model's whole window
        Assert.Equal("all", args[args.ToList().IndexOf("-ngl") + 1]);
        Assert.False(Launch(mmproj: null).Vision);
        Assert.True(Launch().Vision);
        Assert.Equal(@"C:\llama\b12262-cuda", Launch().WorkingDirectory);
    }

    [Fact]
    public void ALaunch_EqualsTheSameLaunch_SoTheServerIsReused()
    {
        Assert.Equal(Launch(), Launch());
        Assert.NotEqual(Launch(), Launch(context: 8192));
        Assert.NotEqual(Launch(), Launch(mmproj: null));
        Assert.NotEqual(Launch(), Launch() with { FitTargetMiB = 819 });   // a budget change restarts the server (later on 2026-09-29)
    }

    [Fact]
    public void Arguments_WithAVramBudget_PassTheFitTarget_AfterTheLayers()
    {
        // Later on 2026-09-29 (the user's ask): the margin llama.cpp's fit leaves free, right after -ngl; none without a budget.
        var args = LlamaArguments.Build(Launch() with { FitTargetMiB = 819 }, 1, "k");
        int layers = args.ToList().IndexOf("-ngl");
        Assert.Equal(["-ngl", "auto", "--fit-target", "819", "--parallel"], args.Skip(layers).Take(5));
        Assert.DoesNotContain("--fit-target", LlamaArguments.Build(Launch(), 1, "k"));
    }

    [Fact]
    public void Arguments_WithVramOnly_TraceTheLoad_AndKeepTheDrafterOnTheGpu()
    {
        // 2026-10-01 (the user's ask): -lv 4 last, where the load lines are; -ngld all beside a drafter. The service passes -ngl all.
        var args = LlamaArguments.Build(Launch(layers: "all") with { VramOnly = true, DrafterPath = @"C:\m\mtp.gguf", Mtp = true }, 1, "k");
        Assert.Equal(["-md", @"C:\m\mtp.gguf", "-ngld", "all", "--spec-type"], args.Skip(4).Take(5));
        Assert.Equal(["-lv", "4"], args.TakeLast(2));
        Assert.Equal("4", LlamaArguments.LoadVerbosity);

        // A head in the weights: no drafter file, so no -ngld. Off: no -ngld, and -lv 4 all the same (every start's since 2026-12-04, the layer split).
        Assert.DoesNotContain("-ngld", LlamaArguments.Build(Launch() with { VramOnly = true, Mtp = true }, 1, "k"));
        var off = LlamaArguments.Build(Launch() with { DrafterPath = @"C:\m\mtp.gguf", Mtp = true }, 1, "k");
        Assert.DoesNotContain("-ngld", off);
        Assert.Equal(["-lv", "4"], off.TakeLast(2));
        Assert.NotEqual(Launch(), Launch() with { VramOnly = true });   // a toggle restarts the server
    }

    /// <summary>
    /// The model file isn't mapped where every layer goes on a GPU with memory of its own (2026-12-29, the user's ask: 21 GB of RAM became 2), and is
    /// everywhere else: layers may run from RAM with VRAM only off, and a Mac's GPU shares the computer's memory. Never on the probe's line.
    /// </summary>
    [Theory]
    [InlineData(LlamaBackend.Cuda, true, true)]
    [InlineData(LlamaBackend.Vulkan, true, true)]
    [InlineData(LlamaBackend.Metal, true, false)]
    [InlineData(LlamaBackend.Cpu, true, false)]
    [InlineData(LlamaBackend.Cuda, false, false)]
    [InlineData(LlamaBackend.Vulkan, false, false)]
    public void Arguments_TheFileIsNotMapped_WithVramOnlyOnAGpuOfItsOwn(LlamaBackend backend, bool vramOnly, bool unmapped)
    {
        var launch = Launch(layers: "all") with { Backend = backend, VramOnly = vramOnly };
        var args = LlamaArguments.Build(launch, 1, "k").ToList();
        Assert.Equal(unmapped, LlamaArguments.Unmapped(launch));
        Assert.Equal(unmapped ? ["--load-mode", "none"] : [], args.SkipWhile(a => a != "--load-mode").Take(2));
        Assert.DoesNotContain("--no-mmap", args);   // b13146 refuses the old name
        Assert.DoesNotContain("--load-mode", LlamaArguments.FitProbe(launch, KvPrecision.Sixteen, 1024));
    }

    /// <summary>b11258's load lines at -lv 4, as the 2026-10-01 spike logged them on an RTX 5090 (Qwen3.8 27B NVFP4, CUDA).</summary>
    private static readonly string[] CudaLoad =
    [
        "0.00.564.765 W common_fit_params: failed to fit params to free device memory: n_gpu_layers already set by user to -2, abort",
        "0.02.306.208 I load_tensors: offloaded 66/66 layers to GPU",
        "0.02.306.214 I load_tensors:   CPU_Mapped model buffer size =  2425.00 MiB",
        "0.02.306.215 I load_tensors:        CUDA0 model buffer size = 18865.37 MiB",
        "0.08.429.420 I llama_context:  CUDA_Host  output buffer size =     0.95 MiB",
        "0.08.446.050 I llama_kv_cache:      CUDA0 KV buffer size = 12288.00 MiB",
        "0.08.708.490 I sched_reserve:      CUDA0 compute buffer size =   314.02 MiB",
        "0.08.708.496 I sched_reserve:  CUDA_Host compute buffer size =   212.02 MiB",
    ];

    [Fact]
    public void ALoadReport_ReadsTheLayers_TheHostBuffers_AndAFailedAllocation()
    {
        var report = LlamaLoadReport.Parse(CudaLoad);
        Assert.Equal((66, 66, 0), (report.OffloadedLayers, report.TotalLayers, report.LayersOnCpu));
        Assert.Equal(212.97, report.HostBufferMiB, 2);   // the two CUDA_Host buffers, not CUDA0's or CPU_Mapped
        Assert.False(report.OutOfMemory);   // "failed to fit params" is fit giving up, not an allocation

        // A drafter's load adds its own line; a partial one leaves layers on the CPU. Vulkan's host buffers count the same.
        var partial = LlamaLoadReport.Parse(["load_tensors: offloaded 51/66 layers to GPU", "load_tensors: offloaded 4/4 layers to GPU", "llama_context: Vulkan_Host  output buffer size =     1.00 MiB"]);
        Assert.Equal((55, 70, 15), (partial.OffloadedLayers, partial.TotalLayers, partial.LayersOnCpu));
        Assert.Equal(1.0, partial.HostBufferMiB);
        Assert.Equal(new LayerSplit(51, 66), partial.MainLayers);   // the main model's split, the drafter's 4/4 left out (2026-12-04)
        Assert.Equal(15, partial.MainLayers!.OnCpu);

        // The two backends' failed allocations, as the spike logged them.
        Assert.True(LlamaLoadReport.Parse(["E ggml_backend_cuda_buffer_type_alloc_buffer: allocating 16384.00 MiB on device 0: cudaMalloc failed: out of memory"]).OutOfMemory);
        Assert.True(LlamaLoadReport.Parse(["ggml_vulkan: vk::Device::allocateMemory: ErrorOutOfDeviceMemory"]).OutOfMemory);
        Assert.True(LlamaLoadReport.Parse(["E alloc_tensor_range: failed to allocate Vulkan0 buffer of size 1073741824"]).OutOfMemory);

        var empty = LlamaLoadReport.Parse(["", "srv  llama_server: model loaded"]);
        empty.Add(null);
        Assert.Equal((0, 0, 0.0, false), (empty.TotalLayers, empty.LayersOnCpu, empty.HostBufferMiB, empty.OutOfMemory));
        Assert.True(empty.Loaded);
        Assert.Null(empty.MainLayers);   // no layer line: unknown, the rows blank
        Assert.Equal(new LayerSplit(66, 66), report.MainLayers);
    }

    /// <summary>b13146's load lines at -lv 4 (2026-12-10, the user's Qwen4 35B A3B, CUDA, the weights' load): read as b11258's were.</summary>
    private static readonly string[] CudaLoadB13146 =
    [
        "0.01.449.963 I common_fit_params: successfully fit params to free device memory",
        "0.02.640.357 I load_tensors: offloaded 42/42 layers to GPU",
        "0.02.640.361 I load_tensors:   CPU_Mapped model buffer size =   272.81 MiB",
        "0.02.640.362 I load_tensors:        CUDA0 model buffer size = 12070.71 MiB",
        "0.06.296.364 I llama_context: constructing llama_context",
        "0.06.296.879 I llama_context:  CUDA_Host  output buffer size =     0.95 MiB",
        "0.06.359.164 I llama_kv_cache:      CUDA0 KV buffer size =  5710.00 MiB",
        "0.06.361.016 I llama_memory_recurrent:      CUDA0 RS buffer size =    69.81 MiB",
        "0.06.422.886 I sched_reserve:      CUDA0 compute buffer size =  2263.16 MiB",
        "0.06.422.892 I sched_reserve:  CUDA_Host compute buffer size =   370.19 MiB",
        "0.08.059.589 I srv  server_run_i: model loaded",
    ];

    [Fact]
    public void ALoadReport_ReadsB13146sLinesAsB11258s()
    {
        var report = LlamaLoadReport.Parse(CudaLoadB13146);
        Assert.Equal(new LayerSplit(42, 42), report.MainLayers);
        Assert.Equal(371.14, report.HostBufferMiB, 2);   // the two CUDA_Host buffers
        Assert.False(report.OutOfMemory);
        Assert.True(report.Loaded);
    }

    /// <summary>
    /// An unmapped load's lines (2026-12-29, Ornith 1.5 35B on b13146, CUDA): its embeddings are in a pinned <c>CUDA_Host model</c> buffer, which counts,
    /// so the shared memory measured with it (1,442 MiB) is no spill, and one past the slack still is.
    /// </summary>
    [Fact]
    public void ALoadReport_CountsAnUnmappedLoadsPinnedModelBuffer()
    {
        var report = LlamaLoadReport.Parse(
        [
            "0.00.769.056 I load_tensors: loading model tensors, this can take a while... (load_mode = none)",
            "0.00.842.653 I load_tensors: offloaded 42/42 layers to GPU",
            "0.00.842.658 I load_tensors:        CUDA0 model buffer size = 19902.90 MiB",
            "0.00.842.659 I load_tensors:    CUDA_Host model buffer size =   272.81 MiB",
            "0.03.666.000 I llama_context: constructing llama_context",
            "0.03.666.368 I llama_context:  CUDA_Host  output buffer size =     0.95 MiB",
            "0.03.817.969 I sched_reserve:  CUDA_Host compute buffer size =  1088.09 MiB",
        ]);
        Assert.Equal(1361.85, report.HostBufferMiB, 2);
        Assert.Null(VramSpill.Check(report, 1442L * 1_048_576));
        Assert.Equal(new VramSpill(0, 42, 338), VramSpill.Check(report, 1700L * 1_048_576));
    }

    /// <summary>
    /// Out of memory refuses for VRAM only alone (2026-12-04): every start keeps a report now, and an ordinary start's out-of-memory exit
    /// stays an early exit, which auto's CUDA to Vulkan fallback sees.
    /// </summary>
    [Fact]
    public void AnOutOfMemoryExit_RefusesForVramOnlyAlone()
    {
        var oom = LlamaLoadReport.Parse(["E ggml_backend_cuda_buffer_type_alloc_buffer: allocating 16384.00 MiB on device 0: cudaMalloc failed: out of memory"]);
        Assert.True(LlamaServerHost.RefusesForMemory(vramOnly: true, oom));
        Assert.False(LlamaServerHost.RefusesForMemory(vramOnly: false, oom));
        Assert.False(LlamaServerHost.RefusesForMemory(vramOnly: true, null));
        Assert.False(LlamaServerHost.RefusesForMemory(vramOnly: true, LlamaLoadReport.Parse(CudaLoad)));
    }

    [Fact]
    public void ALoadReport_IsLoadedOnlyAtTheLastLine()
    {
        // The review's finding (2026-10-01): /health may say 200 before the pipe delivered the host buffers; the host waits for this.
        var report = LlamaLoadReport.Parse(CudaLoad);
        Assert.False(report.Loaded);
        report.Add("0.08.947.960 I srv  llama_server: model loaded");
        Assert.True(report.Loaded);
        Assert.False(LlamaLoadReport.Parse(["srv    load_model: loading model 'C:\\m\\model loaded.gguf'"]).Loaded);
    }

    [Fact]
    public void ALoadReport_CountsEachBufferOncePerLoad()
    {
        // The review's finding (2026-10-01): a second reserve of a buffer replaces it, so a repeated line cannot widen the allowance.
        var report = LlamaLoadReport.Parse([.. CudaLoad, "sched_reserve:  CUDA_Host compute buffer size =   212.02 MiB", "sched_reserve:  CUDA_Host compute buffer size =   180.00 MiB"]);
        Assert.Equal(180.95, report.HostBufferMiB, 2);
        Assert.Equal((66, 66), (report.OffloadedLayers, report.TotalLayers));

        // A drafter's load is a load of its own: its buffers add to the weights'.
        var drafted = LlamaLoadReport.Parse([.. CudaLoad, "load_tensors: offloaded 4/4 layers to GPU", "llama_context:  CUDA_Host  output buffer size =     0.95 MiB", "sched_reserve:  CUDA_Host compute buffer size =    20.00 MiB"]);
        Assert.Equal(233.92, drafted.HostBufferMiB, 2);
        Assert.Equal((70, 70, 0), (drafted.OffloadedLayers, drafted.TotalLayers, drafted.LayersOnCpu));

        // A buffer line before any load line still counts.
        Assert.Equal(3.0, LlamaLoadReport.Parse(["llama_context: Vulkan_Host  output buffer size =     3.00 MiB"]).HostBufferMiB);
    }

    /// <summary>
    /// A drafting head inside the weights (2026-12-02, the user's run: Qwen3.8 27B Q5, <c>-ub 2048</c>, VRAM only on): one load, two contexts, each
    /// with its own pinned compute buffer. They add; the head's later re-reserve replaces its own. Counted as one, the main context's 673 MiB was
    /// lost and a clean load (1,350 MiB shared) read as a 756 MiB spill.
    /// </summary>
    [Fact]
    public void ALoadReport_AddsEachContextsBuffers_WithinOneLoad()
    {
        string[] lines =
        [
            "0.02.825.070 I load_tensors: offloaded 66/66 layers to GPU",
            "0.08.495.000 I llama_context: constructing llama_context",
            "0.08.750.833 I sched_reserve:  CUDA_Host compute buffer size =   673.09 MiB",
            "0.08.851.000 I common_speculative_init_result: creating MTP draft context against the target model 'C:\\m\\q.gguf'",
            "0.08.851.100 I llama_context: constructing llama_context",
            "0.08.917.239 I sched_reserve:  CUDA_Host compute buffer size =   593.07 MiB",
            "0.09.726.084 I sched_reserve:  CUDA_Host compute buffer size =   593.07 MiB",   // the head's re-reserve: replaces
        ];
        var report = LlamaLoadReport.Parse(lines);

        Assert.Equal(1266.16, report.HostBufferMiB, 2);
        Assert.Null(VramSpill.Check(report, 1350L << 20));   // the run's shared memory: clean
        Assert.NotNull(VramSpill.Check(report, (1266L + VramSpill.SlackMiB + 100) << 20));   // a real spill past the buffers still shows
    }

    [Theory]
    [InlineData("W ggml_cuda_host_malloc: failed to allocate 512.00 MiB of pinned memory: out of memory")]
    [InlineData("ggml_vulkan: Failed to allocate pinned memory (vk::Device::allocateMemory: ErrorOutOfHostMemory)")]
    [InlineData("W ggml_vulkan: failed to allocate pinned memory: ErrorOutOfDeviceMemory")]
    [InlineData("srv  operator(): failed to allocate a slot")]
    [InlineData("0.00.564.765 W common_fit_params: failed to fit params to free device memory: out of memory target")]
    public void ALoadReport_DoesNotTakeAFallbackWarning_ForAFailedAllocation(string line)
    {
        // The review's finding (2026-10-01): pinned memory that falls back to plain memory is no reason to say "does not fit".
        Assert.False(LlamaLoadReport.Parse([line]).OutOfMemory);
    }

    [Fact]
    public void AVramOnlyLoad_WithNoLayerLine_IsRefusedAsNotChecked()
    {
        // The review's finding (2026-10-01): no load line used to pass as 0 of 0 layers on the CPU.
        Assert.Equal(EmbeddedLlmText.VramNotChecked, LlamaServerHost.VramRefusal(new LlamaLoadReport(), 100L << 20));
        Assert.Equal(EmbeddedLlmText.VramNotChecked, LlamaServerHost.VramRefusal(LlamaLoadReport.Parse(["srv  llama_server: model loaded"]), null));

        var clean = LlamaLoadReport.Parse(CudaLoad);
        Assert.Null(LlamaServerHost.VramRefusal(clean, 344L << 20));
        Assert.Null(LlamaServerHost.VramRefusal(clean, null));
        Assert.Equal(EmbeddedLlmText.VramSpilled(new VramSpill(0, 66, 527)), LlamaServerHost.VramRefusal(clean, 740L << 20));
    }

    [Fact]
    public void TheSpillCheck_AllowsTheHostBuffers_AndASlack_ButNoLayerOnTheCpu()
    {
        // Measured 2026-10-01: a clean load 78-143 MiB over its host buffers, one past free VRAM 527 MiB over.
        Assert.Equal(256, VramSpill.SlackMiB);
        var report = LlamaLoadReport.Parse(CudaLoad);
        Assert.Null(VramSpill.Check(report, 344L << 20));   // the clean load's reading: 131 MiB over
        Assert.Null(VramSpill.Check(report, (213L + 256) << 20));   // the slack itself still passes
        Assert.Null(VramSpill.Check(report, null));   // not read: the layers alone decide
        Assert.Equal(new VramSpill(0, 66, 527), VramSpill.Check(report, 740L << 20));   // the spill's reading
        Assert.Equal(new VramSpill(0, 66, 527), VramSpill.Check(report, 740L << 20, slackMiB: 100));

        var partial = LlamaLoadReport.Parse(["load_tensors: offloaded 51/66 layers to GPU"]);
        Assert.Equal(new VramSpill(15, 66, 0), VramSpill.Check(partial, null));
        Assert.Equal(new VramSpill(15, 66, 0), VramSpill.Check(partial, 100L << 20));
    }

    [Theory]
    [InlineData("off", 0)]
    [InlineData(" OFF ", 0)]
    [InlineData("0", 0)]
    [InlineData("50", 50)]
    [InlineData("99", 99)]
    [InlineData("92 %", 92)]
    [InlineData("92%", 92)]
    [InlineData("49", 49)]   // valid since 2026-12-11 (the minimum 10, the user's pick)
    [InlineData("10", 10)]
    [InlineData("10%", 10)]
    [InlineData("9", null)]
    [InlineData("fit", EmbeddedVramBudget.Fit)]   // 2026-12-11, Item #3
    [InlineData(" FIT ", EmbeddedVramBudget.Fit)]
    [InlineData("-1", null)]   // no sign taken: -1 is never fit typed as a number
    [InlineData("100", null)]
    [InlineData("-5", null)]
    [InlineData("half", null)]
    [InlineData("", null)]
    public void VramBudget_HasItsRange(string text, int? expected)
    {
        Assert.Equal(expected, EmbeddedVramBudget.Parse(text));
        if (expected is { } value)
        {
            Assert.True(EmbeddedVramBudget.IsValid(value));
            Assert.Equal(value, EmbeddedVramBudget.Effective(value));
        }
    }

    [Fact]
    public void VramBudget_IsAMarginOfTheRest_InMiB()
    {
        Assert.Equal(EmbeddedVramBudget.Fit, new Settings.AppSettingsData().EmbeddedVramBudget);   // fit since 2026-12-11, the user's pick (91 from 2026-12-02, 89 from 2026-11-12, 92 from 2026-11-06, 91 from 2026-09-30, off before that)
        Assert.Equal(EmbeddedVramBudget.Fit, EmbeddedVramBudget.Default);
        Assert.Equal(819, EmbeddedVramBudget.FitTargetMiB(8L << 30, 90));   // 8 GiB at 90 %: 819.2 MiB left free
        Assert.Equal(1229, EmbeddedVramBudget.FitTargetMiB(24L << 30, 95));
        Assert.Equal(6144, EmbeddedVramBudget.FitTargetMiB(12L << 30, 50));
        Assert.Equal(1966, EmbeddedVramBudget.FitTargetMiB(24L << 30, 92));
        Assert.Equal(0, EmbeddedVramBudget.Effective(9));   // under the minimum, 10 since 2026-12-11
        Assert.Equal(EmbeddedVramBudget.Fit, EmbeddedVramBudget.Effective(EmbeddedVramBudget.Fit));   // fit stays itself, never off
        Assert.Equal("must be fit, off or a whole percent from 10 to 99", EmbeddedVramBudget.Error);
        Assert.Equal("off", EmbeddedVramBudget.OffWord);
        Assert.Equal("fit", EmbeddedVramBudget.FitWord);
        Assert.True(EmbeddedVramBudget.IsValid(10));
        Assert.Equal(28_968, EmbeddedVramBudget.FitTargetMiB(32_187L << 20, 10));
    }

    /// <summary>
    /// Embedded VRAM budget fit (2026-12-11, plan Item #3): the start percent (the saved one, else 95), the floor 1 GiB below 95 on each card, and how
    /// each value reads.
    /// </summary>
    [Fact]
    public void VramBudgetFit_StartsAt95_OrTheSaved_AndStopsAtItsFloor()
    {
        Assert.Equal(95, EmbeddedVramBudget.StartPercent(EmbeddedVramBudget.Fit));
        Assert.Equal(94, EmbeddedVramBudget.StartPercent(EmbeddedVramBudget.Fit, 94));
        Assert.Equal(95, EmbeddedVramBudget.StartPercent(EmbeddedVramBudget.Fit, 97));   // a saved value above the start reads as none
        Assert.Equal(91, EmbeddedVramBudget.StartPercent(91, 94));   // a number is itself, whatever was saved
        Assert.Equal(EmbeddedVramBudget.Off, EmbeddedVramBudget.StartPercent(EmbeddedVramBudget.Off));
        Assert.Equal(EmbeddedVramBudget.Off, EmbeddedVramBudget.StartPercent(7));   // invalid reads as off

        Assert.Equal(92, EmbeddedVramBudget.FitFloor(32_187L << 20));   // the user's RTX 5090
        Assert.Equal(92, EmbeddedVramBudget.FitFloor(32L << 30));
        Assert.Equal(91, EmbeddedVramBudget.FitFloor(24L << 30));
        Assert.Equal(89, EmbeddedVramBudget.FitFloor(16L << 30));
        Assert.Equal(87, EmbeddedVramBudget.FitFloor(12L << 30));
        Assert.Equal(83, EmbeddedVramBudget.FitFloor(8L << 30));
        Assert.Equal(95, EmbeddedVramBudget.FitFloor(0));   // no total read: no room to retry

        Assert.Equal("fit", EmbeddedVramBudget.Word(EmbeddedVramBudget.Fit));
        Assert.Equal("off", EmbeddedVramBudget.Word(0));
        Assert.Equal("92", EmbeddedVramBudget.Word(92));
        Assert.Equal("🎯 VRAM budget: fit", EmbeddedLlmText.VramBudgetButton(EmbeddedVramBudget.Fit));
        Assert.Equal("🎯 VRAM budget: 92%", EmbeddedLlmText.VramBudgetButton(92));
    }

    /// <summary>
    /// The suggested budget (2026-12-11, plan Item #2, the user's log neon-neon-20261211-095047: 288 MiB spilled at 95 % on 32,187 MiB): one point is the
    /// total ÷ 100, so the whole spill is covered at 94; with the budget off, llama.cpp's 1 GiB counts too; under the minimum or with nothing read, none.
    /// </summary>
    [Fact]
    public void VramBudget_Suggest_CoversTheMeasuredSpill()
    {
        long total = 32_187L << 20;   // a point is 321.87 MiB
        Assert.Equal(94, EmbeddedVramBudget.Suggest(95, total, 288));
        Assert.Equal(94, EmbeddedVramBudget.Suggest(95, total, 321));   // just under one point
        Assert.Equal(93, EmbeddedVramBudget.Suggest(95, total, 322));   // one MiB over: two points
        Assert.Equal(95, EmbeddedVramBudget.Suggest(EmbeddedVramBudget.Off, total, 288));   // off: 1024 + 288 MiB free
        Assert.Null(EmbeddedVramBudget.Suggest(12, total, 1000));   // 12 − 4 = 8: under the minimum
        Assert.Equal(10, EmbeddedVramBudget.Suggest(11, total, 300));
        Assert.Null(EmbeddedVramBudget.Suggest(11, total, 400));   // would land at 9
        Assert.Null(EmbeddedVramBudget.Suggest(95, 0, 288));   // no total read
        Assert.Null(EmbeddedVramBudget.Suggest(95, total, 0));   // no spill
    }

    /// <summary>The spill refusal's advice with the settings (2026-12-11, plan Item #2, the user's approved text), its four forms and fit's (Item #3).</summary>
    [Fact]
    public void VramSpilled_WithTheSettings_NamesAPercent()
    {
        var spill = new VramSpill(0, 41, 288);
        const string Head = "it spilled about 288 MiB of shared GPU memory into system RAM, and Embedded VRAM only is on; ";
        const string Tail = "close what else uses the GPU (with Model › One local model off, the app's own models count), or pick a smaller model";
        Assert.Equal(Head + "lower Embedded VRAM budget to 94 % (it's 95 %), " + Tail, EmbeddedLlmText.VramSpilled(spill, new VramAdviceHint(true, 95, 95, 94)));
        Assert.Equal(Head + "set Embedded VRAM budget to 95 %, " + Tail, EmbeddedLlmText.VramSpilled(spill, new VramAdviceHint(true, 0, 0, 95)));
        Assert.Equal(Head + "lower Embedded context length or set it to 0 (fit), " + Tail, EmbeddedLlmText.VramSpilled(spill, new VramAdviceHint(false, 95, 95, null)));
        Assert.Equal(Head + Tail, EmbeddedLlmText.VramSpilled(spill, new VramAdviceHint(true, 12, 12, null)));
        Assert.Equal(Head + "Embedded VRAM budget fit tried 95 % to 92 %: set Embedded VRAM budget to 89 %, " + Tail,
            EmbeddedLlmText.VramSpilled(spill, new VramAdviceHint(true, EmbeddedVramBudget.Fit, 92, 89, 95)));
        Assert.Equal(Head + "Embedded VRAM budget fit tried 95 %: set Embedded VRAM budget to 89 %, " + Tail,
            EmbeddedLlmText.VramSpilled(spill, new VramAdviceHint(true, EmbeddedVramBudget.Fit, 95, 89, 95)));

        var layers = new VramSpill(3, 41, 0);   // layers alone keep the old advice
        Assert.Equal(EmbeddedLlmText.VramSpilled(layers), EmbeddedLlmText.VramSpilled(layers, new VramAdviceHint(true, 95, 95, 94)));
        Assert.Equal("Embedded VRAM budget fit: about 288 MiB spilled at 95 %; starting again at 94 %.", EmbeddedLlmText.FitRetried(288, 95, 94));
    }

    // ── The settings' ranges ────────────────────────────────────────────────

    [Theory]
    [InlineData("auto", "auto")]
    [InlineData(" ALL ", null)]   // a setting value until 2026-12-04, Embedded VRAM only's since
    [InlineData("0", "0")]
    [InlineData("040", "40")]
    [InlineData("999", "999")]
    [InlineData("1000", null)]
    [InlineData("-1", null)]
    [InlineData("half", null)]
    [InlineData("", null)]
    public void GpuLayers_Normalise(string setting, string? expected)
    {
        Assert.Equal(expected, EmbeddedGpuLayers.Normalize(setting));
        Assert.Equal(expected ?? "auto", EmbeddedGpuLayers.Effective(setting));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(512, true)]
    [InlineData(262_145, true)]   // past the old maximum (2026-12-30)
    [InlineData(1_048_576, true)]
    [InlineData(511, false)]
    [InlineData(1_048_577, false)]
    [InlineData(-1, false)]
    public void ContextSize_HasItsRange(int value, bool valid)
    {
        Assert.Equal(valid, EmbeddedContextSize.IsValid(value));
        Assert.Equal(valid ? value : EmbeddedContextSize.Default, EmbeddedContextSize.Effective(value));
    }

    /// <summary>A set length is held to the model's window (2026-12-30); 0 is fit, and a window that says nothing changes nothing.</summary>
    [Theory]
    [InlineData(0, 262_144L, 0)]
    [InlineData(1_048_576, null, 1_048_576)]
    [InlineData(1_048_576, 0L, 1_048_576)]
    [InlineData(1_048_576, -1L, 1_048_576)]
    [InlineData(1_048_576, 262_144L, 262_144)]
    [InlineData(262_144, 262_144L, 262_144)]
    [InlineData(300_000, 1_048_576L, 300_000)]
    [InlineData(300_000, long.MaxValue, 300_000)]
    public void ContextSize_IsHeldToTheModelsWindow(int set, long? window, int expected) =>
        Assert.Equal(expected, EmbeddedContextSize.Within(set, window));

    [Fact]
    public void ContextSize_FitsByDefault()
    {
        // 0 — fit, the largest the VRAM budget holds — since later on 2026-09-29 (the user's call; 32768 until then).
        Assert.Equal(0, EmbeddedContextSize.Default);
        Assert.Equal(0, new Settings.AppSettingsData().EmbeddedContextSize);
        Assert.Equal("must be 0 (fit) or a whole number from 512 to 1048576", EmbeddedContextSize.Error);
    }

    // ── The wording ─────────────────────────────────────────────────────────

    [Fact]
    public void Wording_IsPinned()
    {
        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        // The · and the size in one column down the list (2026-09-29, the user's ask); a paused share last.
        Assert.Equal("installed · 4.2 GB", EmbeddedLlmText.RowDetail(EmbeddedModelState.Installed, 4_170_150_816));
        Assert.Equal("download  · 4.2 GB", EmbeddedLlmText.RowDetail(EmbeddedModelState.Absent, 4_170_150_816));
        Assert.Equal("partial   · 4.2 GB · 42%", EmbeddedLlmText.RowDetail(new EmbeddedModelState(EmbeddedModelStateKind.Partial, 42), 4_170_150_816));
        Assert.Equal(9, EmbeddedLlmText.StateWidth);   // "installed", the longest word
        Assert.Equal("embedded llama.cpp " + LlamaRelease.Tag + " cuda on 127.0.0.1:53121", EmbeddedLlmText.Source(new EmbeddedServerInfo(new Uri("http://127.0.0.1:53121/v1"), 53121, "k", LlamaBackend.Cuda, "m", true)));
        Assert.Equal("Gemma 4 E2B is not installed. Install it now (download 4.3 GB + llama.cpp runtime 662 MB)?", EmbeddedLlmText.InstallQuestion(e2b, LlamaRelease.Bytes(LlamaBackend.Cuda)));   // its MTP drafter counts since 2026-09-29
        Assert.Equal("download 4.3 GB", EmbeddedLlmText.InstallCost(e2b, 0));
        Assert.Equal("Gemma 4 E2B's MTP drafter could not be downloaded, so it starts without MTP: timed out", EmbeddedLlmText.DrafterFailed(e2b, "timed out"));
        Assert.Equal("Muse Glimmer 30B's DFlash drafter could not be downloaded, so it starts without DFlash: timed out", EmbeddedLlmText.DrafterFailed(EmbeddedModelCatalog.Find("muse-glimmer-30b")!, "timed out"));
        Assert.Equal("the embedded LLM is off; set Embedded servers enabled to on in /settings › Local › Embedded to use it", EmbeddedLlmText.SwitchedOffError);
        Assert.Equal("2 of 4 installed (9.4 GB)", EmbeddedLlmText.ModelsRowValue(2, 4, 9_400_000_000));
        Assert.Equal("none of 4 installed", EmbeddedLlmText.ModelsRowValue(0, 4, 0));
        Assert.Equal("auto (cuda: NVIDIA driver 610.88)", EmbeddedLlmText.BackendRowValue("auto", new BackendChoice(LlamaBackend.Cuda, "NVIDIA driver 610.88")));
        Assert.Equal("llama-server exited with code 1 before it was ready: error: failed to load model", EmbeddedLlmText.ExitedEarly(1, "error: failed to load model"));
        Assert.Equal("llama-server exited with code 3 before it was ready", EmbeddedLlmText.ExitedEarly(3, " "));
        Assert.Equal("llama-server was not ready after 300 s", EmbeddedLlmText.StartTimeout(TimeSpan.FromMinutes(5)));
        Assert.Equal("embedded (llama.cpp)", EmbeddedLlmText.UrlDisplay);
        // The spinner's two lines (2026-09-29, the user's wording): the llama, no "on llama.cpp", no ellipsis.
        Assert.Equal("🦙 starting Gemma 4 E2B", EmbeddedLlmText.StartingLabel(e2b));
        Assert.Equal("🦙 loading Gemma 4 E2B", EmbeddedLlmText.LoadingLabel(e2b));

        // Embedded VRAM only's refusals (2026-10-01): what spilled, then what to lower.
        const string Advice = "set Embedded context length to 0 (fit) or lower it, lower Embedded VRAM budget, close what else uses the GPU (with Model › One local model off, the app's own models count), or pick a smaller model";
        Assert.Equal("it spilled about 527 MiB of shared GPU memory into system RAM, and Embedded VRAM only is on; " + Advice, EmbeddedLlmText.VramSpilled(new VramSpill(0, 66, 527)));
        Assert.Equal("it spilled 15 of 66 layers and about 40 MiB of shared GPU memory into system RAM, and Embedded VRAM only is on; " + Advice, EmbeddedLlmText.VramSpilled(new VramSpill(15, 66, 40)));
        Assert.Equal("it does not fit in VRAM with every layer on the GPU, and Embedded VRAM only is on; " + Advice, EmbeddedLlmText.VramDidNotFit);
        Assert.Equal("Embedded VRAM only is on, but the backend is the CPU; choose CUDA or Vulkan in Embedded backend, or turn Embedded VRAM only off", EmbeddedLlmText.VramOnlyOnCpu);
        Assert.Equal("Embedded VRAM only is on, but the GPU has little or no VRAM of its own (an integrated GPU shares system RAM); turn Embedded VRAM only off to run it there", EmbeddedLlmText.VramOnlyNoVram);
        Assert.Equal("llama-server did not say where it put the model's layers, so Embedded VRAM only could not check the load; turn Embedded VRAM only off to start it", EmbeddedLlmText.VramNotChecked);
        Assert.Equal(1024, EmbeddedLlmService.MinDedicatedVramMiB);

        // The check's log lines, moved out of the host (the same day's review).
        Assert.Equal("Embedded VRAM only: 66/66 layers on the GPU, host buffers 213 MiB, shared GPU memory 344 MiB.", EmbeddedLlmText.VramCheckSummary(LlamaLoadReport.Parse(CudaLoad), 344L << 20));
        Assert.EndsWith("shared GPU memory unknown.", EmbeddedLlmText.VramCheckSummary(new LlamaLoadReport(), null));
        Assert.Equal("Embedded VRAM only: no \"model loaded\" line within 10 s; checking the lines that came.", EmbeddedLlmText.VramLoadLineLate(TimeSpan.FromSeconds(10)));
        Assert.StartsWith("Embedded VRAM only: the server's shared GPU memory was not read", EmbeddedLlmText.VramSharedNotRead);
    }

    /// <summary>A probe that throws (2026-12-03, the review's #92: Windows refusing the program) reads as "doesn't fit": the pick goes on to 16-bit with its warning.</summary>
    [Fact]
    public async Task AProbeThatThrows_DoesntFit_AndThePickTakes16Bit()
    {
        var target = Launch(context: 0) with { KvCache = EmbeddedKvCache.Fit, FitContext = 131_072 };
        var throwing = new FakeFitProbe(_ => throw new System.ComponentModel.Win32Exception(5, "Access is denied"));

        var pick = await PickAsync(throwing, target);

        Assert.Equal(KvPrecision.Sixteen, pick.Precision);
        Assert.True(pick.Warn);
        Assert.Equal(3, throwing.Tried.Count);
    }
}

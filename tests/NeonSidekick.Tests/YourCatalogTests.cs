using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

/// <summary>
/// Your catalog (2026-12-09, Item #18): <c>&lt;models&gt;/_catalog/&lt;owner&gt;/&lt;repo&gt;.json</c> in the built-in format, read beside the built-ins and
/// marked <c>yours</c>; one clashing with a built-in is left out; an install merges into the repository's file; Forget takes a build out and the
/// file with the last. A file may carry its own sampling card and no projector (a text-only model).
/// </summary>
public sealed class YourCatalogTests : IDisposable
{
    private const string Hex40 = "fc034cfff751157913579611efad8462ac1be606";
    private readonly string _models = Path.Combine(Path.GetTempPath(), "neon-yours-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_models))
        {
            Directory.Delete(_models, recursive: true);
        }
    }

    private static CatalogRepoFile Entry(string id = "acme-7b-q4", string quant = "Q4_K_M", char hash = 'b', bool vision = true, CatalogSampling? sampling = null) => new()
    {
        Repository = "acme/Acme-7B-GGUF",
        Revision = Hex40,
        Display = "Acme 7B",
        Card = sampling is null ? "Qwen3" : "",
        Sampling = sampling,
        Mmproj = vision ? new CatalogFileEntry { Name = "mmproj-F16.gguf", Bytes = 10, Sha256 = new string('c', 64) } : null,
        Builds = [new CatalogBuild { Id = id, Quant = quant, File = new CatalogFileEntry { Name = "Acme-7B-" + quant + ".gguf", Bytes = 100, Sha256 = new string(hash, 64) } }],
    };

    [Fact]
    public void ASavedEntry_LoadsAsYours_BesideTheBuiltIns()
    {
        string path = EmbeddedCatalogFile.SaveYours(_models, Entry());

        Assert.Equal(Path.Combine(_models, "_catalog", "acme", "Acme-7B-GGUF.json"), path);
        var yours = EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models);
        var model = Assert.Single(yours);
        Assert.True(model.Yours);
        Assert.Equal(("acme-7b-q4", "Qwen3"), (model.Id, model.Card!.Name));
        Assert.EndsWith(" · " + EmbeddedLlmText.YoursWord, EmbeddedLlmText.ModelDetail(model, EmbeddedModelState.Absent), StringComparison.Ordinal);
        Assert.EndsWith(" · " + EmbeddedLlmText.YoursWord, EmbeddedLlmText.InstalledDetail(model), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEntryClashingWithABuiltIn_IsLeftOut()
    {
        var builtIn = EmbeddedModelCatalog.Models[0];
        EmbeddedCatalogFile.SaveYours(_models, Entry(id: builtIn.Id));

        Assert.Empty(EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models));
    }

    [Fact]
    public void ASecondInstall_MergesIntoTheRepositorysFile_AndForgetTakesOneBuildThenTheFile()
    {
        EmbeddedCatalogFile.SaveYours(_models, Entry());
        EmbeddedCatalogFile.SaveYours(_models, Entry(id: "acme-7b-q8", quant: "Q8_0", hash: 'd'));
        var both = EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models);
        Assert.Equal(["acme-7b-q4", "acme-7b-q8"], both.Select(m => m.Id));

        Assert.True(EmbeddedCatalogFile.ForgetYours(_models, both[0]));
        Assert.Equal(["acme-7b-q8"], EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models).Select(m => m.Id));
        Assert.False(EmbeddedCatalogFile.ForgetYours(_models, both[0]));   // already gone
        Assert.True(EmbeddedCatalogFile.ForgetYours(_models, both[1]));
        Assert.False(File.Exists(EmbeddedCatalogFile.YoursPath(_models, "acme/Acme-7B-GGUF")));
    }

    /// <summary>
    /// A second install at a newer commit keeps the older build's own pin (2026-12-10, review #9): its weights are fetched at the commit its size and
    /// hash came from, the projector at the file's.
    /// </summary>
    [Fact]
    public void ASecondInstallAtANewCommit_KeepsTheOlderBuildsPin()
    {
        const string Newer = "0123456789abcdef0123456789abcdef01234567";
        EmbeddedCatalogFile.SaveYours(_models, Entry());
        var second = Entry(id: "acme-7b-q8", quant: "Q8_0", hash: 'd');
        second.Revision = Newer;
        EmbeddedCatalogFile.SaveYours(_models, second);

        var both = EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models);
        var old = both.Single(m => m.Id == "acme-7b-q4");
        var now = both.Single(m => m.Id == "acme-7b-q8");
        Assert.Equal((Newer, Hex40), (old.Revision, old.WeightsRevision));
        Assert.Equal((Newer, Newer), (now.Revision, now.WeightsRevision));
        Assert.Contains("/resolve/" + Hex40 + "/", EmbeddedModelCatalog.Url(old, old.Model).AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("/resolve/" + Newer + "/", EmbeddedModelCatalog.Url(old, old.Mmproj!).AbsoluteUri, StringComparison.Ordinal);
    }

    /// <summary>The NVFP4 flag stays with the build it was installed for (2026-12-10, review #64): a plain quant added later doesn't unmark it.</summary>
    [Fact]
    public void AnNvfp4Build_StaysMarked_WhenAPlainQuantJoinsIt()
    {
        var nvfp4 = Entry(id: "acme-7b-nvfp4", quant: "NVFP4", hash: 'e');
        nvfp4.Nvfp4 = true;
        EmbeddedCatalogFile.SaveYours(_models, nvfp4);
        EmbeddedCatalogFile.SaveYours(_models, Entry());

        var both = EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models);
        Assert.True(both.Single(m => m.Id == "acme-7b-nvfp4").Nvfp4);
        Assert.False(both.Single(m => m.Id == "acme-7b-q4").Nvfp4);
    }

    /// <summary>
    /// A file there that isn't a catalog file is never written over (2026-12-10, review #30): the save and Forget throw, and the file stays as it was.
    /// Forget by repository and id takes back a build nothing loaded (review #31).
    /// </summary>
    [Fact]
    public void AnUnreadableFile_IsLeftAsItIs_AndForgetByIdTakesABuildOut()
    {
        string path = EmbeddedCatalogFile.YoursPath(_models, "acme/Acme-7B-GGUF");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ not json");

        var ex = Assert.Throws<IOException>(() => EmbeddedCatalogFile.SaveYours(_models, Entry()));
        Assert.Equal(EmbeddedLlmText.YourCatalogUnreadable("Acme-7B-GGUF.json"), ex.Message);
        Assert.Throws<IOException>(() => EmbeddedCatalogFile.ForgetYours(_models, "acme/Acme-7B-GGUF", "acme-7b-q4"));
        Assert.Equal("{ not json", File.ReadAllText(path));

        File.Delete(path);
        EmbeddedCatalogFile.SaveYours(_models, Entry());
        Assert.True(EmbeddedCatalogFile.ForgetYours(_models, "acme/Acme-7B-GGUF", "acme-7b-q4"));
        Assert.False(File.Exists(path));
    }

    /// <summary>A file name no disk can hold, or one that roots itself, is refused (2026-12-10, review #13), as is an own card out of range (review #63).</summary>
    [Theory]
    [InlineData("C:x.gguf")]
    [InlineData("a/./b.gguf")]
    [InlineData("a//b.gguf")]
    [InlineData("a?.gguf")]
    public void ABadFileName_IsRefused(string name)
    {
        var entry = Entry();
        entry.Builds[0].File!.Name = name;
        EmbeddedCatalogFile.SaveYours(_models, entry);

        Assert.Empty(EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models));
    }

    [Fact]
    public void AnOwnCardOutOfRange_IsRefused()
    {
        EmbeddedCatalogFile.SaveYours(_models, Entry(sampling: new CatalogSampling { Name = "own", Thinking = new LlmSamplingEntry { Temperature = 9 } }));

        Assert.Empty(EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models));
        var (_, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string>
        {
            ["acme/Acme-7B-GGUF.json"] = File.ReadAllText(EmbeddedCatalogFile.YoursPath(_models, "acme/Acme-7B-GGUF")),
        });
        Assert.Contains(problems, p => p.Contains("temperature must be 0 to 2", StringComparison.Ordinal));
    }

    [Fact]
    public void ATextOnlyEntry_HasNoVision_AndCountsNoProjector()
    {
        EmbeddedCatalogFile.SaveYours(_models, Entry(vision: false));

        var model = Assert.Single(EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models));
        Assert.False(model.Vision);
        Assert.Null(model.Mmproj);
        Assert.Equal(100, EmbeddedModelCatalog.TotalBytes(model));
        Assert.Null(EmbeddedModelCatalog.MmprojSpec(_models, model));
        Assert.Empty(EmbeddedModelCatalog.SharedFiles(model));
    }

    [Fact]
    public void AnEntrysOwnCard_IsItsSampling()
    {
        var own = new CatalogSampling { Name = "acme/Acme-7B generation_config.json", Source = "the base model's", Thinking = new LlmSamplingEntry { Temperature = 0.6, TopP = 0.9, TopK = 40 } };
        EmbeddedCatalogFile.SaveYours(_models, Entry(sampling: own));

        var model = Assert.Single(EmbeddedCatalogFile.LoadYours(_models, EmbeddedModelCatalog.Models));
        Assert.Equal("acme/Acme-7B generation_config.json", model.Card!.Name);
        Assert.Equal(new EmbeddedSampling(0.6, 0.9, 40), model.Sampling);
        Assert.Same(model.Card.Thinking, model.Card.NoThinking);   // one set for both
    }

    [Fact]
    public void HfsBandWords_NameYourCatalog_AloneOrBesideTheBuiltIn()
    {
        Assert.Equal("in your catalog · installed", NeonSidekick.HuggingFace.HfText.FooterHere(true, builtIn: false, yours: true));
        Assert.Equal("in the embedded catalog · in your catalog", NeonSidekick.HuggingFace.HfText.FooterHere(false, builtIn: true, yours: true));
        Assert.Equal("in the embedded catalog", NeonSidekick.HuggingFace.HfText.FooterHere(false));
        Assert.Equal(NeonSidekick.HuggingFace.HfText.InYourCatalog, NeonSidekick.HuggingFace.HfText.CatalogWords(builtIn: false, yours: true));
    }

    [Fact]
    public void TheModelsFolder_ReadsYoursOnReload_AndTheAppsFindSeesIt()
    {
        using var http = new HttpClient();
        var files = new EmbeddedModels(_models, Path.Combine(_models, "llama"), http);
        int before = files.Catalog.Count;
        EmbeddedCatalogFile.SaveYours(_models, Entry());

        files.ReloadCatalog();
        try
        {
            Assert.Equal(before + 1, files.Catalog.Count);
            Assert.True(EmbeddedModelCatalog.Find("acme-7b-q4")!.Yours);   // the lookups that name no list
        }
        finally
        {
            EmbeddedCatalogFile.ForgetYours(_models, files.Catalog.First(m => m.Yours));
            files.ReloadCatalog();
        }

        Assert.Equal(before, files.Catalog.Count);
        Assert.Null(EmbeddedModelCatalog.Find("acme-7b-q4"));
    }
}

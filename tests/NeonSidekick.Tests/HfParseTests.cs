using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>The API's JSON read into repos (2026-12-05): fields, capability flags, the wrong-header case, licenses, gating, base models.</summary>
public sealed class HfParseTests
{
    /// <summary>The unit is picked after the rounding (2026-12-07, review #72): never <c>1000.0k</c> or <c>1000M</c>.</summary>
    [Fact]
    public void Labels_AtTheEdgeOfAUnit_TakeTheNextOne()
    {
        Assert.Equal("1.00M", HfRepo.CountLabel(999_950));
        Assert.Equal("999.9k", HfRepo.CountLabel(999_900));
        Assert.Equal("1B", HfRepo.ParamsLabel(999_600_000));
        Assert.Equal("999M", HfRepo.ParamsLabel(999_400_000));
    }

    [Fact]
    public void Search_ReadsEveryRepo_AndSkipsABadOne()
    {
        string json = "[" + HfTestData.RepoJson("unsloth/Qwen3-8B-GGUF", ["Qwen3-8B-Q4_K_M.gguf", "mmproj-F16.gguf"]) + ",{\"id\":\"no slash\"},"
            + HfTestData.RepoJson("bartowski/Llama-3-8B-GGUF", ["Llama-3-8B-Q8_0.gguf"], template: "{{ messages }}") + "]";
        var repos = HfParse.Search(json);
        Assert.Equal(["unsloth/Qwen3-8B-GGUF", "bartowski/Llama-3-8B-GGUF"], repos.Select(r => r.Id));
        var qwen = repos[0];
        Assert.Equal(1200, qwen.Downloads);
        Assert.Equal(8_000_000_000, qwen.Params);
        Assert.Equal(40960, qwen.Context);
        Assert.True(qwen.Vision);
        Assert.True(qwen.Tools);
        Assert.False(repos[1].Tools);
        Assert.Equal("qwen3", qwen.Architecture);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("")]
    public void Search_MalformedJson_IsEmpty(string json) => Assert.Empty(HfParse.Search(json));

    [Fact]
    public void ASideFilesHeader_IsIgnored_ParamsFromTheName_ToolsUnknown()
    {
        var repo = HfParse.Repo(HfTestData.RepoJson("cdiamond/Qwen3.8-27B-A3B-GGUF", ["x-Q4_K_M.gguf"], total: 460_000_000, arch: "clip"))!;
        Assert.Equal(27_000_000_000, repo.Params);
        Assert.Equal(3_000_000_000, repo.ActiveParams);
        Assert.True(repo.ParamsFromName);
        Assert.Null(repo.Tools);
        Assert.Null(repo.Context);
        Assert.Null(repo.Architecture);
    }

    [Theory]
    [InlineData("\"manual\"", true)]
    [InlineData("\"auto\"", true)]
    [InlineData("false", false)]
    public void Gated_IsAnyString(string gated, bool expected) =>
        Assert.Equal(expected, HfParse.Repo(HfTestData.RepoJson("meta-llama/Llama-3.1-8B-Instruct", ["a.safetensors"], gated: gated))!.Gated);

    [Fact]
    public void BaseModel_FromCardData_AStringOrAList_ElseATag()
    {
        string asString = HfTestData.RepoJson("a/b-GGUF", ["b-Q4_K_M.gguf"], license: null, extra: "\"cardData\":{\"base_model\":\"Qwen/Qwen3-8B\"}");
        Assert.Equal("Qwen/Qwen3-8B", HfParse.Repo(asString)!.BaseModel);
        string asList = HfTestData.RepoJson("a/b-GGUF", ["b-Q4_K_M.gguf"], license: null, extra: "\"cardData\":{\"base_model\":[\"Qwen/Qwen3-14B\"]}");
        Assert.Equal("Qwen/Qwen3-14B", HfParse.Repo(asList)!.BaseModel);
        string asTag = "{\"id\":\"a/b-GGUF\",\"tags\":[\"base_model:Qwen/Qwen3-8B\",\"base_model:quantized:Qwen/Qwen3-4B\"]}";
        Assert.Equal("Qwen/Qwen3-4B", HfParse.Repo(asTag)!.BaseModel);
    }

    [Fact]
    public void License_CardData_ThenATag_AndTheOpenList()
    {
        Assert.True(HfParse.Repo(HfTestData.RepoJson("a/b", ["b-Q4_K_M.gguf"], license: "Apache-2.0"))!.OpenLicense);
        var other = HfParse.Repo(HfTestData.RepoJson("a/b", ["b-Q4_K_M.gguf"], license: "other"))!;
        Assert.False(other.OpenLicense);
        var tagged = HfParse.Repo("{\"id\":\"a/b\",\"tags\":[\"license:mit\"]}")!;
        Assert.Equal("mit", tagged.License);
        Assert.True(tagged.OpenLicense);
        Assert.False(HfParse.Repo("{\"id\":\"a/b\"}")!.OpenLicense);   // none given is never open
    }

    [Fact]
    public void Repo_ReadsExactSizes_FromSizeOrLfs()
    {
        string json = "{\"id\":\"a/b-GGUF\",\"siblings\":[{\"rfilename\":\"b-Q4_K_M.gguf\",\"size\":5000},{\"rfilename\":\"b-Q8_0.gguf\",\"lfs\":{\"size\":9000}}]}";
        var repo = HfParse.Repo(json)!;
        Assert.Equal([5000L, 9000L], repo.Files.Select(f => f.Bytes!.Value));
    }

    [Fact]
    public void Imatrix_FromTheHeaderField_TheI1Name_OrATag()
    {
        Assert.True(HfParse.Repo(HfTestData.RepoJson("a/b", ["b-Q4_K_M.gguf"]).Replace("\"chat_template\"", "\"quantize_imatrix_file\":\"imatrix.dat\",\"chat_template\"", StringComparison.Ordinal))!.Imatrix);
        Assert.True(HfParse.Repo("{\"id\":\"mradermacher/X-i1-GGUF\"}")!.Imatrix);
        Assert.True(HfParse.Repo("{\"id\":\"a/b\",\"tags\":[\"imatrix\"]}")!.Imatrix);
        Assert.False(HfParse.Repo("{\"id\":\"a/b\"}")!.Imatrix);
    }

    [Fact]
    public void Capabilities_UncensoredFromTheIdOrTags_DrafterFromFilesOrTheMtpWord()
    {
        Assert.True(HfTestData.Repo("x/Model-abliterated-GGUF").Uncensored);
        Assert.True(HfTestData.Repo("x/Model-GGUF", tags: ["uncensored"]).Uncensored);
        Assert.False(HfTestData.Repo("x/Model-GGUF").Uncensored);
        Assert.True(HfTestData.Repo("x/Qwen3.6-35B-A3B-MTP-GGUF").Drafter);
        Assert.True(HfTestData.Repo("x/M-GGUF", [new HfFile("MTP/mtp-M-Q8_0.gguf", 1), new HfFile("M-Q4_K_M.gguf", 1)]).Drafter);
        Assert.False(HfTestData.Repo("x/SMTPServer-GGUF").Drafter);
    }

    [Fact]
    public void IsChat_HidesTheDenyList_KeepsUntaggedAndUnknown()
    {
        Assert.False(HfTestData.Repo("a/b", pipeline: "automatic-speech-recognition").IsChat);
        Assert.False(HfTestData.Repo("a/b", pipeline: "text-to-image").IsChat);
        Assert.False(HfTestData.Repo("a/b", pipeline: "feature-extraction").IsChat);
        Assert.True(HfTestData.Repo("a/b", pipeline: null).IsChat);
        Assert.True(HfTestData.Repo("a/b", pipeline: "image-text-to-text").IsChat);
        Assert.True(HfTestData.Repo("a/b", pipeline: "some-new-tag").IsChat);
    }

    [Theory]
    [InlineData("Mixtral-8x7B-Instruct", 56_000_000_000L)]
    [InlineData("Mixtral-8x22B-v0.1", 176_000_000_000L)]
    [InlineData("Llama-3-8B", 8_000_000_000L)]
    [InlineData("tiny-4x500M", 2_000_000_000L)]
    public void ParamsFromName_ReadsAMixturesNxM(string name, long expected) =>
        // Review #60: the lookbehind rejected the 7B of 8x7B and nothing else matched; N×M is an upper bound, marked "(from the name)".
        Assert.Equal(expected, HfParse.ParamsFromName(name));

    [Fact]
    public void Counts_PastALong_AreHeldToTheMax_NeverNegative()
    {
        // Review #1: a double past a long's range cast to garbage.
        Assert.Equal(HfParse.MaxCount, HfParse.ParamsFromName("model-99999999999999999999B"));
        Assert.Equal(HfParse.MaxCount, HfParse.ActiveFromName("x-A99999999999999999999B"));
        Assert.Equal(HfParse.MaxCount, HfParse.Count(double.MaxValue, 1e9));
    }
}

using NeonSidekick.Docker;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

/// <summary>Which containers are LLM servers (2026-10-10): the word list, the label, the command the list reads.</summary>
public class DockerServerWordsTests
{
    private static DockerContainer Container(string image, string command = "", IReadOnlyDictionary<string, string>? labels = null) =>
        new("id", "c", image, "sha", "running", "Up", 0, [], labels ?? new Dictionary<string, string>(), [], [], command);

    /// <summary>
    /// With no match words the checklist keeps every container to choose from, but <c>/docker</c>'s llm button (<c>strict</c>) keeps the
    /// chosen and the labelled alone (2026-10-11 review: it lit "LLM servers" over the databases too).
    /// </summary>
    [Fact]
    public void Servers_WithNoWords_KeepsEveryContainer_UnlessStrict()
    {
        var all = new[]
        {
            Container("mysql:8.4") with { Name = "mysql_dev" },
            Container("vllm/vllm-openai") with { Name = "vllm_a" },
            Container("acme/runner", labels: new Dictionary<string, string> { [DockerServerWords.LlmLabel] = "true" }) with { Name = "runner" },
        };
        Assert.Equal(3, DockerServerWords.Servers(all, [], ["vllm_a"]).Count);
        Assert.Equal(["vllm_a", "runner"], DockerServerWords.Servers(all, [], ["vllm_a"], strict: true).Select(c => c.Name));
    }

    [Theory]
    [InlineData("vllm/vllm-openai:latest")]
    [InlineData("lmsysorg/sglang:v0.5.2-cu126")]
    [InlineData("ghcr.io/ggml-org/llama.cpp:server-cuda")]
    [InlineData("ollama/ollama:latest")]
    [InlineData("ghcr.io/huggingface/text-generation-inference:3.0")]
    [InlineData("localai/localai:latest-gpu-nvidia-cuda-12")]
    [InlineData("openmmlab/lmdeploy:latest")]
    [InlineData("nvcr.io/nvidia/tritonserver:24.08-trtllm-python-py3")]
    [InlineData("nvcr.io/nim/meta/llama-3.1-8b-instruct:latest")]
    [InlineData("alpindale/aphrodite-openai:latest")]
    [InlineData("KoboldAI/KoboldCpp")]
    public void EachKnownEngine_MatchesByItsImage(string image)
    {
        Assert.True(DockerServerWords.Matches(Container(image), DockerServerWords.Defaults));
    }

    [Fact]
    public void Engine_IsTheMatchWord_AsTheListSpellsIt_TheImageFirst()
    {
        // 2026-12-06, the user's ask: /usage reads "qwen3-32b · Docker · sglang".
        var words = DockerServerWords.Defaults;
        Assert.Equal("sglang", DockerServerWords.Engine(Container("lmsysorg/sglang:latest"), words));
        Assert.Equal("llama.cpp", DockerServerWords.Engine(Container("ghcr.io/ggml-org/llama.cpp:server"), words));
        Assert.Equal("nvcr.io/nim", DockerServerWords.Engine(Container("nvcr.io/nim/meta/llama3:latest", "vllm serve x"), words));
        Assert.Equal("sglang", DockerServerWords.Engine(Container("python:3.12", "python3 -m sglang.launch_server"), words));
        Assert.Null(DockerServerWords.Engine(Container("acme/runner", labels: new Dictionary<string, string> { [DockerServerWords.LlmLabel] = "true" }), words));
        Assert.Equal("SGLang", DockerServerWords.Engine(Container("lmsysorg/sglang"), ["SGLang"]));   // the user's case kept
        Assert.Contains("llama.cpp", words);
        Assert.Contains("nvcr.io/nim", words);
    }

    [Fact]
    public void AnEngine_MatchesByItsCommand_WhenTheImageSaysNothing()
    {
        Assert.True(DockerServerWords.Matches(Container("python:3.12", "python3 -m sglang.launch_server --model-path Qwen/Qwen3-8B"), DockerServerWords.Defaults));
        Assert.True(DockerServerWords.Matches(Container("my/server:1", "VLLM serve Qwen/Qwen3-8B"), DockerServerWords.Defaults));   // case ignored
        Assert.True(DockerServerWords.Matches(Container("my/server:1", "/app/llama-server -m /models/x.gguf"), DockerServerWords.Defaults));
    }

    [Fact]
    public void TheLabel_MakesAnyContainerAServer_WhateverTheWords()
    {
        Assert.Equal("neonsidekick.llm", DockerServerWords.LlmLabel);
        var labelled = Container("acme/runner", labels: new Dictionary<string, string> { [DockerServerWords.LlmLabel] = " True " });
        Assert.True(DockerServerWords.Matches(labelled, DockerServerWords.Defaults));
        Assert.True(DockerServerWords.Matches(labelled, []));
        Assert.False(DockerServerWords.Matches(Container("acme/runner", labels: new Dictionary<string, string> { [DockerServerWords.LlmLabel] = "false" }), DockerServerWords.Defaults));
    }

    [Fact]
    public void ADatabase_IsNotAServer_AndABlankWordMatchesNothing()
    {
        Assert.False(DockerServerWords.Matches(Container("mysql:8.4", "docker-entrypoint.sh mysqld"), DockerServerWords.Defaults));
        Assert.False(DockerServerWords.Matches(Container("postgres:17", "docker-entrypoint.sh postgres"), DockerServerWords.Defaults));
        Assert.False(DockerServerWords.Matches(Container("mcr.microsoft.com/mssql/server:2022-latest"), DockerServerWords.Defaults));
        Assert.False(DockerServerWords.Matches(Container("vllm/vllm-openai"), ["", "  "]));
        Assert.False(DockerServerWords.Matches(Container("vllm/vllm-openai"), []));
        Assert.True(DockerServerWords.Matches(Container("acme/mysql-llm"), ["mysql"]));   // the user's own word
    }

    /// <summary>
    /// The servers among a list (2026-10-11, the checklist's rule shared with <c>/docker</c>'s llm button): a match or a ticked name, in the
    /// list's order; an empty or blank word list keeps every container.
    /// </summary>
    [Fact]
    public void Servers_AreTheMatchedAndTheTicked_InOrder_AndNoWordsKeepsEveryOne()
    {
        var mysql = Container("mysql:8.4", "docker-entrypoint.sh mysqld") with { Name = "mysql_dev" };
        var vllm = Container("vllm/vllm-openai:latest") with { Name = "qwen" };
        var custom = Container("acme/runner") with { Name = "runner" };
        var labelled = Container("acme/other", labels: new Dictionary<string, string> { [DockerServerWords.LlmLabel] = "true" }) with { Name = "other" };
        IReadOnlyList<DockerContainer> all = [mysql, vllm, custom, labelled];

        Assert.Equal(["qwen", "other"], DockerServerWords.Servers(all, DockerServerWords.Defaults, null).Select(c => c.Name));
        Assert.Equal(["qwen", "runner", "other"], DockerServerWords.Servers(all, DockerServerWords.Defaults, [" runner "]).Select(c => c.Name));   // ticked, trimmed
        Assert.Equal(["mysql_dev", "qwen", "runner", "other"], DockerServerWords.Servers(all, [], null).Select(c => c.Name));
        Assert.Equal(["mysql_dev", "qwen", "runner", "other"], DockerServerWords.Servers(all, ["", "  "], ["qwen"]).Select(c => c.Name));
    }

    [Fact]
    public void TheDefaults_AreTheKnownEngines_AFreshListEachRead_AndAFreshProfilesList()
    {
        Assert.Equal(["aphrodite", "koboldcpp", "llama-server", "llama.cpp", "lmdeploy", "localai", "nvcr.io/nim", "ollama", "sglang", "text-generation", "trtllm", "vllm"], DockerServerWords.Defaults);
        Assert.NotSame(DockerServerWords.Defaults, DockerServerWords.Defaults);
        Assert.Equal(DockerServerWords.Defaults, new AppSettingsData().DockerServerMatchWords);
    }

    [Fact]
    public void TheList_KeepsTheUsersCase_SortedWithoutDuplicates()
    {
        Assert.Equal(["Ollama", "vllm"], DockerServerWords.Sorted([" vllm ", "Ollama", "VLLM", "", "ollama"]));
        Assert.Equal(["tgi", "vllm"], DockerServerWords.Add(["vllm"], " tgi "));
        Assert.Equal(["vllm"], DockerServerWords.Add(["vllm"], "VLLM"));
        Assert.Equal(["vllm"], DockerServerWords.Add(["vllm"], "  "));
        Assert.Equal(["vllm"], DockerServerWords.Without(["Ollama", "vllm"], " ollama"));
        Assert.True(DockerServerWords.Contains(["vllm"], " VLLM "));
        Assert.False(DockerServerWords.Contains(["vllm"], "sglang"));
    }

    [Fact]
    public void TheContainerList_CarriesTheCommand_BlankWhereTheEngineLeftItOut()
    {
        var listed = DockerJson.Containers("""
            [
              {"Id": "a1", "Names": ["/qwen"], "Image": "my/server:1", "Command": "vllm serve Qwen/Qwen3-8B", "State": "running"},
              {"Id": "b2", "Names": ["/old"], "Image": "my/other:1", "State": "exited"}
            ]
            """);

        Assert.NotNull(listed);
        Assert.Equal("vllm serve Qwen/Qwen3-8B", listed[0].Command);
        Assert.Equal("", listed[1].Command);
        Assert.True(DockerServerWords.Matches(listed[0], DockerServerWords.Defaults));
        Assert.False(DockerServerWords.Matches(listed[1], DockerServerWords.Defaults));
    }
}

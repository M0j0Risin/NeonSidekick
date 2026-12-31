using System.Net;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The server's own sampling defaults (2026-09-28, the user's question: "is there a way to know what the server default
/// settings are?"): llama.cpp's <c>/props</c>, Ollama's <c>/api/show</c> (the Hugging Face model card's tier went with its setting on
/// 2026-12-11; its file's parser stays for <c>/hf</c> install); the session's cache; the pane's <c>(server)</c> values.
/// </summary>
public class ServerSamplingProbeTests
{
    private const string Root = "http://127.0.0.1:8080";

    private const string PropsNested = """
        {"default_generation_settings":{"n_ctx":4096,"params":{"temperature":0.800000011920929,"top_k":40,"top_p":0.949999988079071,
         "min_p":0.05000000074505806,"typical_p":1.0,"repeat_penalty":1.0,"presence_penalty":0.0,"frequency_penalty":0.0,"mirostat":0}}}
        """;

    private const string OllamaShow = """
        {"parameters":"stop                           \"<|im_start|>\"\nstop                           \"<|im_end|>\"\ntemperature                    0.6\ntop_k                          20\ntop_p                          0.95\nrepeat_penalty                 1\nnum_ctx                        8192"}
        """;

    private const string GenerationConfig = """
        {"bos_token_id":151643,"do_sample":true,"eos_token_id":[151645,151643],"temperature":0.6,"top_k":20,"top_p":0.95,"repetition_penalty":1.05,"transformers_version":"4.51.0"}
        """;

    // ── Parsers ─────────────────────────────────────────────────────────────

    [Fact]
    public void Props_ReadsTheParams_RoundingTheFloat32Noise()
    {
        var server = ServerSamplingProbe.ParseLlamaProps(PropsNested)!;
        Assert.Equal(ServerSamplingSource.LlamaProps, server.Source);
        Assert.Equal(0.8, server.Value(SamplingKey.Temperature));
        Assert.Equal(40, server.Value(SamplingKey.TopK));
        Assert.Equal(0.95, server.Value(SamplingKey.TopP));
        Assert.Equal(0.05, server.Value(SamplingKey.MinP));
        Assert.Equal(1.0, server.Value(SamplingKey.RepetitionPenalty));   // repeat_penalty, llama.cpp's name
        Assert.Equal(0.0, server.Value(SamplingKey.PresencePenalty));
        Assert.Equal(7, server.Values.Count);   // typical_p and mirostat are no named field
        Assert.Equal("temperature 0.8 · top_p 0.95 · top_k 40 · min_p 0.05 · presence_penalty 0 · frequency_penalty 0 · repetition_penalty 1", server.Describe());
    }

    /// <summary>llama.cpp's "random" (4294967295) isn't a seed anyone set, so it isn't shown; a real one is (2026-12-30).</summary>
    [Fact]
    public void Props_ASeed_IsShown_ButNeverTheRandomOne()
    {
        static double? Seed(string value) =>
            ServerSamplingProbe.ParseLlamaProps("{\"default_generation_settings\":{\"params\":{\"temperature\":0.8,\"seed\":" + value + "}}}")!.Value(SamplingKey.Seed);
        Assert.Null(Seed("4294967295"));
        Assert.Equal(7, Seed("7"));
    }

    [Fact]
    public void Props_AnOlderFlatShape_AndAnswersWithNothing()
    {
        Assert.Equal(0.7, ServerSamplingProbe.ParseLlamaProps("""{"default_generation_settings":{"n_ctx":2048,"temperature":0.7}}""")!.Value(SamplingKey.Temperature));
        Assert.Null(ServerSamplingProbe.ParseLlamaProps("""{"default_generation_settings":{"n_ctx":2048}}"""));
        Assert.Null(ServerSamplingProbe.ParseLlamaProps("""{"model_path":"x"}"""));
        Assert.Null(ServerSamplingProbe.ParseLlamaProps("not json"));
        Assert.Null(ServerSamplingProbe.ParseLlamaProps(null));
    }

    [Fact]
    public void OllamaShow_ReadsTheModelfileLines_SkippingWhatIsNoField()
    {
        var server = ServerSamplingProbe.ParseOllamaShow(OllamaShow)!;
        Assert.Equal(ServerSamplingSource.OllamaShow, server.Source);
        Assert.Equal(0.6, server.Value(SamplingKey.Temperature));
        Assert.Equal(20, server.Value(SamplingKey.TopK));
        Assert.Equal(1, server.Value(SamplingKey.RepetitionPenalty));
        Assert.Equal(4, server.Values.Count);   // stop and num_ctx skipped
        Assert.Null(ServerSamplingProbe.ParseOllamaShow("""{"parameters":"num_ctx 8192"}"""));
        Assert.Null(ServerSamplingProbe.ParseOllamaShow("""{"modelfile":"FROM x"}"""));
    }

    /// <summary><c>/hf</c>'s install reads a repository's <c>generation_config.json</c> through the parser (kept when the pane's read went, 2026-12-11).</summary>
    [Fact]
    public void GenerationConfig_ReadsTheTopLevelFields_AnOutOfRangeOneDropped()
    {
        var values = ServerSamplingProbe.GenerationConfigValues(GenerationConfig)!;
        Assert.Equal(1.05, values[SamplingKey.RepetitionPenalty]);
        Assert.Equal(0.6, values[SamplingKey.Temperature]);
        Assert.Equal(4, values.Count);

        var odd = ServerSamplingProbe.GenerationConfigValues("""{"temperature":9,"top_p":0.9}""")!;
        Assert.False(odd.ContainsKey(SamplingKey.Temperature));   // out of range: dropped
        Assert.Equal(0.9, odd[SamplingKey.TopP]);
        Assert.Null(ServerSamplingProbe.GenerationConfigValues("""{"bos_token_id":1}"""));
        Assert.Null(ServerSamplingProbe.GenerationConfigValues("not json"));
        Assert.Null(ServerSamplingProbe.GenerationConfigValues(null));
    }

    [Theory]
    [InlineData("Qwen/Qwen3-8B", true)]
    [InlineData("meta-llama/Llama-3.1-8B-Instruct", true)]
    [InlineData("unsloth/Qwen3.5-9B_GGUF", true)]
    [InlineData("qwen3:8b", false)]
    [InlineData("mistral-7b", false)]
    [InlineData("a/b/c", false)]
    [InlineData("/models/x", false)]
    [InlineData(@"C:\models\x", false)]
    [InlineData("../etc", false)]
    [InlineData("org/..", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsRepoId_OnlyForARepoShapedId(string? id, bool expected)
    {
        // The repo-part rule moved to HfHub (2026-12-11), its one user left when the pane's Hugging Face read was retired.
        Assert.Equal(expected, NeonSidekick.HuggingFace.HfHub.IsRepoId(id?.Trim()));
    }

    // ── The tiers ───────────────────────────────────────────────────────────

    private static ServerSamplingProbe Probe(StubHttpMessageHandler stub) => new(new HttpClient(stub), TimeSpan.FromMilliseconds(500));

    [Fact]
    public async Task Props_AnsweringWins_NothingElseAsked()
    {
        var stub = new StubHttpMessageHandler().Map(Root + "/props", HttpStatusCode.OK, PropsNested);
        var server = await Probe(stub).DetectAsync(new Uri(Root + "/v1"), "Qwen/Qwen3-8B", "sk-local", CancellationToken.None);

        Assert.Equal(ServerSamplingSource.LlamaProps, server!.Source);
        var request = Assert.Single(stub.Requests);
        Assert.Equal("Bearer sk-local", request.Authorization);   // the server's own endpoint gets the server's key
    }

    [Fact]
    public async Task NoProps_FallsThroughToApiShow_WithTheModelInTheBody()
    {
        var stub = new StubHttpMessageHandler()
            .Map(Root + "/props", HttpStatusCode.NotFound, "{}")
            .Map(Root + "/api/show", HttpStatusCode.OK, OllamaShow);
        var server = await Probe(stub).DetectAsync(new Uri(Root), "qwen3:8b", null, CancellationToken.None);

        Assert.Equal(ServerSamplingSource.OllamaShow, server!.Source);
        Assert.Equal(HttpMethod.Post, stub.Requests[^1].Method);
        Assert.Equal("""{"model":"qwen3:8b"}""", stub.Requests[^1].Body);
    }

    /// <summary>Neither answering: nothing more is asked (2026-12-11: the model card's read on huggingface.co was retired with its switch).</summary>
    [Fact]
    public async Task NeitherAnswering_IsNothing_AndHuggingFaceIsNeverAsked()
    {
        var stub = new StubHttpMessageHandler();
        Assert.Null(await Probe(stub).DetectAsync(new Uri(Root), "Qwen/Qwen3-8B", "sk-local", CancellationToken.None));
        Assert.DoesNotContain(stub.Requests, r => r.Uri.Host == "huggingface.co");
        Assert.Equal(2, stub.Requests.Count);   // /props and /api/show
    }

    // ── The session's cache ─────────────────────────────────────────────────

    private static LlmSession Session(StubHttpMessageHandler stub, ServerSamplingProbe? probe) => new(
        new LlmEndpointProbe(new HttpClient(stub), TimeSpan.FromMilliseconds(500)),
        new ContextLengthProbe(new HttpClient(stub), TimeSpan.FromMilliseconds(500)),
        (_, _) => new FakeChatClient(),
        samplingProbe: probe);

    private static LlmEndpoint Llama(string model = "mistral-7b") => new(new Uri(Root + "/v1"), model, "empty", "configured");

    [Fact]
    public async Task Session_AsksOncePerModel_AgainAfterAReconnect()
    {
        var stub = new StubHttpMessageHandler().Map(Root + "/props", HttpStatusCode.OK, PropsNested);
        using var session = Session(stub, Probe(stub));
        var settings = new AppSettingsData();

        Assert.Null(await session.ServerSamplingAsync(settings, CancellationToken.None));   // nothing connected: nothing asked
        Assert.Empty(stub.Requests);

        session.Connect(settings, Llama());
        Assert.Equal(0.8, (await session.ServerSamplingAsync(settings, CancellationToken.None))!.Value(SamplingKey.Temperature));
        await session.ServerSamplingAsync(settings, CancellationToken.None);
        Assert.Single(stub.Requests);   // cached

        session.Connect(settings, Llama("other"));
        await session.ServerSamplingAsync(settings, CancellationToken.None);
        Assert.Equal(2, stub.Requests.Count);   // a reconnect forgets
    }

    /// <summary>
    /// 2026-12-08, review fixes #13 and #7: a connect asks /props once; llama.cpp's answer turns the cards on (the card goes out from the
    /// first turn) and lets the client ask /tokenize; any other server stays without cards. The pane's own /props read marks it too.
    /// </summary>
    [Fact]
    public async Task Session_ALlamaCppServer_TakesTheCards_AnotherDoesNot()
    {
        var settings = new AppSettingsData { LlmReasoning = "low", LlmContextLength = 8192 };   // a configured window: the context probe asks nothing
        var llama = new StubHttpMessageHandler().Map(Root + "/props", HttpStatusCode.OK, PropsNested);
        using (var session = Session(llama, Probe(llama)))
        {
            Assert.True(await session.ConnectAsync(settings, Llama("qwen3-8b"), CancellationToken.None));
            Assert.True(session.LlamaCpp);
            Assert.True(session.CardsApply);
            Assert.Equal("Qwen3", session.Assistant!.Sampling!.Card);
            Assert.Single(llama.Requests, r => r.Uri.AbsolutePath == "/props");
        }

        var other = new StubHttpMessageHandler().Map(Root + "/props", HttpStatusCode.NotFound, "{}");
        using (var session = Session(other, Probe(other)))
        {
            Assert.True(await session.ConnectAsync(settings, Llama("qwen3-8b"), CancellationToken.None));
            Assert.False(session.LlamaCpp);
            Assert.False(session.CardsApply);
            Assert.Same(LlmSampling.None, session.Assistant!.Sampling);
        }

        using var paned = Session(llama, Probe(llama));
        paned.Connect(settings, Llama("qwen3-8b"));
        Assert.False(paned.CardsApply);
        await paned.ServerSamplingAsync(settings, CancellationToken.None);
        Assert.True(paned.CardsApply);
        Assert.Equal("Qwen3", paned.Assistant!.Sampling!.Card);
    }

    /// <summary>A link to a second llama.cpp server detects it itself (2026-12-11, review #7): <c>/props</c> asked at its own host, its cards on.</summary>
    [Fact]
    public async Task Link_ToAnotherLlamaCppServer_DetectsItItself()
    {
        const string Second = "http://127.0.0.1:8081";
        var stub = new StubHttpMessageHandler()
            .Map(Root + "/props", HttpStatusCode.NotFound, "{}")
            .Map(Second + "/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("qwen3-8b"))
            .Map(Second + "/props", HttpStatusCode.OK, PropsNested);
        using var session = Session(stub, Probe(stub));
        var settings = new AppSettingsData { LlmContextLength = 8192 };
        Assert.True(await session.ConnectAsync(settings, Llama("mistral-7b"), CancellationToken.None));
        Assert.False(session.LlamaCpp);

        var (link, problem) = await session.LinkAsync(new AppSettingsData { LlmUrl = Second + "/v1", LlmModel = "qwen3-8b", LlmContextLength = 8192 }, CancellationToken.None);

        Assert.Null(problem);
        using (link)
        {
            Assert.Equal("Qwen3", link!.Sampling!.Card);
        }

        Assert.Contains(stub.Requests, r => r.Uri.AbsoluteUri == Second + "/props");
        Assert.False(session.LlamaCpp);   // the main connection's own verdict stands
    }

    [Fact]
    public async Task Session_TheClaudeApi_OrNoProbe_AsksNothing()
    {
        var stub = new StubHttpMessageHandler();
        using var claude = Session(stub, Probe(stub));
        claude.Connect(new AppSettingsData(), new LlmEndpoint(ClaudeApi.BaseUrl, "claude-sonnet-5", "sk-ant", "configured"));
        Assert.Null(await claude.ServerSamplingAsync(new AppSettingsData(), CancellationToken.None));

        using var none = Session(stub, probe: null);
        none.Connect(new AppSettingsData(), Llama());
        Assert.Null(await none.ServerSamplingAsync(new AppSettingsData(), CancellationToken.None));
        Assert.Empty(stub.Requests);
    }

    // ── The pane ────────────────────────────────────────────────────────────

    [Fact]
    public void TheConnectedTab_ShowsTheServersValues_UnderOwnAndInherited_AndNamesTheSource()
    {
        var server = ServerSamplingProbe.ParseLlamaProps(PropsNested)!;
        var map = new Dictionary<string, LlmSamplingEntry>
        {
            ["mistral-7b"] = new() { Temperature = 0.6 },
            ["*"] = new() { TopP = 0.9 },
        };

        var lines = SamplingMenu.Lines(map, new("mistral-7b", server)).ToList();
        int w = SamplingText.LabelWidth;
        string caption = string.Join('\n', SamplingText.ModelLine("mistral-7b"), "– Card     none known for this model", SamplingText.ServerLine(server));
        Assert.Equal("This model: mistral-7b", lines[0]);
        Assert.Equal(caption.Split('\n').Select(l => "  " + l), lines[1..4]);
        Assert.Equal("  " + "temperature".PadRight(w) + "0.6", lines[4]);            // its own wins
        Assert.Equal("  " + "top_p".PadRight(w) + "0.9 (from Any model)", lines[5]);   // then any model's
        Assert.Equal("  " + "top_k".PadRight(w) + "40 (server)", lines[6]);          // then the server
        int anyTab = lines.IndexOf(SamplingText.AnyModelTabTitle);
        Assert.Equal("  " + "top_k".PadRight(w) + SamplingText.ServerDefault, lines[anyTab + 4]);   // * is no one model: no server values

        var page = SamplingMenu.Page(map, new("mistral-7b", server));
        Assert.Equal(caption, page.Tabs![0].Caption);
        Assert.Equal(SamplingText.AnyModelCaption, page.Tabs[1].Caption);
        Assert.Contains("40 (server)", page.Rows[2]);
    }

    [Fact]
    public void Wording_IsPinned()
    {
        Assert.Equal("40 (server)", SamplingText.ServerValue(40));
        Assert.Equal("  Server   llama.cpp's /props gives the values marked (server)", SamplingText.ServerLine(ServerSamplingProbe.ParseLlamaProps(PropsNested)!));
        Assert.Equal("  Server   Ollama's /api/show (the Modelfile's parameters) gives the values marked (server)", SamplingText.ServerLine(ServerSamplingProbe.ParseOllamaShow(OllamaShow)!));
        Assert.DoesNotContain(SettingsMenu.TabFields.SelectMany(f => f), f => SettingsMenu.FieldName(f).Contains("Hugging Face", StringComparison.Ordinal) && f != SettingsField.HuggingFaceTools && f != SettingsField.HuggingFaceApiKey);   // retired 2026-12-11
    }
}

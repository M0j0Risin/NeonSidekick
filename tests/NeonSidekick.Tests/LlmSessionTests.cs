using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Skills;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

public class LlmSessionTests
{
    /// <summary>A blank URL with this machine's usual ports saved, which finds the stub: the <c>local</c> scan's reach until 2026-12-11, when the scan setting was retired.</summary>
    private static AppSettingsData Scanning => new() { LlmServers = LocalServers.All };

    private readonly StubHttpMessageHandler _http = new();
    private readonly List<FakeChatClient> _clients = new();
    private readonly List<LlmEndpoint> _endpoints = new();

    private LlmSession Session() => new(
        new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
        new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
        (endpoint, _) =>
        {
            _endpoints.Add(endpoint);
            var client = new FakeChatClient();
            _clients.Add(client);
            return client;
        });

    private void ServerOn1234(params string[] models) =>
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson(models));

    [Fact]
    public async Task Connect_FindsTheServer_AndBuildsAnAssistant()
    {
        ServerOn1234("llama");
        using var session = Session();

        Assert.True(await session.ConnectAsync(Scanning, CancellationToken.None));

        Assert.NotNull(session.Assistant);
        Assert.Equal("llama", session.Endpoint!.ModelId);
        Assert.Equal("LLM: http://127.0.0.1:1234/v1 model=llama (probed http://127.0.0.1:1234/v1)", LlmSession.ConnectedLine(session.Endpoint));
        Assert.Equal(LlmTimeouts.Default, session.Timeouts);
        Assert.Equal(ReasoningEffort.None, session.Assistant.Reasoning);   // the compiled default is "none"
    }

    /// <summary>
    /// With Model › Server blank and the variable set, the connected server's side requests carry it too (2026-12-11, review #14): its model list.
    /// </summary>
    [Fact]
    public async Task BlankUrl_TheVariable_GoesWithTheConnectedServersSideRequests()
    {
        ServerOn1234("llama");
        using var session = Session();
        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmServers = LocalServers.All, LlmApiKey = "sk-var" }, CancellationToken.None));
        _http.Requests.Clear();

        var listed = await session.ListModelsAsync(CancellationToken.None);

        Assert.Equal(["llama"], listed!.Value.ModelIds);
        Assert.Equal("Bearer sk-var", Assert.Single(_http.Requests, r => r.Uri.AbsolutePath == "/v1/models").Authorization);
    }

    /// <summary>
    /// With no model named, a server's levels are found again by the server alone (2026-12-26, the review's #13): in <c>/server</c>'s picker, before the
    /// connect, and for an advisor on that server once the chat has moved to another.
    /// </summary>
    [Fact]
    public async Task ReasoningLevels_AskedWithNoModelNamed_AreKnownForTheServer()
    {
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:8080/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("other"));
        var blank = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1" };
        var says = ReasoningChoices.OnOff;
        using var session = new LlmSession(new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)), new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (_, _) => new FakeChatClient { ReasoningChoices = says });

        var found = new ProbeResult(true, ["llama"], "1 model", "vllm");
        await session.AskReasoningAsync(blank, LlmServer.From(new Uri(blank.LlmUrl), found, null), CancellationToken.None);
        Assert.Equal("none or on", session.ReasoningChoicesFor(blank)!.Words);

        says = ReasoningChoices.NoneOnly;   // the server has another model by the connect
        Assert.True(await session.ConnectAsync(blank, CancellationToken.None));
        says = ReasoningChoices.OnOff;
        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:8080/v1" }, CancellationToken.None));
        Assert.Equal("none", session.ReasoningChoicesFor(blank, linked: true)!.Words);
    }

    /// <summary>LM Studio too (2026-12-30, the last-15 review's #21): its own API says the levels, so <c>/server</c>'s picker offers those and not all five.</summary>
    [Fact]
    public async Task ReasoningLevels_OfAPickedLmStudio_AreItsOwnApis()
    {
        _http.Map("http://127.0.0.1:1234/api/v1/models", HttpStatusCode.OK,
            """{"models":[{"type":"llm","key":"qwen","loaded_instances":[],"capabilities":{"reasoning":{"allowed_options":["off","on"],"default":"on"}}}]}""");
        var blank = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1" };
        using var session = new LlmSession(new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)), new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (_, _) => new FakeChatClient { ReasoningFinal = false });

        await session.AskReasoningAsync(blank, LlmServer.From(new Uri(blank.LlmUrl), new ProbeResult(true, ["qwen"], "1 model", LmStudio.Owner), null), CancellationToken.None);

        Assert.Equal("none or on", session.ReasoningChoicesFor(blank)!.Words);
    }

    /// <summary>The picked server's own key goes with the question (2026-12-31): the settings of the last connect don't hold it yet.</summary>
    [Fact]
    public async Task ReasoningLevels_OfAPickedLmStudio_AreAskedWithItsOwnKey()
    {
        _http.Map("http://127.0.0.1:1234/api/v1/models", (request, _) => Task.FromResult(request.Headers.Authorization?.Parameter == "sk-lm"
            ? StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"models":[{"type":"llm","key":"qwen","loaded_instances":[],"capabilities":{"reasoning":{"allowed_options":["off","on"],"default":"on"}}}]}""")
            : StubHttpMessageHandler.Json(HttpStatusCode.Unauthorized, "{}")));
        var picked = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", LlmApiKey = "sk-lm" };
        using var session = new LlmSession(new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)), new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (_, _) => new FakeChatClient { ReasoningFinal = false });

        await session.AskReasoningAsync(picked, LlmServer.From(new Uri(picked.LlmUrl), new ProbeResult(true, ["qwen"], "1 model", LmStudio.Owner), null), CancellationToken.None);

        Assert.Equal("none or on", session.ReasoningChoicesFor(picked)!.Words);
    }

    /// <summary>
    /// The server asked again with no model named and no answer this time (2026-12-26, the last-10 review's #6): what it ran before says nothing of what it
    /// runs now, so its levels aren't offered.
    /// </summary>
    [Fact]
    public async Task ReasoningLevels_AskedAgainWithNoAnswer_ForgetTheModelBefore()
    {
        ServerOn1234("llama");
        var blank = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1" };
        ReasoningChoices? says = ReasoningChoices.OnOff;
        using var session = new LlmSession(new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)), new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (_, _) => new FakeChatClient { ReasoningChoices = says, ReasoningFinal = says is not null });

        await session.AskReasoningAsync(blank, LlmServer.From(new Uri(blank.LlmUrl), new ProbeResult(true, ["llama"], "1 model", "vllm"), null), CancellationToken.None);
        Assert.Equal("none or on", session.ReasoningChoicesFor(blank)!.Words);

        says = null;   // the tokenizer's question timed out
        await session.AskReasoningAsync(blank, LlmServer.From(new Uri(blank.LlmUrl), new ProbeResult(true, ["other"], "1 model", "vllm"), null), CancellationToken.None);
        Assert.Null(session.ReasoningChoicesFor(blank));
    }

    [Fact]
    public async Task Connect_HandsTheReasoningLevelToTheAssistant()
    {
        ServerOn1234("llama");
        using var session = Session();

        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmReasoning = "xhigh", LlmServers = LocalServers.All }, CancellationToken.None));

        Assert.Equal(ReasoningEffort.ExtraHigh, session.Assistant!.Reasoning);
    }

    [Fact]
    public async Task Connect_NoServer_ReturnsFalse_WithNoEndpoint()
    {
        using var session = Session();
        Assert.False(await session.ConnectAsync(Scanning, CancellationToken.None));
        Assert.Null(session.Endpoint);
        Assert.Null(session.Assistant);
        // One line each since 2026-12-11 (no connect scans, so no scope): the screen's names /settings and LLM servers, headless's --url and the variable.
        Assert.Equal("LLM: no server set. Set Model › Server in /settings (or /server <url>), or add or scan for one in Saved servers.", LlmSession.NoServerLine);
        Assert.Equal("LLM: no server set and no embedded model downloaded. Download one with /catalog, set Model › Server, or add one in Saved servers.", LlmSession.NoEmbeddedLine);
        Assert.Equal("LLM: no server picked; /server lists the installed embedded models again, or set Model › Server in /settings or add one in Saved servers.", LlmSession.NoServerPickedLine);
        Assert.Equal("LLM: no server set. Pass --url or set NEONSIDEKICK_LLM_URL.", LlmSession.HeadlessNoServerLine);
    }

    [Fact]
    public async Task Reconnect_DisposesTheOldClient_AndKeepsTheHistory()
    {
        ServerOn1234("a", "b");
        using var session = Session();
        await session.ConnectAsync(Scanning, CancellationToken.None);
        session.History.AddUser("remember me");

        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmModel = "b", LlmServers = LocalServers.All }, CancellationToken.None));

        Assert.True(_clients[0].Disposed);
        Assert.False(_clients[1].Disposed);
        Assert.Equal("b", _endpoints[1].ModelId);
        Assert.Single(session.History.Messages);
        Assert.Same(session.History, session.Assistant!.History);
    }

    [Fact]
    public async Task Connect_FactoryThrows_IsAnError_EndpointStaysKnown()
    {
        ServerOn1234("llama");
        using var session = new LlmSession(
            new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (_, _) => throw new InvalidOperationException("no client"));
        var seen = new List<string>();
        void Capture(NeonSidekick.Diagnostics.DiagnosticEvent e) => seen.Add($"[{e.Category}] {e.Message}");
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += Capture;
        bool echo = NeonSidekick.Diagnostics.DiagnosticLog.EchoToConsole;
        NeonSidekick.Diagnostics.DiagnosticLog.EchoToConsole = false;
        try
        {
            Assert.False(await session.ConnectAsync(Scanning, CancellationToken.None));
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= Capture;
            NeonSidekick.Diagnostics.DiagnosticLog.EchoToConsole = echo;
        }

        Assert.NotNull(session.Endpoint);
        Assert.Null(session.Assistant);
        Assert.Contains("[App] Could not create the chat client: InvalidOperationException: no client", seen);
    }

    [Fact]
    public async Task TheFactory_IsToldTheLinkedProfile_OnItsOwnServerOnly()
    {
        // 2026-10-10 (the profile advisors): the main connect and a link that borrows its server build for the loaded
        // profile (null); a link to the profile's own server builds for that profile, so its caps and headers go with it.
        // 2026-10-13: and every link says it is one, so on the Claude Code server it gets a process of its own.
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:8000/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("qwen"));
        var told = new List<ChatClientFor>();
        using var session = new LlmSession(
            new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (LlmEndpoint _, LlmTimeouts _, ChatClientFor owner) =>
            {
                told.Add(owner);
                return new FakeChatClient();
            });
        Assert.True(await session.ConnectAsync(Scanning, CancellationToken.None));

        var own = new AppSettingsData { LlmUrl = "http://127.0.0.1:8000/v1", AnthropicApiMaxTokens = 1234 };
        var (link, problem) = await session.LinkAsync(own, CancellationToken.None);
        var (borrowed, why) = await session.LinkAsync(new AppSettingsData { LlmModel = "llama" }, CancellationToken.None);

        Assert.Null(problem);
        Assert.Null(why);
        using (link)
        using (borrowed)
        {
            Assert.Equal(3, told.Count);
            Assert.Equal(default, told[0]);   // the main connect: no profile, not linked
            Assert.Same(own, told[1].Profile);
            Assert.True(told[1].Linked);
            Assert.Null(told[2].Profile);   // borrowed: the loaded profile's settings, but still a link
            Assert.True(told[2].Linked);
        }
    }

    [Fact]
    public async Task ListModels_UsesTheConnectedEndpoint_OrTheConfiguredUrl_OrNothing()
    {
        using var session = Session();
        Assert.Null(await session.ListModelsAsync(CancellationToken.None));

        ServerOn1234("x", "y");
        await session.ConnectAsync(Scanning, CancellationToken.None);
        var listed = await session.ListModelsAsync(CancellationToken.None);
        Assert.Equal(new[] { "x", "y" }, listed!.Value.ModelIds);

        // A configured URL that does not answer still gives something to ask.
        using var other = Session();
        await other.ConnectAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:9" }, CancellationToken.None);
        var dead = await other.ListModelsAsync(CancellationToken.None);
        Assert.False(dead!.Value.Exists);
    }

    [Fact]
    public async Task Discover_ListsTheServers_DropsTheClient_AndConnectLandsOne()
    {
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:11434/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("phi"));
        using var session = Session();
        await session.ConnectAsync(Scanning, CancellationToken.None);

        var effective = new AppSettingsData { LlmApiKey = "k", LlmRequestTimeoutSeconds = 5, LlmTurnTimeoutSeconds = 50, LlmServers = LocalServers.At(1234, 11434) };
        var servers = await session.DiscoverAsync(effective, CancellationToken.None);

        Assert.Equal(new[] { "LM Studio", "Ollama" }, servers.Select(s => s.Name));
        Assert.Null(session.Endpoint);
        Assert.Null(session.Assistant);
        Assert.True(_clients[0].Disposed);
        Assert.Equal(5, session.Timeouts.Request.TotalSeconds);

        Assert.True(session.Connect(effective, LlmEndpointProbe.Endpoint(servers[1], "k", null, configured: true)));
        Assert.Equal("LLM: http://127.0.0.1:11434/v1 model=phi (first listed)", LlmSession.ConnectedLine(session.Endpoint!));
        Assert.Equal(2, _endpoints.Count);
        Assert.Equal("k", _endpoints[1].ApiKey);
        Assert.NotNull(session.Assistant);

        // The endpoint in use is what /model lists from now on.
        Assert.Equal(new[] { "phi" }, (await session.ListModelsAsync(CancellationToken.None))!.Value.ModelIds);
    }

    [Fact]
    public async Task ProbeServers_KeepsTheSession_AndAsksTheExtraUrl()
    {
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:7777/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("odd"));
        using var session = Session();
        await session.ConnectAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:7777" }, CancellationToken.None);

        var servers = await session.ProbeServersAsync(new AppSettingsData { LlmServers = LocalServers.At(1234) }, session.Endpoint!.BaseUrl, CancellationToken.None);

        Assert.Equal(new[] { "http://127.0.0.1:1234/v1", "http://127.0.0.1:7777/v1" }, servers.Select(s => s.BaseUrl.AbsoluteUri));
        Assert.Equal("127.0.0.1:7777", servers[1].Name);
        Assert.NotNull(session.Assistant);
        Assert.False(_clients.Single().Disposed);

        var one = await session.ProbeServerAsync(new Uri("http://127.0.0.1:9"), new AppSettingsData(), CancellationToken.None);
        Assert.False(one.Result.Exists);
        Assert.Equal("http://127.0.0.1:9/v1", one.BaseUrl.AbsoluteUri);
    }

    private const string ModelsWithWindow = "{\"object\":\"list\",\"data\":[{\"id\":\"llama\",\"object\":\"model\",\"max_model_len\":32768}]}";

    [Fact]
    public async Task Connect_AsksForTheContextWindow_AndDropsItOnDisconnect()
    {
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, ModelsWithWindow);
        using var session = Session();
        Assert.Null(session.ContextLength);

        Assert.True(await session.ConnectAsync(Scanning, CancellationToken.None));
        Assert.Equal(new ContextLength(32_768, ContextLengthProbe.MaxModelLenSource), session.ContextLength);
        // The list published it: no native tier was asked.
        Assert.All(_http.Requests, r => Assert.EndsWith("/v1/models", r.Uri.AbsolutePath));

        // The discovery half drops the client and with it the window; the connect half brings both back —
        // the synchronous one too, the window riding on the endpoint.
        var servers = await session.DiscoverAsync(Scanning, CancellationToken.None);
        Assert.Null(session.ContextLength);
        Assert.True(session.Connect(new AppSettingsData(), LlmEndpointProbe.Endpoint(servers[0], null, null, configured: false)));
        Assert.Equal(32_768, session.ContextLength!.Value.Tokens);
    }

    [Fact]
    public async Task Connect_ListSaysNothing_AsksTheNativeTiers_OrLeavesItUnknown()
    {
        ServerOn1234("llama");
        using var session = Session();
        Assert.True(await session.ConnectAsync(Scanning, CancellationToken.None));
        Assert.Null(session.ContextLength);
        Assert.Equal(
            new[] { "/api/v0/models", "/props", "/api/ps", "/api/show" },
            _http.Requests.Where(r => r.Uri.Port == 1234 && !r.Uri.AbsolutePath.EndsWith("/v1/models")).Select(r => r.Uri.AbsolutePath));

        // LM Studio's native list answers: the window, with its source.
        _http.Map("http://127.0.0.1:1234/api/v0/models", HttpStatusCode.OK, "{\"data\":[{\"id\":\"llama\",\"loaded_context_length\":4096}]}");
        Assert.True(await session.ConnectAsync(Scanning, CancellationToken.None));
        Assert.Equal(new ContextLength(4_096, ContextLengthProbe.LmStudioLoadedSource), session.ContextLength);
    }

    [Fact]
    public async Task Connect_AConfiguredWindow_WinsAndAsksNothing()
    {
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, ModelsWithWindow);
        using var session = Session();

        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmContextLength = 8_192, LlmServers = LocalServers.All }, CancellationToken.None));

        Assert.Equal(ContextLength.Configured(8_192), session.ContextLength);
        // Discovery's own /v1/models once; the window probe would have asked it a second time.
        Assert.Equal(1, _http.Requests.Count(r => r.Uri.AbsoluteUri == "http://127.0.0.1:1234/v1/models"));
    }

    /// <summary>
    /// A smaller window the server named in a too-long error (2026-11-09): used with its source, said once, and since 2026-11-10 (D4) kept
    /// for that server and model: a reconnect to the same pair keeps it.
    /// </summary>
    [Fact]
    public async Task NoteServerLimit_LowersTheWindow_ForThisServerAndModel()
    {
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, ModelsWithWindow);
        using var session = Session();
        Assert.True(await session.ConnectAsync(Scanning, CancellationToken.None));

        Assert.False(session.NoteServerLimit(32_768));      // no smaller: nothing to say
        Assert.False(session.NoteServerLimit(0));
        Assert.True(session.NoteServerLimit(16_384));
        Assert.Equal(new ContextLength(16_384, ContextLengthProbe.ServerLimitSource), session.ContextLength);
        Assert.False(session.NoteServerLimit(20_000));
        Assert.Equal(16_384, session.ContextLength!.Value.Tokens);

        Assert.True(await session.ConnectAsync(Scanning, CancellationToken.None));                   // /reasoning's reconnect
        Assert.Equal(new ContextLength(16_384, ContextLengthProbe.ServerLimitSource), session.ContextLength);
    }

    private const string TwoModelsWithWindows = "{\"object\":\"list\",\"data\":[{\"id\":\"llama\",\"object\":\"model\",\"max_model_len\":32768},{\"id\":\"other\",\"object\":\"model\",\"max_model_len\":32768}]}";

    /// <summary>D4 (2026-11-10): another model ignores the learned window, switching back restores it, a server restarted with another window drops it.</summary>
    [Fact]
    public async Task NoteServerLimit_IsIgnoredByAnotherModel_AndDroppedWhenTheServersWindowChanges()
    {
        string models = TwoModelsWithWindows;
        _http.Map("http://127.0.0.1:1234/v1/models", (_, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, models)));
        using var session = Session();
        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmModel = "llama", LlmServers = LocalServers.All }, CancellationToken.None));
        Assert.True(session.NoteServerLimit(16_384));

        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmModel = "other", LlmServers = LocalServers.All }, CancellationToken.None));
        Assert.Equal("other", session.Endpoint!.ModelId);
        Assert.Equal(new ContextLength(32_768, ContextLengthProbe.MaxModelLenSource), session.ContextLength);

        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmModel = "llama", LlmServers = LocalServers.All }, CancellationToken.None));
        Assert.Equal(new ContextLength(16_384, ContextLengthProbe.ServerLimitSource), session.ContextLength);

        models = TwoModelsWithWindows.Replace("32768}", "65536}", StringComparison.Ordinal);
        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmModel = "llama", LlmServers = LocalServers.All }, CancellationToken.None));
        Assert.Equal(new ContextLength(65_536, ContextLengthProbe.MaxModelLenSource), session.ContextLength);
        Assert.False(session.NoteServerLimit(70_000));                                               // still never a larger one
    }

    [Fact]
    public async Task NoteServerLimit_SetsAWindow_WhereNoneWasKnown_AndBeatsAConfiguredOne()
    {
        ServerOn1234("llama");
        using var session = Session();
        Assert.True(await session.ConnectAsync(Scanning, CancellationToken.None));
        Assert.Null(session.ContextLength);

        Assert.True(session.NoteServerLimit(4_096));
        Assert.Equal(new ContextLength(4_096, ContextLengthProbe.ServerLimitSource), session.ContextLength);

        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmContextLength = 8_192, LlmServers = LocalServers.All }, CancellationToken.None));
        Assert.Equal(ContextLength.Configured(8_192), session.ContextLength);
        Assert.True(session.NoteServerLimit(4_096));
        Assert.Equal(new ContextLength(4_096, ContextLengthProbe.ServerLimitSource), session.ContextLength);
    }

    [Fact]
    public async Task Dispose_DisposesTheClient()
    {
        ServerOn1234("llama");
        var session = Session();
        await session.ConnectAsync(Scanning, CancellationToken.None);
        session.Dispose();
        Assert.True(_clients.Single().Disposed);
    }

    // ── The background reflection (Reflection › Auto-run, 2026-09-17) ───────────

    private static SkillLearnResult Result(SkillLearnOutcome outcome) => new(outcome, null, "", TokenUsage.Zero, 0);

    private static async Task<SkillLearnResult> WaitForCancel(Assistant _, CancellationToken token)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, token);
            return Result(SkillLearnOutcome.Nothing);
        }
        catch (OperationCanceledException)
        {
            return Result(SkillLearnOutcome.Cancelled);
        }
    }

    [Fact]
    public async Task StartLearning_RunsOneJobAtATime_OverTheAssistant()
    {
        ServerOn1234("llama");
        using var session = Session();
        await session.ConnectAsync(Scanning, CancellationToken.None);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Assistant? seen = null;

        var job = session.StartLearning(async (assistant, token) =>
        {
            seen = assistant;
            await gate.Task.WaitAsync(token);
            return Result(SkillLearnOutcome.Nothing);
        }, CancellationToken.None);

        Assert.NotNull(job);
        Assert.True(session.IsLearning);
        Assert.Same(job, session.Learning);
        Assert.Null(session.StartLearning((_, _) => throw new InvalidOperationException("never"), CancellationToken.None));   // one at a time

        gate.SetResult();
        var result = await job!.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SkillLearnOutcome.Nothing, result.Outcome);
        Assert.Same(session.Assistant, seen);
        Assert.False(session.IsLearning);
        Assert.NotNull(session.StartLearning((_, _) => Task.FromResult(Result(SkillLearnOutcome.Nothing)), CancellationToken.None));
    }

    [Fact]
    public async Task StartTitling_IsItsOwnSlot_BesideTheReflection_AndAReconnectCancelsIt()
    {
        ServerOn1234("llama");
        using var session = Session();
        await session.ConnectAsync(Scanning, CancellationToken.None);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool cancelled = false;

        var job = session.StartTitling(async (assistant, token) =>
        {
            try
            {
                await gate.Task.WaitAsync(token);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }
        }, CancellationToken.None);

        Assert.NotNull(job);
        Assert.True(session.IsTitling);
        Assert.Same(job, session.Titling);
        Assert.Null(session.StartTitling((_, _) => throw new InvalidOperationException("never"), CancellationToken.None));   // one at a time
        // The reflection's slot is another: a title request never blocks a reflection.
        Assert.NotNull(session.StartLearning((_, _) => Task.FromResult(Result(SkillLearnOutcome.Nothing)), CancellationToken.None));

        await session.ConnectAsync(Scanning, CancellationToken.None);   // Disconnect first: the title job is cancelled
        await job!.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(cancelled);
        Assert.False(session.IsTitling);
    }

    [Fact]
    public void StartTitling_WithNoAssistant_IsNull()
    {
        using var session = Session();
        Assert.Null(session.StartTitling((_, _) => Task.CompletedTask, CancellationToken.None));
        Assert.False(session.IsTitling);
    }

    [Fact]
    public void StartLearning_WithNoAssistant_IsNull()
    {
        using var session = Session();
        Assert.Null(session.StartLearning((_, _) => Task.FromResult(Result(SkillLearnOutcome.Nothing)), CancellationToken.None));
        Assert.False(session.IsLearning);
    }

    [Fact]
    public async Task AReconnect_CancelsTheRunningJob_BeforeTheClientGoes()
    {
        ServerOn1234("llama");
        using var session = Session();
        await session.ConnectAsync(Scanning, CancellationToken.None);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken seen = default;

        var job = session.StartLearning((_, token) =>
        {
            seen = token;
            started.SetResult();
            return WaitForCancel(null!, token);
        }, CancellationToken.None);

        await started.Task;
        await session.ConnectAsync(Scanning, CancellationToken.None);

        // The token went first (Disconnect cancels before it disposes), the old client after; the new one is untouched.
        Assert.True(seen.IsCancellationRequested);
        var result = await job!.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SkillLearnOutcome.Cancelled, result.Outcome);
        Assert.True(_clients[0].Disposed);
        Assert.False(_clients[1].Disposed);
        Assert.False(session.IsLearning);
    }

    [Fact]
    public async Task CancelLearning_AndTheAppToken_EndTheJob()
    {
        ServerOn1234("llama");
        using var session = Session();
        await session.ConnectAsync(Scanning, CancellationToken.None);
        using var app = new CancellationTokenSource();

        var first = session.StartLearning(WaitForCancel, app.Token)!;
        session.CancelLearning();
        Assert.Equal(SkillLearnOutcome.Cancelled, (await first.WaitAsync(TimeSpan.FromSeconds(5))).Outcome);
        session.CancelLearning();   // nothing running: harmless

        var second = session.StartLearning(WaitForCancel, app.Token)!;
        app.Cancel();
        Assert.Equal(SkillLearnOutcome.Cancelled, (await second.WaitAsync(TimeSpan.FromSeconds(5))).Outcome);
    }
    [Fact]
    public void ConnectLogLines_ArePinned()
    {
        var endpoint = new LlmEndpoint(new Uri("http://127.0.0.1:1234/v1/"), "qwen3", "", "probed");
        Assert.Equal("Connected: " + LlmSession.ConnectedLine(endpoint), LlmSession.ConnectedLogLine(endpoint));
        Assert.Equal("Disconnected from http://127.0.0.1:1234/v1/ model=qwen3", LlmSession.DisconnectedLogLine(endpoint));
    }

    /// <summary>A compact's too-long failure names the server's window too (2026-11-10, review P17-2), with the turn's notice, once.</summary>
    [Fact]
    public async Task ServerLimitNoticeFor_ACompactsTooLongFailure_LowersTheWindowOnce()
    {
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, ModelsWithWindow);
        using var session = Session();
        Assert.True(await session.ConnectAsync(Scanning, CancellationToken.None));
        var tooLong = new NeonSidekick.Llm.Anthropic.AnthropicApiException(400, "invalid_request_error", "prompt is too long: 20000 tokens > 16384 maximum");

        Assert.Equal(CompactionText.ServerLimitNotice(16_384), session.ServerLimitNoticeFor(tooLong));
        Assert.Null(session.ServerLimitNoticeFor(tooLong));
        Assert.Null(session.ServerLimitNoticeFor(new HttpRequestException("down")));
        Assert.Equal(new ContextLength(16_384, ContextLengthProbe.ServerLimitSource), session.ContextLength);
    }

    /// <summary>A model that refused pictures (2026-11-22, the review's #39): held for that server and model, said once, another model judged afresh.</summary>
    [Fact]
    public async Task APictureRefusal_HoldsForThatModel_SaidOnce_AndAnotherModelIsJudgedAfresh()
    {
        ServerOn1234("a", "b");
        using var session = Session();
        await session.ConnectAsync(new AppSettingsData { LlmModel = "a", LlmServers = LocalServers.All }, CancellationToken.None);
        bool sees = session.SeesPictures;

        Assert.Equal(Assistant.PicturesRefusedNotice, session.NotePicturesRefused());
        Assert.Null(session.NotePicturesRefused());
        Assert.True(session.PicturesRefused);
        Assert.False(session.SeesPictures);

        await session.ConnectAsync(new AppSettingsData { LlmModel = "a", LlmServers = LocalServers.All }, CancellationToken.None);
        Assert.True(session.PicturesRefused);

        await session.ConnectAsync(new AppSettingsData { LlmModel = "b", LlmServers = LocalServers.All }, CancellationToken.None);
        Assert.False(session.PicturesRefused);
        Assert.Equal(sees, session.SeesPictures);
    }

    // ── An advisor's models (2026-11-22, Change the model; the lines' linked model) ──

    [Fact]
    public async Task ListModelsFor_ABlankUrl_IsTheSessionsList_OrNoServer()
    {
        using var session = Session();
        Assert.Equal((null, LlmSession.BotLinkNoServer), await session.ListModelsForAsync(new AppSettingsData(), CancellationToken.None));
        Assert.Null(session.LinkedModelOf(new AppSettingsData { LlmModel = "m" }));   // nothing connected: the link would fail

        ServerOn1234("x", "y");
        await session.ConnectAsync(Scanning, CancellationToken.None);
        var (listed, problem) = await session.ListModelsForAsync(new AppSettingsData { LlmModel = "y" }, CancellationToken.None);

        Assert.Null(problem);
        Assert.Equal(["x", "y"], listed!.Value.ModelIds);
        Assert.Equal("y", session.LinkedModelOf(new AppSettingsData { LlmModel = " y " }));   // its own model on the borrowed server
        Assert.Equal("x", session.LinkedModelOf(new AppSettingsData()));                     // else the session's
    }

    [Fact]
    public async Task ListModelsFor_ItsOwnUrl_IsAskedWithItsOwnKey_AndSaysWhenItDoesNotAnswer()
    {
        _http.Map("http://127.0.0.1:8000/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("qwen"));
        using var session = Session();

        var (listed, problem) = await session.ListModelsForAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:8000", LlmApiKey = "advisor-key" }, CancellationToken.None);
        var (dead, why) = await session.ListModelsForAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:9/v1" }, CancellationToken.None);

        Assert.Null(problem);
        Assert.Equal(["qwen"], listed!.Value.ModelIds);
        Assert.Contains(_http.Requests, r => r.Uri.Port == 8000 && r.Authorization == "Bearer advisor-key");
        Assert.Null(dead);
        Assert.StartsWith("http://127.0.0.1:9/v1 did not answer (", why, StringComparison.Ordinal);
        Assert.Equal("org/qwen", session.LinkedModelOf(new AppSettingsData { LlmUrl = "http://127.0.0.1:8000/v1", LlmModel = " org/qwen " }));
        Assert.Null(session.LinkedModelOf(new AppSettingsData { LlmUrl = "http://127.0.0.1:8000/v1" }));   // only the server could say
    }

    [Fact]
    public async Task ListModelsFor_ADockerUrl_IsItsOneModel_WithNothingAsked()
    {
        using var session = Session();
        Assert.Equal((null, NeonSidekick.Advisors.AdvisorText.ModelListDockerOne), await session.ListModelsForAsync(new AppSettingsData { LlmUrl = "docker:vllm" }, CancellationToken.None));
        Assert.Null(session.LinkedModelOf(new AppSettingsData { LlmUrl = "docker:vllm", LlmModel = "saved" }));   // not running: the link would fail
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task ListModelsFor_ClaudeCode_IsItsAliases_WhereItsProfileOffersIt()
    {
        var claude = new AppSettingsData { LlmUrl = "claude-code" };
        var opus = new AppSettingsData { LlmUrl = "claude-code", LlmModel = " opus " };
        using var off = Session();
        using var on = new LlmSession(
            new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (_, _) => new FakeChatClient(),
            claudeCliOffered: saved => ReferenceEquals(saved, claude) || ReferenceEquals(saved, opus));

        Assert.Equal((null, NeonSidekick.Advisors.AdvisorText.ModelListClaudeNotOffered), await off.ListModelsForAsync(claude, CancellationToken.None));
        Assert.Null(off.LinkedModelOf(claude));   // 2026-11-23, review #36: no model where the link would fail
        var (listed, problem) = await on.ListModelsForAsync(claude, CancellationToken.None);
        Assert.Null(problem);
        Assert.Equal(NeonSidekick.Claude.ClaudeCliEndpoint.Models, listed!.Value.ModelIds);
        Assert.Equal(NeonSidekick.Claude.ClaudeCliEndpoint.DefaultModel, on.LinkedModelOf(claude));
        Assert.Equal("opus", on.LinkedModelOf(opus));
        Assert.Empty(_http.Requests);
    }

    /// <summary>A blank URL on a session running one model (embedded or a container) gets that one, or nothing with its live URL gone.</summary>
    [Theory]
    [InlineData("embedded")]
    [InlineData("docker")]
    public async Task ListModelsFor_ABlankUrl_OnAOneModelSession_IsThatModel(string kind)
    {
        using var session = Session();
        Uri baseUrl = kind == "embedded" ? NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.BaseUrl : NeonSidekick.Docker.DockerEndpoint.BaseUrl("vllm");
        var gone = new LlmEndpoint(baseUrl, "one-model", "k", "test");
        await session.ConnectAsync(new AppSettingsData(), gone, CancellationToken.None);

        Assert.Equal((null, LlmSession.BotLinkNoServer), await session.ListModelsForAsync(new AppSettingsData { LlmModel = "other" }, CancellationToken.None));
        Assert.Null(session.LinkedModelOf(new AppSettingsData { LlmModel = "other" }));

        await session.ConnectAsync(new AppSettingsData(), gone with { LiveUrl = new Uri("http://127.0.0.1:59999/v1") }, CancellationToken.None);

        Assert.Equal((null, NeonSidekick.Advisors.AdvisorText.ModelListBorrowedOne), await session.ListModelsForAsync(new AppSettingsData { LlmModel = "other" }, CancellationToken.None));
        Assert.Equal("one-model", session.LinkedModelOf(new AppSettingsData { LlmModel = "other" }));
    }

    [Fact]
    public async Task ListModelsFor_ABadUrl_SaysWhy_AndAsksNothing()
    {
        using var session = Session();
        var (listed, problem) = await session.ListModelsForAsync(new AppSettingsData { LlmUrl = "http://" }, CancellationToken.None);
        Assert.Null(listed);
        Assert.False(string.IsNullOrWhiteSpace(problem));
        Assert.Empty(_http.Requests);
    }
}

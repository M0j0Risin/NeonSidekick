using System.Net;
using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>The session's embedded-model branch (2026-09-29) over <see cref="FakeEmbeddedLlm"/>: the sentinel shown, the live URL used.</summary>
public class LlmSessionEmbeddedTests
{
    private const string LlamaProps = "{\"default_generation_settings\":{\"n_ctx\":32768,\"n_predict\":-1},\"total_slots\":1,\"model_path\":\"/m.gguf\"}";

    private readonly StubHttpMessageHandler _http = new();
    private readonly List<LlmEndpoint> _endpoints = new();
    private readonly FakeEmbeddedLlm _embedded = new();

    private LlmSession Session(IEmbeddedLlm? embedded = null) => new(
        new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
        new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
        (endpoint, _) =>
        {
            _endpoints.Add(endpoint);
            return new FakeChatClient();
        },
        embedded: embedded ?? _embedded);

    // Embedded servers enabled is off by default since 2026-10-21 (the user's call); these tests mean it on.
    private static AppSettingsData Embedded(string model = "") => new() { LlmUrl = "embedded", LlmModel = model, EmbeddedLlmServer = true };

    private void ServeProps() => _http.Map("http://127.0.0.1:59999/props", HttpStatusCode.OK, LlamaProps);

    [Fact]
    public async Task AnEmbeddedUrl_StartsTheModel_ShowsTheSentinel_AndPostsToTheLiveUrl()
    {
        _embedded.Installed("gemma-4-e2b");
        ServeProps();
        using var session = Session();
        var labels = new List<string>();

        Assert.True(await session.ConnectAsync(Embedded("gemma-4-e2b"), labels.Add, CancellationToken.None));

        var endpoint = session.Endpoint!;
        Assert.Equal(EmbeddedEndpoint.BaseUrl, endpoint.BaseUrl);
        Assert.Equal(FakeEmbeddedLlm.LiveUrl, endpoint.LiveUrl);
        Assert.Equal("gemma-4-e2b", endpoint.ModelId);
        Assert.Equal(FakeEmbeddedLlm.Key, endpoint.ApiKey);
        Assert.Equal("embedded llama.cpp " + LlamaRelease.Tag + " cuda on 127.0.0.1:59999", endpoint.Source);
        Assert.Equal("LLM: http://embedded.localhost/v1 model=gemma-4-e2b (embedded llama.cpp " + LlamaRelease.Tag + " cuda on 127.0.0.1:59999)", LlmSession.ConnectedLine(endpoint));
        Assert.Same(endpoint, _endpoints.Single());
        Assert.NotNull(session.Assistant);
        Assert.Equal(["gemma-4-e2b"], _embedded.Starts);
        Assert.Contains("🦙 starting Gemma 4 E2B", labels);
        Assert.Equal(new ContextLength(32_768, "n_ctx on /props"), session.ContextLength);
        Assert.All(_http.Requests, r => Assert.Equal("127.0.0.1:59999", r.Uri.Authority));             // the live port, never the sentinel
        Assert.All(_http.Requests, r => Assert.Equal("Bearer " + FakeEmbeddedLlm.Key, r.Authorization));   // the server's own key, not the LLM API key
        Assert.Contains(_http.Requests, r => r.Uri.AbsolutePath == "/props");
        Assert.True(session.EmbeddedServer!.Vision);
    }

    /// <summary>
    /// Another model's load (2026-09-30, the user's ask): the old model's name leaves the endpoint, and so the hint row, as the
    /// load begins. A reconnect to the model already running keeps it.
    /// </summary>
    [Fact]
    public async Task AnotherModelsLoad_ClearsTheEndpointFirst_TheSameModelKeepsIt()
    {
        _embedded.Installed("gemma-4-e2b", "gemma-4-12b");
        ServeProps();
        using var session = Session();
        Assert.True(await session.ConnectAsync(Embedded("gemma-4-e2b"), (Action<string>?)null, CancellationToken.None));
        var seen = new List<string?>();
        _embedded.StartGate = _ => { seen.Add(session.Endpoint?.ModelId); return Task.CompletedTask; };

        Assert.True(await session.ConnectAsync(Embedded("gemma-4-12b"), (Action<string>?)null, CancellationToken.None));
        Assert.True(await session.ConnectAsync(Embedded("gemma-4-12b"), (Action<string>?)null, CancellationToken.None));

        Assert.Equal([null, "gemma-4-12b"], seen);
        Assert.Equal("gemma-4-12b", session.Endpoint!.ModelId);
    }

    [Fact]
    public async Task AnEmbeddedUrl_WithNoModel_RunsTheFirstInstalled()
    {
        _embedded.Installed("gemma-4-e4b-qat", "gemma-4-e4b-uncensored", "gemma-4-12b");
        using var session = Session();

        Assert.True(await session.ConnectAsync(Embedded(), CancellationToken.None));

        Assert.Equal(["gemma-4-12b"], _embedded.Starts);   // catalog order, not install order
    }

    [Fact]
    public async Task AnEmbeddedUrl_WithNoModel_AnAliasReSortingTheCatalog_ChangesNotWhichLoads()
    {
        // 2026-12-11: an alias re-sorts the lists, never which model a blank Model › Model ID loads (the catalog files' own order).
        var alpha = EmbeddedModelCatalog.Find("gemma-4-12b")! with { Id = "alpha", Display = "Alpha" };
        var zeta = EmbeddedModelCatalog.Find("gemma-4-12b")! with { Id = "zeta", Display = "Zeta" };
        var aliased = zeta with { Display = "Aardvark", Catalogued = zeta };
        var embedded = new FakeEmbeddedLlm { Catalog = [aliased, alpha] }.Installed("alpha", "zeta");
        using var session = Session(embedded);

        Assert.True(await session.ConnectAsync(Embedded(), CancellationToken.None));

        Assert.Equal(["alpha"], embedded.Starts);
    }

    [Fact]
    public async Task AnEmbeddedModelNotInstalled_ConnectsNothing_AndSaysSo()
    {
        using var session = Session();
        using var log = new LogCapture();

        Assert.False(await session.ConnectAsync(Embedded("gemma-4-e4b-qat"), CancellationToken.None));

        Assert.Null(session.Endpoint);
        Assert.Null(session.Assistant);
        Assert.Empty(_embedded.Starts);
        Assert.Contains(EmbeddedLlmText.NotInstalled(EmbeddedModelCatalog.Find("gemma-4-e4b-qat")!), log.Errors);
    }

    [Fact]
    public async Task AnUnknownOrMissingEmbeddedModel_SaysWhich()
    {
        using var session = Session();
        using var log = new LogCapture();

        Assert.False(await session.ConnectAsync(Embedded("gemma-9"), CancellationToken.None));
        Assert.False(await session.ConnectAsync(Embedded(), CancellationToken.None));

        Assert.Equal([EmbeddedLlmText.UnknownModel("gemma-9"), EmbeddedLlmText.NoneInstalled], log.Errors);
    }

    [Fact]
    public async Task AStartThatFails_LeavesTheSentinelEndpoint_WithNoClient()
    {
        _embedded.Installed("gemma-4-e2b");
        _embedded.StartFailure = "no VRAM";
        using var session = Session();
        using var log = new LogCapture();

        Assert.False(await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None));

        Assert.Equal(EmbeddedEndpoint.BaseUrl, session.Endpoint!.BaseUrl);
        Assert.Null(session.Endpoint.LiveUrl);
        Assert.Equal(LlmSession.EmbeddedNotRunningSource, session.Endpoint.Source);
        Assert.Null(session.Assistant);
        Assert.Empty(_endpoints);
        Assert.Contains(EmbeddedLlmText.StartFailed("no VRAM"), log.Errors);
    }

    [Fact]
    public async Task AnEmbeddedUrl_WithNoEmbeddedModelOffered_IsAnError()
    {
        using var session = new LlmSession(new LlmEndpointProbe(new HttpClient(_http)), new ContextLengthProbe(new HttpClient(_http)), (_, _) => new FakeChatClient());
        using var log = new LogCapture();

        Assert.False(await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None));

        Assert.Contains(LlmSession.EmbeddedUnavailable, log.Errors);
        Assert.Empty(session.EmbeddedRows(new AppSettingsData()));
        Assert.Null(await session.ListModelsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnotherServer_StopsTheEmbeddedOne()
    {
        _embedded.Installed("gemma-4-e2b");
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("qwen"));
        using var session = Session();
        await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None);
        Assert.NotNull(_embedded.Running);

        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1" }, CancellationToken.None));

        Assert.Null(_embedded.Running);
        Assert.Equal(1, _embedded.Stops);
        Assert.Null(session.EmbeddedServer);

        // A picked endpoint (the /server path) stops it too.
        await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None);
        session.Connect(new AppSettingsData(), new LlmEndpoint(new Uri("http://127.0.0.1:1234/v1"), "qwen", "k", "picked"));
        Assert.Null(_embedded.Running);
    }

    [Fact]
    public async Task EachReconnect_AsksTheServiceAgain_WhichKeepsARunningServer()
    {
        _embedded.Installed("gemma-4-e2b");
        using var session = Session();

        await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None);
        var high = Embedded("gemma-4-e2b");
        high.LlmReasoning = "high";
        await session.ConnectAsync(high, CancellationToken.None);

        Assert.Equal(["gemma-4-e2b", "gemma-4-e2b"], _embedded.Starts);
        Assert.Equal(0, _embedded.Stops);   // an embedded reconnect never stops the server; the service decides reuse
    }

    [Fact]
    public async Task AnotherServer_WithOneLocalModelOff_KeepsTheEmbeddedOne_CtrlAltZUnloadsIt_TheSwitchOffStopsIt()
    {
        // 2026-11-10 (the user's ask): Model › One local model off keeps the embedded model loaded beside the next server.
        _embedded.Installed("gemma-4-e2b");
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("qwen"));
        using var session = Session();
        var gemma = Embedded("gemma-4-e2b");
        gemma.LlmOneLocalModel = false;
        await session.ConnectAsync(gemma, CancellationToken.None);
        var lm = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", EmbeddedLlmServer = true, LlmOneLocalModel = false };

        Assert.True(await session.ConnectAsync(lm, CancellationToken.None));
        Assert.NotNull(_embedded.Running);
        Assert.Equal(0, _embedded.Stops);
        Assert.Null(session.EmbeddedServer);   // the endpoint is no longer the embedded one

        // A picked endpoint (the /server path) keeps it too.
        Assert.True(session.Connect(lm, new LlmEndpoint(new Uri("http://127.0.0.1:1234/v1"), "qwen", "k", "picked")));
        Assert.NotNull(_embedded.Running);

        // Ctrl+Alt+Z unloads it; the server in use stays connected.
        Assert.Equal(["gemma-4-e2b"], session.KillEmbedded());
        session.EmbeddedUnloaded();
        Assert.Null(_embedded.Running);
        Assert.Equal(new Uri("http://127.0.0.1:1234/v1"), session.Endpoint!.BaseUrl);
        Assert.NotNull(session.Assistant);

        // Embedded servers enabled switched off still stops a running model: that stop is the switch's.
        await session.ConnectAsync(gemma, CancellationToken.None);
        var switchedOff = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", EmbeddedLlmServer = false, LlmOneLocalModel = false };
        Assert.True(await session.ConnectAsync(switchedOff, CancellationToken.None));
        Assert.Null(_embedded.Running);
        Assert.Equal(1, _embedded.Stops);
    }

    [Fact]
    public async Task BackToTheParkedModel_ReloadsNothing_AndRestoresItsServer_TheOtherServersNameGoingWhileItStarts()
    {
        // #98, #58 (2026-11-11, the review of the one-local-model change): the model kept behind the other server is the one picked again.
        _embedded.Installed("gemma-4-e2b");
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("qwen"));
        using var session = Session();
        var gemma = Embedded("gemma-4-e2b");
        gemma.LlmOneLocalModel = false;
        await session.ConnectAsync(gemma, CancellationToken.None);
        await session.ConnectAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", EmbeddedLlmServer = true, LlmOneLocalModel = false }, CancellationToken.None);
        Assert.True(session.EmbeddedParked);

        LlmEndpoint? during = new(new Uri("http://x/v1"), "x", "x", "x");
        _embedded.StartGate = _ =>
        {
            during = session.Endpoint;
            return Task.CompletedTask;
        };
        Assert.True(await session.ConnectAsync(gemma, CancellationToken.None));

        Assert.Null(during);   // the other server's name left the hint row as the start began
        Assert.Equal(0, _embedded.Stops);
        Assert.NotNull(session.EmbeddedServer);
        Assert.Equal(EmbeddedEndpoint.BaseUrl, session.Endpoint!.BaseUrl);
        Assert.False(session.EmbeddedParked);
    }

    [Fact]
    public async Task TheServerPicksPath_KeepsTheParkedModel_AndConnectsSwitchOff_StillStopsIt()
    {
        // #99, #131: an endpoint already resolved (ConnectAsync(effective, endpoint), Connect) goes by the same rule.
        _embedded.Installed("gemma-4-e2b");
        using var session = Session();
        var gemma = Embedded("gemma-4-e2b");
        gemma.LlmOneLocalModel = false;
        await session.ConnectAsync(gemma, CancellationToken.None);
        var lm = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", EmbeddedLlmServer = true, LlmOneLocalModel = false, LlmContextLength = 8192 };
        var picked = new LlmEndpoint(new Uri("http://127.0.0.1:1234/v1"), "qwen", "k", "picked");

        Assert.True(await session.ConnectAsync(lm, picked, CancellationToken.None));
        Assert.NotNull(_embedded.Running);
        Assert.Equal(0, _embedded.Stops);

        var switchedOff = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", EmbeddedLlmServer = false, LlmOneLocalModel = false };
        Assert.True(session.Connect(switchedOff, picked));
        Assert.Null(_embedded.Running);
        Assert.Equal(1, _embedded.Stops);
    }

    [Fact]
    public async Task ABotsEmbeddedLoad_WithNoDockerHost_AsksNoSettingsNow()
    {
        // The pull (2026-11-10): the setting reconnects nothing, so a bot's load asks the screen. Since 2026-11-11 (the review) only when the
        // clear could stop something: no Docker host here, so the screen's settings are never read.
        _embedded.Installed("gemma-4-e2b");
        using var session = Session();
        int asked = 0;
        session.SettingsNow = () =>
        {
            asked++;
            return new AppSettingsData { LlmOneLocalModel = false };
        };
        await session.ConnectAsync(new AppSettingsData { EmbeddedLlmServer = true }, CancellationToken.None);

        var (link, problem) = await session.LinkAsync(Embedded("gemma-4-e2b"), CancellationToken.None);

        Assert.Null(problem);
        link!.Dispose();
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task ListModels_OnAnEmbeddedServer_IsTheInstalledCatalog()
    {
        _embedded.Installed("gemma-4-e2b", "gemma-4-e4b-qat");
        using var session = Session();
        await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None);
        int requests = _http.Requests.Count;

        var listed = await session.ListModelsAsync(CancellationToken.None);

        Assert.True(listed!.Value.Exists);
        Assert.Equal(["gemma-4-e2b", "gemma-4-e4b-qat"], listed.Value.ModelIds);
        Assert.Equal("2 embedded models", listed.Value.Detail);
        Assert.Equal(requests, _http.Requests.Count);   // asked of no server
    }

    [Fact]
    public async Task TheServerRows_ListTheInstalledCatalogModels_AfterTheScan_BeforeTheClaudeApi()
    {
        // The installed models alone (2026-09-29, the user's ask: every catalog model until then, a download or a paused one
        // too): a download starts from the catalog on /settings › Local › Embedded, whose rows carry the same details.
        _embedded.Installed("gemma-4-e2b", "gemma-4-12b").Partial("gemma-4-e4b-qat", 42);
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("qwen"));
        using var session = Session();

        var servers = await session.ProbeServersAsync(new AppSettingsData { LlmServers = LocalServers.At(1234), EmbeddedLlmServer = true }, EmbeddedEndpoint.BaseUrl, CancellationToken.None);   // the switch off by default since 2026-10-21

        Assert.Equal(["LM Studio", "Embedded", "Embedded"], servers.Select(s => s.Name));
        Assert.All(servers.Skip(1), s => Assert.Equal(EmbeddedEndpoint.BaseUrl, s.BaseUrl));
        Assert.Equal(["gemma-4-12b", "gemma-4-e2b"], servers.Skip(1).Select(s => s.Result.ModelIds.Single()));
        Assert.Equal(["8 GB", "4.3 GB"], servers.Skip(1).Select(s => s.Result.Detail));   // the size alone (2026-12-06, the user's ask: every row is installed)
        Assert.All(servers.Skip(1), s => Assert.True(s.Result.Exists));
        Assert.Equal(
            ["installed · 8 GB", "download  · 9.2 GB", "download  · 11.3 GB", "download  · 24.5 GB", "download  · 7.1 GB", "download  · 7.8 GB",
             "download  · 18.7 GB", "download  · 22.9 GB", "download  · 25 GB", "download  · 15.7 GB", "download  · 18.2 GB", "download  · 18.1 GB", "download  · 20.5 GB", "download  · 24 GB",
             "download  · 13.5 GB", "download  · 17.1 GB", "download  · 20.5 GB", "download  · 23.6 GB", "download  · 18.8 GB", "download  · 20.2 GB",
             "installed · 4.3 GB", "download  · 5.4 GB", "download  · 5.8 GB", "download  · 6.4 GB", "download  · 10.4 GB", "download  · 4.4 GB",
             "download  · 6.2 GB", "download  · 7.7 GB", "download  · 8.5 GB", "download  · 9.8 GB", "download  · 16.1 GB", "partial   · 5.3 GB · 42%", "download  · 6.4 GB",
             "download  · 19.6 GB", "download  · 25.5 GB", "download  · 20.8 GB",
             "download  · 24.3 GB", "download  · 18.5 GB", "download  · 21.8 GB", "download  · 26.2 GB",
             "download  · 15.8 GB", "download  · 16.1 GB", "download  · 16.5 GB", "download  · 17.3 GB", "download  · 17.8 GB", "download  · 18.5 GB", "download  · 20.6 GB", "download  · 24.1 GB",
             "download  · 18.9 GB", "download  · 21.1 GB", "download  · 29 GB", "download  · 32.2 GB", "download  · 37.6 GB"],   // Qwen4 35B A3B in Qwen3.6 35B A3B's place (2026-12-13)
            _embedded.Catalog.Select(m => EmbeddedLlmText.ModelDetail(m, _embedded.State(m))));   // the fake's catalog: the built-ins and the uncensored fixtures (2026-12-12); each with its MTP drafter since 2026-09-29, Muse Glimmer's DFlash one since 2026-09-30
        Assert.DoesNotContain(_http.Requests, r => r.Uri.Host == EmbeddedEndpoint.Host);   // the sentinel as the extra URL is never asked
    }

    [Fact]
    public async Task TheServerRows_StandEvenWithTheScanDisabled()
    {
        _embedded.Installed("gemma-4-e2b", "gemma-4-e4b-qat");
        using var session = Session();

        var servers = await session.DiscoverAsync(new AppSettingsData { EmbeddedLlmServer = true }, CancellationToken.None);   // the switch off by default since 2026-10-21

        Assert.Equal(2, servers.Count);
        Assert.All(servers, s => Assert.True(EmbeddedEndpoint.IsEmbedded(s.BaseUrl)));
    }

    // ── Embedded servers enabled (2026-09-29) ───────────────────────────────────

    [Fact]
    public async Task SwitchedOff_TheRowsAreGone()
    {
        using var session = Session();
        var off = new AppSettingsData { EmbeddedLlmServer = false };

        Assert.Empty(await session.DiscoverAsync(off, CancellationToken.None));
        Assert.Empty(session.EmbeddedRows(off));
        Assert.Empty(session.EmbeddedRows(new AppSettingsData()));   // off by default since 2026-10-21 (the user's call)
        var on = new AppSettingsData { EmbeddedLlmServer = true };
        Assert.Empty(session.EmbeddedRows(on));   // on, but nothing installed: the installed models alone (2026-09-29)
        _embedded.Installed("gemma-4-e2b");
        Assert.Single(session.EmbeddedRows(on));
        Assert.Empty(session.EmbeddedRows(new AppSettingsData()));   // the default still lists none
    }

    [Fact]
    public async Task SwitchedOff_ASavedEmbeddedUrl_StandsForNothing_AndTheRunningServerStops()
    {
        _embedded.Installed("gemma-4-e2b");
        using var session = Session();
        await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None);
        Assert.NotNull(_embedded.Running);
        var warnings = new List<string>();
        void Heard(DiagnosticEvent entry)
        {
            if (entry.Level == DiagnosticLevel.Warning)
            {
                warnings.Add(entry.Message);
            }
        }

        var off = Embedded("gemma-4-e2b");
        off.EmbeddedLlmServer = false;
        DiagnosticLog.Emitted += Heard;
        try
        {
            Assert.False(await session.ConnectAsync(off, CancellationToken.None));   // the scan is disabled by default: nothing found
        }
        finally
        {
            DiagnosticLog.Emitted -= Heard;
        }

        Assert.Null(_embedded.Running);
        Assert.Equal(1, _embedded.Stops);
        Assert.Equal(["gemma-4-e2b"], _embedded.Starts);   // never started again
        Assert.Null(session.Endpoint);
        Assert.Contains(EmbeddedLlmText.SwitchedOffWarning, warnings);
        Assert.Null(await session.ListModelsAsync(CancellationToken.None));   // no embedded list to offer
        Assert.True(EmbeddedEndpoint.SwitchedOff(off) && !EmbeddedEndpoint.Chosen(off));
        Assert.True(EmbeddedEndpoint.Chosen(Embedded()) && !EmbeddedEndpoint.SwitchedOff(Embedded()));
    }

    [Fact]
    public async Task SwitchedOff_ABotsEmbeddedLink_IsRefused()
    {
        _embedded.Installed("gemma-4-e2b");
        using var session = Session();
        await session.ConnectAsync(new AppSettingsData { EmbeddedLlmServer = false }, CancellationToken.None);

        var (link, problem) = await session.LinkAsync(Embedded("gemma-4-e2b"), CancellationToken.None);

        Assert.Null(link);
        Assert.Equal(EmbeddedLlmText.SwitchedOffError, problem);
        Assert.Empty(_embedded.Starts);
    }

    // ── /botchat multi ──────────────────────────────────────────────────────

    [Fact]
    public async Task ABotBorrowingAnEmbeddedServer_TakesItsLiveUrl_KeyAndModel()
    {
        _embedded.Installed("gemma-4-e2b");
        using var session = Session();
        await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None);

        var (link, problem) = await session.LinkAsync(new AppSettingsData { LlmModel = "something-else" }, CancellationToken.None);

        Assert.Null(problem);
        Assert.Equal(FakeEmbeddedLlm.LiveUrl, link!.Endpoint.LiveUrl);
        Assert.Equal(FakeEmbeddedLlm.Key, link.Endpoint.ApiKey);
        Assert.Equal("gemma-4-e2b", link.Endpoint.ModelId);   // one model on the server
        link.Dispose();
    }

    [Fact]
    public async Task ABotOnTheEmbeddedUrl_SharesTheRunningModel_EvenForAnother_UnderParentServer()
    {
        // A bot naming another model uses the running one with a warning (later on 2026-09-29, the user's ask; refused until then).
        _embedded.Installed("gemma-4-e2b", "gemma-4-e4b-qat");
        using var session = Session();
        await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None);

        var (same, _) = await session.LinkAsync(Embedded("gemma-4-e2b"), CancellationToken.None);
        var (other, problem) = await session.LinkAsync(Embedded("gemma-4-e4b-qat"), CancellationToken.None);

        Assert.Equal(FakeEmbeddedLlm.LiveUrl, same!.Endpoint.LiveUrl);
        Assert.Null(same.SharedEmbedded);
        Assert.Null(problem);
        Assert.Equal(FakeEmbeddedLlm.LiveUrl, other!.Endpoint.LiveUrl);
        Assert.Equal("gemma-4-e2b", other.Endpoint.ModelId);
        Assert.Equal(("Gemma 4 E4B QAT", "Gemma 4 E2B"), other.SharedEmbedded);
        Assert.Single(_embedded.Starts);
        Assert.Empty(_embedded.ExtraStarts);
        same.Dispose();
        other.Dispose();
    }

    [Fact]
    public async Task ABotOnTheEmbeddedUrl_WithNothingRunning_StartsItsInstalledModel_TheNextShares()
    {
        _embedded.Installed("gemma-4-e2b");
        using var session = Session();

        var (link, problem) = await session.LinkAsync(Embedded("gemma-4-e2b"), CancellationToken.None);
        var (next, why) = await session.LinkAsync(Embedded("gemma-4-e4b-qat"), CancellationToken.None);

        Assert.Null(problem);
        Assert.Equal(FakeEmbeddedLlm.LiveUrl, link!.Endpoint.LiveUrl);
        Assert.Null(why);
        Assert.Equal(("Gemma 4 E4B QAT", "Gemma 4 E2B"), next!.SharedEmbedded);   // the first bot's start is the one running now, even for a model not on disk
        link.Dispose();
        next.Dispose();
    }

    [Fact]
    public async Task ParallelLinks_WithNothingRunning_StartTheFirstBotsModelOnly()
    {
        // The race of before later on 2026-09-29: each link saw nothing running and started its own model, stopping the one
        // before. One at a time now: the first in order starts, the second shares it.
        _embedded.Installed("gemma-4-e2b", "gemma-4-e4b-qat");
        _embedded.StartGate = async _ => await Task.Yield();
        using var session = Session();

        var links = await Task.WhenAll(session.LinkAsync(Embedded("gemma-4-e2b"), CancellationToken.None), session.LinkAsync(Embedded("gemma-4-e4b-qat"), CancellationToken.None));

        Assert.Equal(["gemma-4-e2b"], _embedded.Starts);
        Assert.All(links, l => Assert.Equal("gemma-4-e2b", l.Link!.Endpoint.ModelId));
        Assert.Equal(("Gemma 4 E4B QAT", "Gemma 4 E2B"), links[1].Link!.SharedEmbedded);
        Assert.All(links, l => l.Link!.Dispose());
    }

    [Fact]
    public async Task MultiServer_AnotherModel_GetsAnExtra_TheParentsKept_AndTwoBotsShareIt()
    {
        _embedded.Installed("gemma-4-e2b", "gemma-4-e4b-qat");
        _embedded.StartGate = async _ => await Task.Yield();
        using var session = Session();
        await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None);

        var links = await Task.WhenAll(
            session.LinkAsync(Embedded("gemma-4-e4b-qat"), BotEmbeddedMode.MultiServer, ExtraOwner.BotChat, CancellationToken.None),
            session.LinkAsync(Embedded("gemma-4-e4b-qat"), BotEmbeddedMode.MultiServer, ExtraOwner.BotChat, CancellationToken.None),
            session.LinkAsync(Embedded("gemma-4-e2b"), BotEmbeddedMode.MultiServer, ExtraOwner.BotChat, CancellationToken.None));

        Assert.Equal(["gemma-4-e4b-qat"], _embedded.ExtraStarts);   // one extra for the two bots on it
        Assert.Equal(FakeEmbeddedLlm.ExtraUrl(1), links[0].Link!.Endpoint.LiveUrl);
        Assert.Equal(FakeEmbeddedLlm.ExtraUrl(1), links[1].Link!.Endpoint.LiveUrl);
        Assert.Equal("extra-key-1", links[0].Link!.Endpoint.ApiKey);
        Assert.Equal(FakeEmbeddedLlm.LiveUrl, links[2].Link!.Endpoint.LiveUrl);   // the parent's model: the parent's server
        Assert.All(links, l => Assert.Null(l.Link!.SharedEmbedded));
        Assert.Equal("gemma-4-e2b", _embedded.Running!.ModelId);
        Assert.Single(_embedded.Starts);
        Assert.All(links, l => l.Link!.Dispose());
    }

    [Fact]
    public async Task MultiServer_AnExtraThatFails_IsTheBotsProblem_AndTheSwitchOffStopsTheExtras()
    {
        _embedded.Installed("gemma-4-e2b", "gemma-4-e4b-qat", "gemma-4-e4b");
        using var session = Session();
        await session.ConnectAsync(Embedded("gemma-4-e2b"), CancellationToken.None);

        // An advisor's extra (2026-10-16: held as the advisor's, which only the switch, the kill switch or the exit stops).
        var (good, _) = await session.LinkAsync(Embedded("gemma-4-e4b"), BotEmbeddedMode.MultiServer, ExtraOwner.Advisor, CancellationToken.None);
        _embedded.ExtraStartFailure = "out of memory";
        var (none, problem) = await session.LinkAsync(Embedded("gemma-4-e4b-qat"), BotEmbeddedMode.MultiServer, ExtraOwner.BotChat, CancellationToken.None);

        Assert.NotNull(good);
        Assert.Null(none);
        Assert.Equal(EmbeddedLlmText.StartFailed("out of memory"), problem);
        Assert.Equal("gemma-4-e4b", Assert.Single(_embedded.ExtrasOf(ExtraOwner.Advisor)).ModelId);

        await session.ConnectAsync(new AppSettingsData { EmbeddedLlmServer = false }, CancellationToken.None);
        Assert.Empty(_embedded.Extras);
        good!.Dispose();
    }

    /// <summary>The Error lines logged while it lives.</summary>
    private sealed class LogCapture : IDisposable
    {
        public List<string> Errors { get; } = new();

        public LogCapture() => DiagnosticLog.Emitted += OnEmitted;

        private void OnEmitted(DiagnosticEvent entry)
        {
            if (entry.Level == DiagnosticLevel.Error)
            {
                Errors.Add(entry.Message);
            }
        }

        public void Dispose() => DiagnosticLog.Emitted -= OnEmitted;
    }

    // ── An advisor's models (2026-11-22, Change the model; the lines' linked model) ──

    [Fact]
    public async Task ListModelsFor_TheEmbeddedUrl_IsTheInstalledModels_OrTheSwitchedOffRefusal()
    {
        _embedded.Installed("gemma-4-e2b", "gemma-4-e4b-qat");
        using var session = Session();

        var (listed, problem) = await session.ListModelsForAsync(Embedded(), CancellationToken.None);
        Assert.Null(problem);
        Assert.Equal(["gemma-4-e2b", "gemma-4-e4b-qat"], listed!.Value.ModelIds);
        Assert.Equal("2 embedded models", listed.Value.Detail);
        Assert.Empty(_embedded.Starts);   // nothing started to list them

        using var off = Session();
        await off.ConnectAsync(new AppSettingsData { EmbeddedLlmServer = false }, CancellationToken.None);
        Assert.Equal((null, EmbeddedLlmText.SwitchedOffError), await off.ListModelsForAsync(Embedded(), CancellationToken.None));
        Assert.Null(off.LinkedModelOf(Embedded("gemma-4-e2b")));   // 2026-11-23, review #36: switched off, the link fails, so no model
        Assert.Equal(["1 embedded model", "0 embedded models"], new[] { EmbeddedLlmText.InstalledCount(1), EmbeddedLlmText.InstalledCount(0) });
    }

    [Fact]
    public async Task ListModelsFor_TheEmbeddedUrl_WithNoneInstalled_IsAnEmptyList()
    {
        using var session = Session();
        var (listed, problem) = await session.ListModelsForAsync(Embedded(), CancellationToken.None);
        Assert.Null(problem);
        Assert.Empty(listed!.Value.ModelIds);
        Assert.False(listed.Value.Exists);
        Assert.Null(session.LinkedModelOf(Embedded()));   // none saved, none running, none installed
    }

    [Fact]
    public async Task LinkedModelOf_TheEmbeddedUrl_IsTheSaved_TheRunning_OrTheFirstInstalled()
    {
        _embedded.Installed("gemma-4-e2b", "gemma-4-e4b-qat");
        using var session = Session();
        Assert.Equal("gemma-4-e2b", session.LinkedModelOf(Embedded()));                  // none running: the one the link would start
        Assert.Equal("gemma-4-e4b-qat", session.LinkedModelOf(Embedded("gemma-4-e4b-qat")));

        await session.ConnectAsync(Embedded("gemma-4-e4b-qat"), CancellationToken.None);
        Assert.Equal("gemma-4-e4b-qat", session.LinkedModelOf(Embedded()));              // none saved: the running one

        // Another saved model: under parent-server (the default) the link shares the running one; under multi-server its own.
        Assert.Equal("gemma-4-e4b-qat", session.LinkedModelOf(Embedded("gemma-4-e2b")));
        session.SettingsNow = () => new AppSettingsData { AdvisorEmbedded = "multi-server" };
        Assert.Equal("gemma-4-e2b", session.LinkedModelOf(Embedded("gemma-4-e2b")));
        session.SettingsNow = () => new AppSettingsData { AdvisorEmbedded = "parent-server" };
        Assert.Equal("gemma-4-e4b-qat", session.LinkedModelOf(Embedded("gemma-4-e2b")));
    }
}

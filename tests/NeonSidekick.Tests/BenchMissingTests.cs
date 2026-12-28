using System.Net;
using NeonSidekick.App;
using NeonSidekick.Bench;
using NeonSidekick.Docker;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary><c>/bench missing</c> (2026-12-28): what counts as missing, LM Studio's own API, the levels measured, the models found, and the batch over a real session.</summary>
public sealed class BenchMissingTests : IDisposable
{
    private const string Lms = "http://127.0.0.1:1234/";
    private const string Embedded = "http://embedded.localhost/v1";
    private static readonly ReasoningChoices LowMedium = ReasoningChoices.FromByLevel(["none", "low", "medium", "medium", "medium"])!;

    private readonly string _dir = Directory.CreateTempSubdirectory("bench-missing").FullName;
    private readonly StubHttpMessageHandler _http = new();
    private readonly EndlessChatClient _chat = new();
    private readonly List<LlmEndpoint> _endpoints = [];
    private readonly FakeEmbeddedLlm _embedded = new();
    private readonly FakeDockerServers _docker = new();
    private readonly LlmSession _session;
    private readonly BenchHistory _history;
    private readonly ManualTimeProvider _time = new();
    private readonly AppSettingsData _settings = new() { EmbeddedLlmServer = true, LlmReasoning = "medium" };

    public BenchMissingTests()
    {
        _history = new BenchHistory(_dir);
        _session = new LlmSession(new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)), new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (endpoint, _) => { _endpoints.Add(endpoint); return _chat; }, _time, embedded: _embedded, dockerServers: _docker);
        _http.Map("http://127.0.0.1:59999/props", HttpStatusCode.OK, "{\"default_generation_settings\":{\"n_ctx\":32768}}");
    }

    public void Dispose()
    {
        _session.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    internal static BenchRun Full(string model, string? level, string server = "http://127.0.0.1:1234/v1", BenchVerdict verdict = BenchVerdict.Pass) => new()
    {
        At = DateTimeOffset.UnixEpoch,
        Model = model,
        Server = server,
        Reasoning = level,
        Results = [.. BenchCatalog.All.Select(t => new BenchResult { Test = t.Id, Verdict = verdict, Reason = "why", Seconds = 1 })],
    };

    private static string[] Words(IReadOnlyList<ReasoningRow> rows) => [.. rows.Select(r => r.Word)];

    // ── What is missing ─────────────────────────────────────────────────────

    [Fact]
    public void AFullRun_HasEveryTest_IsNotCanceled_NorAllErrors_NorAHostedApis()
    {
        Assert.True(BenchMissing.IsFull(Full("a", "low")));
        Assert.True(BenchMissing.IsFull(Full("a", "low", verdict: BenchVerdict.Skipped)));
        Assert.False(BenchMissing.IsFull(Full("a", "low", verdict: BenchVerdict.Error)));
        Assert.False(BenchMissing.IsFull(Full("a", "low", "https://api.openai.com/v1")));
        Assert.False(BenchMissing.IsFull(Full("a", "low", "http://claude-code.localhost/v1")));
        var stopped = Full("a", "low");
        stopped.Cancelled = true;
        Assert.False(BenchMissing.IsFull(stopped));
        var short1 = Full("a", "low");
        short1.Results.RemoveAt(3);
        Assert.False(BenchMissing.IsFull(short1));
    }

    [Fact]
    public void MissingLevels_AreTheRowsNoFullRunLeadsTo()
    {
        BenchRun[] runs = [Full("Gemma", "medium"), Full("other", "none"), Full("gemma", null), Full("gemma", BenchText.ReasoningDefault)];
        Assert.Equal(["none"], Words(BenchMissing.Of(runs, ["gemma"], ReasoningChoices.OnOff)));   // medium is Gemma's on
        Assert.Equal(["none", "low", "high", "xhigh"], Words(BenchMissing.Of(runs, ["gemma"], ReasoningChoices.All)));
        Assert.Equal(["none", "low"], Words(BenchMissing.Of(runs, ["gemma"], LowMedium)));
        Assert.Empty(BenchMissing.Of([.. runs, Full("gemma-instance", "none")], ["gemma", "gemma-instance"], ReasoningChoices.OnOff));
    }

    [Fact]
    public void AContainer_IsKnownByItsId_NotItsName()
    {
        var run = Full("qwen", "low");
        run.ContainerId = "abc";
        run.Levels = [.. LowMedium.ByLevel];
        Assert.Equal("qwen", BenchMissing.OfContainer([run], "abc")!.Value.Model);
        Assert.Equal(LowMedium.Words, BenchMissing.OfContainer([run], "abc")!.Value.Levels.Words);
        Assert.Null(BenchMissing.OfContainer([run], "made-again"));
        run.Levels = ["none"];   // edited by hand
        Assert.Null(BenchMissing.OfContainer([run], "abc"));
    }

    [Fact]
    public void NoteContainer_NeverTakesAnotherContainersOnlyNote()
    {
        _history.Append(Full("qwen", "none"));
        _history.NoteContainer("qwen", "one", LowMedium.ByLevel);
        _history.NoteContainer("qwen", "two", LowMedium.ByLevel);   // one's is the only run: it stays
        Assert.Equal("one", Assert.Single(_history.Runs()).ContainerId);
        _history.Append(Full("qwen", "low"));
        _history.NoteContainer("qwen", "two", LowMedium.ByLevel);
        Assert.Equal(["one", "two"], _history.Runs().Select(r => r.ContainerId));
        _history.NoteContainer("gemma", "three", null);   // no run of it: nothing to note
        Assert.Equal(2, _history.Runs().Count);
    }

    // ── Measured levels ─────────────────────────────────────────────────────

    public static TheoryData<string, string?> Measurements => new()
    {
        { "27:a 67:b 67:b 67:b 67:b", "none, on" },
        { "27:a 67:b 67:b x 67:b", "none, low" },   // high refused: no row of its own, and the rest are one
        { "27:a 67:b 67:c x 67:d", "none, low, medium, xhigh" },
        { "50:a 50:b 50:c 50:d 50:e", "none, low, medium, high, xhigh" },   // the same tokens, another reply each
        { "50:a 50:a 50:a 50:a 50:a", "none" },
        { "x x x x x", null },
    };

    [Theory]
    [MemberData(nameof(Measurements))]
    public void MeasuredLevels_AreThoseThatDiffer(string answers, string? rows)
    {
        var read = answers.Split(' ').Select(a => a == "x" ? ((long?, string)?)null : (long.Parse(a.Split(':')[0], System.Globalization.CultureInfo.InvariantCulture), a.Split(':')[1])).ToList();
        var found = BenchMissing.Measured(read);
        Assert.Equal(rows, found is null ? null : string.Join(", ", found.Rows.Select(r => r.Word)));
    }

    // ── LM Studio ───────────────────────────────────────────────────────────

    private const string LmsList = """
        {"models":[
          {"type":"llm","key":"qwen/qwen3.8","loaded_instances":[],"capabilities":{"reasoning":{"allowed_options":["off","on"],"default":"on"}}},
          {"type":"llm","key":"gpt-oss","loaded_instances":[],"capabilities":{"reasoning":{"allowed_options":["low","medium","high"]}}},
          {"type":"llm","key":"plain","loaded_instances":[{"id":"plain:2","config":{"context_length":8192}}],"capabilities":{"vision":false}},
          {"type":"embedding","key":"nomic","loaded_instances":[]}]}
        """;

    [Fact]
    public void LmStudiosList_IsItsChatModels_TheirLevels_AndWhatIsLoaded()
    {
        var models = LmStudio.Parse(LmsList)!;
        Assert.Equal(["qwen/qwen3.8", "gpt-oss", "plain"], models.Select(m => m.Key));
        Assert.Equal(["none", "on"], models[0].Levels!.Rows.Select(r => r.Word));
        Assert.Equal(["low", "medium", "high"], models[1].Levels!.Rows.Select(r => r.Word));   // it can't stop thinking
        Assert.Null(models[2].Levels);
        Assert.True(models[2].Is("PLAIN:2") && models[2].Is("plain") && !models[2].Is("plain:3"));
        Assert.Null(LmStudio.Parse("{\"models\":[{\"name\":\"an ollama\"}]}"));
        Assert.Null(LmStudio.Parse("{\"data\":[]}"));
        Assert.Null(LmStudio.Parse("not json"));
    }

    [Fact]
    public async Task LmStudio_LoadsByKey_AndUnloadsByTheInstanceItWasTold()
    {
        _http.Map(Lms + "api/v1/models/load", HttpStatusCode.OK, "{\"type\":\"llm\",\"instance_id\":\"qwen:1\",\"status\":\"loaded\"}")
            .Map(Lms + "api/v1/models/unload", HttpStatusCode.OK, "{\"instance_id\":\"qwen:1\"}");
        var studio = new LmStudio(new HttpClient(_http));
        var (instance, problem) = await studio.LoadAsync(new Uri(Lms + "v1"), "key", "qwen", CancellationToken.None);
        Assert.Equal("qwen:1", instance);
        Assert.Null(problem);
        Assert.True(await studio.UnloadAsync(new Uri(Lms + "v1"), "key", instance!, CancellationToken.None));
        Assert.Equal(["{\"model\":\"qwen\"}", "{\"instance_id\":\"qwen:1\"}"], _http.Requests.Select(r => r.Body));
        Assert.All(_http.Requests, r => Assert.Equal("Bearer key", r.Authorization));
    }

    [Fact]
    public async Task LmStudio_ARefusedLoad_SaysTheStatus_NeverTheKey()
    {
        _http.Map(Lms + "api/v1/models/load", HttpStatusCode.Unauthorized, "{\"error\":\"no\"}");
        var (instance, problem) = await new LmStudio(new HttpClient(_http)).LoadAsync(new Uri(Lms + "v1"), "s3cret", "qwen", CancellationToken.None);
        Assert.Null(instance);
        Assert.Contains("401", problem);
        Assert.DoesNotContain("s3cret", problem);
    }

    // ── The models found ────────────────────────────────────────────────────

    private void SavedServer(string url, string name)
    {
        _settings.LlmServers = [.. _settings.LlmServers ?? [], new SelfHostedServer(url, name)];
    }

    private Task<BenchMissingList> FindAsync() => _session.FindBenchMissingAsync(_settings, _history.Runs(), CancellationToken.None);

    [Fact]
    public async Task LmStudio_WithNothingLoaded_IsKnownByItsOwnList()
    {
        _http.Map(Lms + "v1/models", HttpStatusCode.OK, "{\"data\":[]}").Map(Lms + "api/v1/models", HttpStatusCode.OK, LmsList);
        SavedServer(Lms + "v1", "LMS");
        _history.Append(Full("qwen/qwen3.8", "high"));
        _history.Append(Full("plain:2", "none"));

        var list = await FindAsync();

        Assert.Equal(["qwen/qwen3.8", "gpt-oss", "plain"], list.Targets.Select(t => t.Name));
        Assert.All(list.Targets, t => Assert.Equal("LMS", t.Group));
        Assert.Equal(["none"], Words(list.Targets[0].Missing));
        Assert.Null(list.Targets[2].Levels);   // it doesn't say: read when it loads
        Assert.Contains(BenchText.MissingLeftLoaded("LMS", ["plain:2"]), list.Notes);
    }

    [Fact]
    public async Task SavedServers_OneNotAnswering_OneOffTheNetwork_OneAContainersPort()
    {
        _http.Map("http://127.0.0.1:8000/v1/models", HttpStatusCode.OK, "{\"data\":[{\"id\":\"mine\",\"owned_by\":\"vllm\"},{\"id\":\"text-embed-3\",\"owned_by\":\"vllm\"}]}")
            .Map("https://models.example.com/v1/models", HttpStatusCode.OK, "{\"data\":[{\"id\":\"theirs\",\"owned_by\":\"vllm\"}]}");
        SavedServer("http://127.0.0.1:8000/v1", "Mine");
        SavedServer("http://127.0.0.1:9000/v1", "Down");
        SavedServer("https://models.example.com/v1", "Away");
        SavedServer("https://api.openai.com/v1", "Paid");

        var list = await FindAsync();

        Assert.Equal(["mine", "theirs"], list.Targets.Select(t => t.Model));
        Assert.Equal(["mine"], list.Ticked.Select(t => t.Model));
        Assert.Contains(BenchText.MissingNoAnswer("Down"), list.Notes);
        Assert.Contains(BenchText.MissingLeftOut(list), l => l.StartsWith("Away is left out", StringComparison.Ordinal));
        Assert.DoesNotContain(_http.Requests, r => r.Uri.Host == "api.openai.com");
    }

    [Fact]
    public async Task EmbeddedModels_AreTheInstalledOnes_NeverAnOutdatedCopy()
    {
        _embedded.Installed("gemma-4-e2b").Outdated("gemma-4-e4b-qat");
        _embedded.ReasoningLevels = new EmbeddedReasoningLevels(_dir);
        _embedded.ReasoningLevels.Save(_embedded.Catalog.Single(m => m.Id == "gemma-4-e2b"), new TemplateEfforts([], [], TemplateThinking.Switch));

        Assert.Equal(["gemma-4-e2b"], (await FindAsync()).Targets.Select(t => t.Model));

        _settings.EmbeddedLlmServer = false;
        Assert.Empty((await FindAsync()).Targets);
    }

    // ── The batch ───────────────────────────────────────────────────────────

    private sealed class Host(AppSettingsData settings) : IBenchBatchHost
    {
        public List<string> Steps { get; } = [];
        public List<string?> Levels { get; } = [];
        public List<string> Said { get; } = [];
        public Action<BenchResult>? OnResult { get; set; }

        public AppSettingsData Settings => settings;

        public Task StepAsync(string label, Func<Action<string>, Task> step)
        {
            Steps.Add(label);
            return step(_ => { });
        }

        public Task BetweenAsync(string? level)
        {
            Levels.Add(level);
            return Task.CompletedTask;
        }

        public void Notice(string text) => Said.Add(text);

        public void Error(string text) => Said.Add("error: " + text);

        public void Heading(BenchRun run, IReadOnlyList<BenchTest> tests, BenchContext context)
        {
        }

        public void Result(BenchResult result, IReadOnlyList<BenchTest> tests) => OnResult?.Invoke(result);

        public void Ended(BenchRun run, bool saved) => Said.Add(BenchText.MissingScore(run));
    }

    private async Task<(BenchBatch Batch, Host Host)> RunAsync(Action<Host>? setUp = null, CancellationToken cancellationToken = default)
    {
        var list = await FindAsync();
        var host = new Host(_settings);
        setUp?.Invoke(host);
        var batch = new BenchBatch(_session, _history, _time, host);
        await batch.RunAsync(BenchMissing.Order(list.Ticked, _session.ShownBaseUrl, _session.ShownModelId), cancellationToken);
        return (batch, host);
    }

    private void Levels(string id, string thinking = "switch")
    {
        _embedded.ReasoningLevels ??= new EmbeddedReasoningLevels(_dir);
        _embedded.ReasoningLevels.Save(_embedded.Catalog.Single(m => m.Id == id), new TemplateEfforts([], [], Enum.Parse<TemplateThinking>(thinking, ignoreCase: true)));
    }

    [Fact]
    public async Task ABatch_RunsEachMissingLevelOfEachModel_AndTheNextFindsNothing()
    {
        _embedded.Installed("gemma-4-e2b", "gemma-4-e4b-qat");
        Levels("gemma-4-e2b");
        Levels("gemma-4-e4b-qat");
        _settings.LlmContextLength = 4096;   // typed for the profile's own model, which neither is
        _settings.LlmUrl = "http://127.0.0.1:1234/v1";
        var found = await FindAsync();
        Assert.All(found.Targets, t => Assert.Equal(["none", "on"], Words(t.Missing)));

        var (batch, host) = await RunAsync();

        Assert.Equal(4, batch.Runs.Count);
        Assert.False(batch.Stopped);
        Assert.Empty(batch.Skipped);
        Assert.All(_history.Runs(), r => Assert.True(BenchMissing.IsFull(r)));
        Assert.All(_history.Runs(), r => Assert.Equal(32768, r.ContextWindow));
        Assert.Equal(Embedded, _history.Runs()[0].Server.TrimEnd('/'));
        // One model's levels before the next's, so each loads once.
        Assert.Equal(2, _embedded.Starts.Zip(_embedded.Starts.Skip(1)).Count(p => p.First != p.Second) + 1);
        Assert.Contains("none", host.Levels);
        Assert.Contains("on", host.Levels);
        Assert.Contains(host.Steps, s => s.StartsWith("4 of 4 · ", StringComparison.Ordinal));
        Assert.Empty((await FindAsync()).Targets);
        Assert.Equal(2, (await FindAsync()).Complete);
        Assert.Equal("http://127.0.0.1:1234/v1", _settings.LlmUrl);
    }

    [Fact]
    public async Task Esc_KeepsWhatFinished_AndTheNextBatchGoesOnFromThere()
    {
        _embedded.Installed("gemma-4-e2b");
        Levels("gemma-4-e2b");
        using var stop = new CancellationTokenSource();
        int results = 0;
        var (batch, _) = await RunAsync(h => h.OnResult = _ => { if (++results == 12) { stop.Cancel(); } }, stop.Token);

        Assert.True(batch.Stopped);
        Assert.Equal([false, true], batch.Runs.Select(r => r.Cancelled));
        Assert.Single(Assert.Single((await FindAsync()).Targets).Missing);

        var (again, _) = await RunAsync();
        Assert.Single(again.Runs);
        Assert.Empty((await FindAsync()).Targets);
    }

    [Fact]
    public async Task AModelThatDoesNotLoad_IsSkipped_TheOthersRun()
    {
        _embedded.Installed("gemma-4-e2b");
        _embedded.StartFailure = "out of memory";
        _http.Map("http://127.0.0.1:8000/v1/models", HttpStatusCode.OK, "{\"data\":[{\"id\":\"mine\",\"owned_by\":\"vllm\"}]}");
        SavedServer("http://127.0.0.1:8000/v1", "Mine");
        _history.Append(Full("mine", "none", "http://127.0.0.1:8000/v1"));
        _chat.Answer = (_, _) => [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];

        var (batch, host) = await RunAsync();

        Assert.Contains(batch.Skipped, s => s.StartsWith("gemma-4-e2b didn't load", StringComparison.Ordinal));
        // mine's server says nothing of its levels, and every answer was the same: one level, which is covered.
        Assert.Contains(BenchText.MissingComplete("mine"), host.Said);
        Assert.Empty(batch.Runs);
        Assert.Equal(5, _chat.Requests.Count(r => r.Temperature == 0));
    }

    [Fact]
    public async Task AServerThatStopsAnswering_EndsTheRun_AndTheErrorIsNoResult()
    {
        bool up = true;
        _http.Map("http://127.0.0.1:8000/v1/models", (_, _) => up ? Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"data\":[{\"id\":\"mine\",\"owned_by\":\"vllm\"}]}"))
            : throw new HttpRequestException("refused"));
        SavedServer("http://127.0.0.1:8000/v1", "Mine");
        _chat.Answer = (at, options) =>
        {
            if (at < 7)
            {
                return [FakeChatClient.Text("drawer " + options?.Reasoning?.Effort), FakeChatClient.Usage(90, 2)];   // five levels, then two tests
            }

            up = false;
            throw new HttpRequestException("connection refused");
        };

        var (batch, _) = await RunAsync();

        var run = Assert.Single(batch.Runs);
        Assert.True(run.Cancelled);
        Assert.DoesNotContain(run.Results, r => r.Verdict == BenchVerdict.Error);
        Assert.Equal([BenchText.MissingGone("mine", "Mine")], batch.Skipped);
        Assert.False(batch.Stopped);
    }

    [Fact]
    public async Task LmStudio_IsLoadedOnce_AndUnloadedByItsInstance_AlsoAfterEsc()
    {
        bool loaded = false;
        _http.Map(Lms + "v1/models", (_, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, loaded ? "{\"data\":[{\"id\":\"q:1\",\"owned_by\":\"organization_owner\"}]}" : "{\"data\":[]}")))
            .Map(Lms + "api/v1/models/load", (_, _) => { loaded = true; return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"instance_id\":\"q:1\"}")); })
            .Map(Lms + "api/v1/models/unload", (_, _) => { loaded = false; return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}")); })
            .Map(Lms + "api/v1/models", (_, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"models\":[{\"type\":\"llm\",\"key\":\"qwen/q\",\"loaded_instances\":[" + (loaded ? "{\"id\":\"q:1\"}" : "") + "],\"capabilities\":{\"reasoning\":{\"allowed_options\":[\"off\",\"on\"]}}}]}")))
            .Map(Lms + "api/v0/models", HttpStatusCode.OK, "{\"data\":[{\"id\":\"q:1\",\"loaded_context_length\":16384}]}");
        SavedServer(Lms + "v1", "LMS");
        using var stop = new CancellationTokenSource();
        int results = 0;

        var (batch, _) = await RunAsync(h => h.OnResult = _ => { if (++results == 12) { stop.Cancel(); } }, stop.Token);

        Assert.True(batch.Stopped);
        Assert.Equal(["qwen/q", "qwen/q"], _history.Runs().Select(r => r.Model));   // the key, not the instance
        Assert.Equal(16384, _history.Runs()[0].ContextWindow);
        Assert.Equal(["{\"model\":\"qwen/q\"}"], _http.Requests.Where(r => r.Uri.AbsolutePath.EndsWith("/load", StringComparison.Ordinal)).Select(r => r.Body));
        Assert.Equal(["{\"instance_id\":\"q:1\"}"], _http.Requests.Where(r => r.Uri.AbsolutePath.EndsWith("/unload", StringComparison.Ordinal)).Select(r => r.Body));
        Assert.Contains(_endpoints, e => e.ModelId == "q:1");
    }

    [Fact]
    public async Task LmStudio_EscUnderTheLoad_UnloadsWhatItLoaded()
    {
        bool loaded = false;
        using var stop = new CancellationTokenSource();
        _http.Map(Lms + "v1/models", HttpStatusCode.OK, "{\"data\":[]}")
            .Map(Lms + "api/v1/models/load", async (_, token) => { loaded = true; stop.Cancel(); await Task.Delay(Timeout.Infinite, token); return null!; })
            .Map(Lms + "api/v1/models/unload", (_, _) => { loaded = false; return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}")); })
            .Map(Lms + "api/v1/models", (_, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"models\":[{\"type\":\"llm\",\"key\":\"qwen/q\",\"loaded_instances\":[" + (loaded ? "{\"id\":\"q:1\"}" : "") + "]}]}")));
        SavedServer(Lms + "v1", "LMS");

        var (batch, _) = await RunAsync(cancellationToken: stop.Token);

        Assert.True(batch.Stopped);
        Assert.False(loaded);
        Assert.Empty(_history.Runs());
    }

    /// <summary>A plain connect to LM Studio, no batch: <c>/reasoning</c> offers what it says the model takes, not all five.</summary>
    [Fact]
    public async Task LmStudio_AConnect_GivesReasoningItsLevels()
    {
        _http.Map(Lms + "v1/models", HttpStatusCode.OK, "{\"data\":[{\"id\":\"q:1\",\"owned_by\":\"organization_owner\"}]}")
            .Map(Lms + "api/v1/models", HttpStatusCode.OK, "{\"models\":[{\"type\":\"llm\",\"key\":\"qwen/q\",\"loaded_instances\":[{\"id\":\"q:1\"}],\"capabilities\":{\"reasoning\":{\"allowed_options\":[\"off\",\"on\"]}}}]}");
        _settings.LlmUrl = Lms + "v1";
        _settings.LlmModel = "q:1";

        await _session.ConnectAsync(_settings, null, CancellationToken.None);

        Assert.Equal(["none", "on"], _session.ReasoningChoicesFor(_settings)!.Rows.Select(r => r.Word));
    }

    [Fact]
    public async Task LmStudio_AModelAlreadyLoaded_IsUsed_AndStaysLoaded()
    {
        _http.Map(Lms + "v1/models", HttpStatusCode.OK, "{\"data\":[{\"id\":\"q:1\",\"owned_by\":\"organization_owner\"}]}")
            .Map(Lms + "api/v1/models/", HttpStatusCode.InternalServerError, "")
            .Map(Lms + "api/v1/models", HttpStatusCode.OK, "{\"models\":[{\"type\":\"llm\",\"key\":\"qwen/q\",\"loaded_instances\":[{\"id\":\"q:1\"}],\"capabilities\":{\"reasoning\":{\"allowed_options\":[\"off\",\"on\"]}}}]}");
        SavedServer(Lms + "v1", "LMS");

        var (batch, _) = await RunAsync();

        Assert.Equal(2, batch.Runs.Count);
        Assert.DoesNotContain(_http.Requests, r => r.Uri.AbsolutePath.EndsWith("load", StringComparison.Ordinal));
    }

    [WindowsFact]
    public async Task AContainer_IsJudgedOnceItRuns_AndNamedInItsRuns()
    {
        _settings.DockerServers = true;
        _settings.DockerServerContainers = ["qwen_box"];
        _docker.List = new DockerServerList([new DockerContainer("id-1", "qwen_box", "vllm/vllm-openai:latest", "sha", "exited", "Exited (0)", 0, [], new Dictionary<string, string>(), [], [])], [], null);
        _docker.Answer = _ => FakeDockerServers.Ready("served");
        _chat.Answer = (_, options) => [FakeChatClient.Text(options?.Reasoning?.Effort is Microsoft.Extensions.AI.ReasoningEffort.None or null ? "a" : "b"), FakeChatClient.Usage(options?.Reasoning?.Effort is Microsoft.Extensions.AI.ReasoningEffort.None ? 20 : 60, 2)];
        Assert.Null(Assert.Single((await FindAsync()).Targets).Levels);
        Assert.DoesNotContain(_docker.Calls, c => c.StartsWith("switch", StringComparison.Ordinal));

        var (batch, _) = await RunAsync();

        Assert.Equal(["none", "on"], batch.Runs.Select(r => ReasoningChoices.FromByLevel(r.Levels)!.InForce(r.Reasoning!).Word));
        Assert.All(_history.Runs(), r => Assert.Equal(("served", "id-1"), (r.Model, r.ContainerId)));
        Assert.Equal(1, (await FindAsync()).Complete);   // known by its id now, without starting it

        await batch.LeaveAsync(_settings, always: false, null, CancellationToken.None);
        Assert.False(_docker.IsRunning("qwen_box"));
        Assert.Null(_session.Endpoint);
    }

    [Fact]
    public void TheCopy_KeepsTheVariablesKeyAndTheTypedWindow_ForTheProfilesOwnServerAlone()
    {
        _settings.LlmUrl = "http://127.0.0.1:1234/v1";
        _settings.LlmModel = "mine";
        _settings.LlmApiKey = "from-the-variable";
        _settings.LlmContextLength = 4096;
        var batch = new BenchBatch(_session, _history, _time, new Host(_settings));
        BenchTarget Target(string url, string model) => new(BenchTargetKind.Saved, "x", new Uri(url), model, model, null);

        var own = batch.CopyFor(Target("http://127.0.0.1:1234/v1", "mine"), "mine", "low");
        Assert.Equal(("from-the-variable", 4096, "low"), (own.LlmApiKey, own.LlmContextLength, own.LlmReasoning));
        var sibling = batch.CopyFor(Target("http://127.0.0.1:1234/v1", "another"), "another", "low");
        Assert.Equal(("from-the-variable", 0), (sibling.LlmApiKey, sibling.LlmContextLength));
        var other = batch.CopyFor(Target("http://127.0.0.1:8000/v1", "mine"), "mine", "low");
        Assert.Equal(("", 0), (other.LlmApiKey, other.LlmContextLength));
        Assert.Equal("medium", _settings.LlmReasoning);
    }

    [Fact]
    public void TheOrder_PutsWhatIsInUseFirst()
    {
        BenchTarget T(BenchTargetKind kind, string url, string model) => new(kind, "g", new Uri(url), model, model, null);
        var a = T(BenchTargetKind.Embedded, Embedded, "a");
        var b = T(BenchTargetKind.Embedded, Embedded, "b");
        var box = T(BenchTargetKind.Docker, DockerEndpoint.BaseUrl("box").AbsoluteUri, "");
        var saved = T(BenchTargetKind.Saved, "http://127.0.0.1:1234/v1", "s");
        Assert.Equal([b, a, box, saved], BenchMissing.Order([saved, box, a, b], new Uri(Embedded), "b"));
        Assert.Equal([box, a, b, saved], BenchMissing.Order([a, b, saved, box], box.Url, "served"));
        Assert.Equal([a, b, box, saved], BenchMissing.Order([saved, box, a, b], saved.Url, "s"));
    }

    // ── The words ───────────────────────────────────────────────────────────

    [Fact]
    public void TheCount_FollowsTheTicks()
    {
        BenchTarget Known(int missing) => new(BenchTargetKind.Embedded, "g", new Uri(Embedded), "m", "m", ReasoningChoices.All) { Missing = [.. ReasoningChoices.All.Rows.Take(missing)] };
        var later = new BenchTarget(BenchTargetKind.Docker, "g", new Uri(Embedded), "", "c", null);
        Assert.Equal("5 runs on 2 models, and 1 more model whose levels are read when it loads. 3 models have every level.", BenchText.MissingCount([Known(2), Known(3), later], 3));
        Assert.Equal("1 run on 1 model.", BenchText.MissingCount([Known(1)], 0));
        Assert.Equal("2 models whose levels are read when they load. 1 model has every level.", BenchText.MissingCount([later, later with { Name = "d" }], 1));
        Assert.Equal("Nothing ticked.", BenchText.MissingCount([], 0));
        Assert.Equal("3 of 12+ · gemma · none", BenchText.MissingAt(3, 12, true, "gemma", "none"));
    }

    [Fact]
    public void LongPrompts_OfTwoRuns_DifferFromTheirFirstLine_AndStillFit()
    {
        var one = new BenchContext(131072) { Unique = BenchContext.NewUnique() };
        var two = new BenchContext(131072) { Unique = BenchContext.NewUnique() };
        string[] ids = [.. BenchCatalog.All.Where(t => t.SizedToWindow || t.Id == "multihop").Select(t => t.Id)];
        Assert.Contains("needle", ids);
        var starts = new HashSet<string>();
        foreach (string id in ids)
        {
            foreach (var context in new[] { one, two })
            {
                string text = BenchCatalog.Find(id)!.BuildRequest(context).Messages[^1].Text;
                Assert.StartsWith("Context:\nDocument ", text, StringComparison.Ordinal);
                Assert.True(starts.Add(string.Join('\n', text.Split('\n').Take(2))), id);
                Assert.Equal(text, BenchCatalog.Find(id)!.BuildRequest(context).Messages[^1].Text);   // the same within a run
            }
        }
    }
}

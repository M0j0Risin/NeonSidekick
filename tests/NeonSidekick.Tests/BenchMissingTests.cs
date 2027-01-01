using System.Net;
using Microsoft.Extensions.AI;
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
        _history = new BenchHistory(_dir, () => { });
        _session = new LlmSession(new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)), new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (endpoint, _) => { _endpoints.Add(endpoint); _chat.ReasoningChoices = null; return _chat; }, _time, embedded: _embedded, dockerServers: _docker);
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
        // Errors and skips with nothing graded (2026-12-30, the review's #11): the server refused every test it was asked.
        var refused = Full("a", "low", verdict: BenchVerdict.Error);
        refused.Results[4].Verdict = BenchVerdict.Skipped;
        Assert.False(BenchMissing.IsFull(refused));
        refused.Results[0].Verdict = BenchVerdict.Fail;
        Assert.True(BenchMissing.IsFull(refused));
    }

    /// <summary>A container noted on a saved server's run keeps its levels apart (2026-12-30, the review's #7): that server's own were written over.</summary>
    [Fact]
    public void NoteContainer_LeavesTheRunsOwnLevels()
    {
        var own = Full("qwen", "low");
        own.Levels = [.. LowMedium.ByLevel];
        _history.Append(own);

        _history.NoteContainer("qwen", "box", ReasoningChoices.OnOff.ByLevel);

        var runs = _history.Runs();
        Assert.Equal(LowMedium.Words, BenchMissing.SavedLevels(runs, ["qwen"], new Uri(Lms + "v1"))!.Words);
        Assert.Equal(ReasoningChoices.OnOff.Words, BenchMissing.OfContainer(runs, "box")!.Value.Levels.Words);
    }

    /// <summary>A run noted before the levels were kept apart holds the container's: it speaks for the server only when no other run does.</summary>
    [Fact]
    public void SavedLevels_ARunNotedTheOldWay_IsTheLastWord()
    {
        var right = Full("qwen", "low");
        right.Levels = [.. LowMedium.ByLevel];
        var noted = Full("qwen", "none");
        (noted.ContainerId, noted.Levels) = ("box", [.. ReasoningChoices.OnOff.ByLevel]);

        Assert.Equal(LowMedium.Words, BenchMissing.SavedLevels([right, noted], ["qwen"], new Uri(Lms + "v1"))!.Words);
        Assert.Equal(ReasoningChoices.OnOff.Words, BenchMissing.SavedLevels([noted], ["qwen"], new Uri(Lms + "v1"))!.Words);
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
        { "27:a 67:b! 67:b! 67:b! 67:b!", "none, low, medium, high, xhigh" },   // cut at the cap: like no other
        { "27:a 67:b 67:b! 67:b 67:b", "none, low, medium" },
    };

    [Theory]
    [MemberData(nameof(Measurements))]
    public void MeasuredLevels_AreThoseThatDiffer(string answers, string? rows)
    {
        var read = answers.Split(' ').Select(a => a == "x" ? ((long?, string, bool)?)null
            : (long.Parse(a.Split(':')[0], System.Globalization.CultureInfo.InvariantCulture), a.Split(':')[1].TrimEnd('!'), a.EndsWith('!'))).ToList();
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
        var (instance, problem, refused) = await studio.LoadAsync(new Uri(Lms + "v1"), "key", "qwen", CancellationToken.None);
        Assert.Equal("qwen:1", instance);
        Assert.Null(problem);
        Assert.False(refused);
        Assert.True(await studio.UnloadAsync(new Uri(Lms + "v1"), "key", instance!, CancellationToken.None));
        Assert.Equal(["{\"model\":\"qwen\"}", "{\"instance_id\":\"qwen:1\"}"], _http.Requests.Select(r => r.Body));
        Assert.All(_http.Requests, r => Assert.Equal("Bearer key", r.Authorization));
    }

    /// <summary>A refusal by status is one (2026-12-30, the last-15 review's #4); a status that only gave up waiting isn't, nor an answer without an instance.</summary>
    [Theory]
    [InlineData(500, true)]
    [InlineData(404, true)]
    [InlineData(408, false)]
    [InlineData(502, false)]
    [InlineData(503, false)]
    [InlineData(504, false)]
    [InlineData(200, false)]
    public async Task LmStudio_ALoad_IsRefusedByAStatusThatSaysSo(int status, bool refused)
    {
        _http.Map(Lms + "api/v1/models/load", (HttpStatusCode)status, "{}");
        var load = await new LmStudio(new HttpClient(_http)).LoadAsync(new Uri(Lms + "v1"), null, "qwen", CancellationToken.None);
        Assert.Null(load.Instance);
        Assert.NotNull(load.Problem);
        Assert.Equal(refused, load.Refused);
    }

    [Fact]
    public async Task LmStudio_ARefusedLoad_SaysTheStatus_NeverTheKey()
    {
        _http.Map(Lms + "api/v1/models/load", HttpStatusCode.Unauthorized, "{\"error\":\"no\"}");
        var (instance, problem, _) = await new LmStudio(new HttpClient(_http)).LoadAsync(new Uri(Lms + "v1"), "s3cret", "qwen", CancellationToken.None);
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
        public List<string> Labels { get; } = [];
        public Action<BenchResult>? OnResult { get; set; }

        public AppSettingsData Settings => settings;

        public Task StepAsync(string label, Func<Action<string>, Task> step)
        {
            Steps.Add(label);
            return step(Labels.Add);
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

    /// <summary>The saved runs' file held between two models (2026-12-30, the review's #12): what is missing can't be told, so that model is left out.</summary>
    [WindowsFact]
    public async Task AHeldFile_BetweenModels_SkipsTheModel_AndRunsNothing()
    {
        _embedded.Installed("gemma-4-e2b");
        Levels("gemma-4-e2b");
        _history.Append(Full("other", "none"));
        var list = await FindAsync();
        var batch = new BenchBatch(_session, _history, _time, new Host(_settings));
        using (new FileStream(_history.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await batch.RunAsync(list.Ticked, CancellationToken.None);
        }

        Assert.StartsWith("gemma-4-e2b is skipped. Couldn't read the saved bench runs: ", Assert.Single(batch.Skipped), StringComparison.Ordinal);
        Assert.Empty(batch.Runs);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>A damaged file is no empty one (2026-12-30, the last-15 review's #5): every level looked missing.</summary>
    [Fact]
    public async Task ADamagedFile_BetweenModels_SkipsTheModel_AndRunsNothing()
    {
        _embedded.Installed("gemma-4-e2b");
        Levels("gemma-4-e2b");
        var list = await FindAsync();
        Directory.CreateDirectory(Path.GetDirectoryName(_history.FilePath)!);
        File.WriteAllText(_history.FilePath, "{ not json");
        var batch = new BenchBatch(_session, _history, _time, new Host(_settings));

        await batch.RunAsync(list.Ticked, CancellationToken.None);

        Assert.StartsWith("gemma-4-e2b is skipped. Couldn't read the saved bench runs: tests.json is damaged (", Assert.Single(batch.Skipped), StringComparison.Ordinal);
        Assert.Empty(_chat.Requests);
        Assert.Equal("{ not json", File.ReadAllText(_history.FilePath));
    }

    // One saved server whose model's levels nobody says, so a batch measures them.
    private void MineToMeasure()
    {
        _http.Map("http://127.0.0.1:8000/v1/models", HttpStatusCode.OK, "{\"data\":[{\"id\":\"mine\",\"owned_by\":\"someone\"}]}");
        SavedServer("http://127.0.0.1:8000/v1", "Mine");
    }

    private static bool Measures(ChatOptions? options) => options?.Temperature == 0;

    /// <summary>Replies that stopped at the cap show nothing alike (2026-12-30, the review's #3): thinking that began the same made every level one, and the rest never ran.</summary>
    [Fact]
    public async Task MeasuredLevels_CutReplies_AreNotOneLevel()
    {
        MineToMeasure();
        int? cap = null;
        _chat.Answer = (_, options) =>
        {
            cap ??= options?.MaxOutputTokens;
            return Measures(options) ? [new ChatResponseUpdate(ChatRole.Assistant, "Let me think") { FinishReason = ChatFinishReason.Length }, FakeChatClient.Usage(20, 64)]
                : [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];
        };

        var (batch, _) = await RunAsync();

        Assert.Equal(ReasoningLevel.Levels, batch.Runs.Select(r => r.Reasoning));
        Assert.True(cap >= 1024);   // room to think and answer
    }

    /// <summary>A server that refuses every level refuses to chat (2026-12-30, the review's #19): it went on to five runs of errors.</summary>
    [Theory]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(401)]
    public async Task MeasuredLevels_EveryOneRefused_SkipsTheModel(int status)
    {
        MineToMeasure();
        _chat.Answer = (_, _) => throw new NeonSidekick.Llm.Hosted.HostedApiException("x", status, null, "no chat here");

        var (batch, _) = await RunAsync();

        Assert.StartsWith("mine refuses every request, so it is skipped", Assert.Single(batch.Skipped), StringComparison.Ordinal);
        Assert.Empty(batch.Runs);
        Assert.Equal(5, _chat.Requests.Count);
    }

    /// <summary>
    /// A server too busy to answer, or a refusal that isn't of the level (2026-12-30, the review's #18), says nothing of the levels: all five are tried.
    /// Counted as a refused level, <c>none</c> never ran.
    /// </summary>
    [Theory]
    [InlineData(429, 1)]
    [InlineData(408, 1)]
    [InlineData(503, 1)]
    [InlineData(404, 5)]
    [InlineData(422, 5, 4)]   // this one is the level's
    public async Task MeasuredLevels_ABusyAnswer_IsNoRefusedLevel(int status, int asked, int runs = 5)
    {
        MineToMeasure();
        _chat.Answer = (_, options) => Measures(options)
            ? options!.Reasoning!.Effort == ReasoningEffort.None ? throw new NeonSidekick.Llm.Hosted.HostedApiException("x", status, null, "not now")
                : [FakeChatClient.Text("a " + options.Reasoning.Effort), FakeChatClient.Usage(20, 2)]
            : [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];

        var (batch, _) = await RunAsync();

        Assert.Equal(asked, _chat.Requests.Count(r => r.Temperature == 0));
        Assert.Equal(runs, batch.Runs.Count);

        // What nothing told isn't kept as the model's levels (2026-12-30, the last-15 review's #38): one busy answer was the last word on it.
        Assert.All(_history.Runs(), r => Assert.Equal(runs == 5, r.Levels is null));
        Assert.Equal(runs == 5, BenchMissing.SavedLevels(_history.Runs(), ["mine"], new Uri("http://127.0.0.1:8000/v1")) is null);
    }

    /// <summary>
    /// Measured levels are the client's too, for every level of the batch (2026-12-30, the review's #6): the next connect asked the client, which couldn't
    /// say, and that stood in their place, so a saved run and its sampling went by all five.
    /// </summary>
    [Fact]
    public async Task MeasuredLevels_OutliveTheNextConnect_AndTheClientKnowsThem()
    {
        MineToMeasure();
        _chat.Answer = (_, options) => [FakeChatClient.Text(options?.Reasoning?.Effort is ReasoningEffort.None ? "a" : "b"), FakeChatClient.Usage(options?.Reasoning?.Effort is ReasoningEffort.None ? 20 : 60, 2)];
        var known = new HashSet<(string?, string)>();

        var (batch, _) = await RunAsync(h => h.OnResult = _ => known.Add((_session.Assistant!.ReasoningChoices?.Words, _session.ReasoningInForce("high"))));

        Assert.Equal(2, batch.Runs.Count);
        Assert.Equal([("none or on", "on")], known);
    }

    /// <summary>
    /// LM Studio's word on a model that can't stop thinking reaches the client, its sampling and an advisor's (2026-12-30, the review's #6): the pickers
    /// showed it, and the requests under <c>none</c> went out with No thinking's values.
    /// </summary>
    [Fact]
    public async Task LmStudio_AModelThatAlwaysThinks_KeepsThinkingsSampling_ALinksToo()
    {
        _http.Map(Lms + "v1/models", HttpStatusCode.OK, "{\"data\":[{\"id\":\"q:1\",\"owned_by\":\"organization_owner\"}]}")
            .Map(Lms + "api/v1/models", HttpStatusCode.OK, "{\"models\":[{\"type\":\"llm\",\"key\":\"qwen/q\",\"loaded_instances\":[{\"id\":\"q:1\"}],\"capabilities\":{\"reasoning\":{\"allowed_options\":[\"low\",\"medium\",\"high\"]}}}]}");
        _settings.LlmUrl = Lms + "v1";
        _settings.LlmModel = "q:1";
        _settings.LlmReasoning = "none";
        _settings.LlmSampling = new() { ["*"] = new() { Thinking = new() { Temperature = 0.9 }, NoThinking = new() { Temperature = 0.1 } } };

        await _session.ConnectAsync(_settings, null, CancellationToken.None);

        Assert.Equal("low, medium or high", _session.Assistant!.ReasoningChoices?.Words);
        Assert.Equal(0.9, _session.Assistant.Sampling!.Temperature);
        Assert.Equal(0.9, _session.ResolveSampling(_settings).Temperature);

        var (link, problem) = await _session.LinkAsync(_settings, CancellationToken.None);
        Assert.Null(problem);
        Assert.Equal(0.9, link!.Sampling!.Temperature);
        Assert.Equal("low", link.ReasoningInForce);
        link.Dispose();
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

    // Mine again, whose server is gone at each request index in lost, and answers a probe again once asked more than down times.
    private void MineThatGoesAway(int[] lost, int down = 1)
    {
        int refuse = 0;
        _http.Map("http://127.0.0.1:8000/v1/models", (_, _) => refuse-- <= 0 ? Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"data\":[{\"id\":\"mine\",\"owned_by\":\"vllm\"}]}"))
            : throw new HttpRequestException("refused"));
        SavedServer("http://127.0.0.1:8000/v1", "Mine");
        _chat.Answer = (at, options) =>
        {
            if (!lost.Contains(at))
            {
                return [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];   // five measuring the levels, all alike: one level
            }

            refuse = down;
            throw new HttpRequestException("connection refused");
        };
    }

    /// <summary>
    /// A server that comes back is connected to again, and the run goes on from the test it was lost on (2026-12-30, the review's #21): one drop threw a
    /// run of minutes away, and every later level of that model with it.
    /// </summary>
    [Fact]
    public async Task AServerThatComesBack_GoesOnFromTheTestItWasLostOn()
    {
        MineThatGoesAway([7]);

        var (batch, host) = await RunAsync();

        var run = Assert.Single(batch.Runs);
        Assert.True(BenchMissing.IsFull(run));
        Assert.Equal(BenchCatalog.All.Select(t => t.Id), run.Results.Select(r => r.Test));
        Assert.DoesNotContain(run.Results, r => r.Verdict == BenchVerdict.Error);
        Assert.Empty(batch.Skipped);
        Assert.Equal(1, host.Said.Count(s => s == BenchText.MissingScore(run)));
        Assert.Equal(host.Levels.First(l => l is not null), host.Levels.Last(l => l is not null));
        string third = BenchText.Label(3, BenchCatalog.All.Count, BenchCatalog.All[2]);
        Assert.Equal(2, host.Labels.Count(l => l.EndsWith(third, StringComparison.Ordinal)));   // the numbers still the whole list's
    }

    /// <summary>Lost twice on one test: that test is what does it. Its error is the result, and the run goes on after it.</summary>
    [Fact]
    public async Task ATestThatTakesTheServerDownTwice_IsAnError_AndTheRestRuns()
    {
        MineThatGoesAway([7, 9]);   // 8 is the short question after the connect

        var (batch, _) = await RunAsync();

        var run = Assert.Single(batch.Runs);
        Assert.True(BenchMissing.IsFull(run));
        Assert.Equal([2], run.Results.Select((r, i) => (r, i)).Where(p => p.r.Verdict == BenchVerdict.Error).Select(p => p.i));
        Assert.Empty(batch.Skipped);
    }

    /// <summary>
    /// Eight reconnects in a row, no more (2026-12-30, the last-15 review's #36; four in all before): a server that dies on each test ends the run after four
    /// of them, twice each.
    /// </summary>
    [Fact]
    public async Task AServerThatKeepsGoing_EndsTheRunAfterEightReconnectsInARow()
    {
        MineThatGoesAway([.. Enumerable.Range(0, 100).Select(i => 5 + (2 * i))]);   // the tests; the short questions between are answered

        var (batch, _) = await RunAsync();

        var run = Assert.Single(batch.Runs);
        Assert.True(run.Cancelled);
        Assert.Equal(4, run.Results.Count);
        Assert.Equal([BenchText.MissingGone("mine", "Mine")], batch.Skipped);
        Assert.Equal(5 + 9 + 8, _chat.Requests.Count);
    }

    /// <summary>A model that can't answer the short question after a reconnect ends the run at once (2026-12-30).</summary>
    [Fact]
    public async Task AModelThatCantAnswerAfterAReconnect_EndsTheRun()
    {
        MineThatGoesAway([.. Enumerable.Range(7, 200)]);

        var (batch, _) = await RunAsync();

        Assert.True(Assert.Single(batch.Runs).Cancelled);
        Assert.Equal([BenchText.MissingGone("mine", "Mine")], batch.Skipped);
        Assert.Equal(7 + 2, _chat.Requests.Count);
    }

    // Mine, up at all times, whose model fails the tests at these places (from 0) every time, and with them the question that follows each.
    private void MineWhoseModelCrashesOn(params int[] places)
    {
        MineToMeasure();
        string[] ids = [.. BenchCatalog.All.Select(t => t.Id)];
        int graded = 0, crashes = 0;
        bool down = false;
        _chat.Answer = (at, _) =>
        {
            bool asks = _chat.Requests[at].Text == LlmSession.ReplyQuestion;
            if (at < 5)
            {
                return [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];
            }

            if (asks)
            {
                bool dead = down;
                down = false;   // the reconnect loads it again
                return dead ? throw new HttpRequestException("the model crashed") : [FakeChatClient.Text("OK")];
            }

            if (places.Contains(graded))
            {
                (down, graded) = (true, graded + (++crashes % 2 == 0 ? 1 : 0));   // twice, and the run goes on after it
                throw new HttpRequestException("the model crashed");
            }

            graded++;
            return [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];
        };
        Assert.True(ids.Length > places.Max());
    }

    /// <summary>
    /// A model that dies while its server goes on listing it is a lost one (2026-12-30, the last-15 review's #1): its error went into a run that counted as
    /// full, and nothing connected again. Single bad tests far apart never add up to an end (#36).
    /// </summary>
    [Fact]
    public async Task AModelThatDiesUnderALivingServer_IsConnectedToAgain_AndSingleBadTestsDontAddUp()
    {
        MineWhoseModelCrashesOn(1, 3, 5, 7);

        var (batch, host) = await RunAsync();

        var run = Assert.Single(batch.Runs);
        Assert.True(BenchMissing.IsFull(run));
        Assert.Equal([1, 3, 5, 7], run.Results.Select((r, i) => (r, i)).Where(p => p.r.Verdict == BenchVerdict.Error).Select(p => p.i));
        Assert.Equal(8, host.Steps.Count(s => s == BenchText.MissingAgain("Mine")));
        Assert.Empty(batch.Skipped);
    }

    /// <summary>One request the server refuses is that test's own error: the model still answers, so nothing is connected again.</summary>
    [Fact]
    public async Task ARefusedTest_IsItsError_AndNothingIsConnectedAgain()
    {
        MineToMeasure();
        _chat.Answer = (at, _) => at == 7 ? throw new NeonSidekick.Llm.Hosted.HostedApiException("x", 400, null, "no") : [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];

        var (batch, host) = await RunAsync();

        Assert.Equal(1, Assert.Single(batch.Runs).Results.Count(r => r.Verdict == BenchVerdict.Error));
        Assert.DoesNotContain(BenchText.MissingAgain("Mine"), host.Steps);
        Assert.Single(_chat.Requests, r => r.Text == LlmSession.ReplyQuestion);
    }

    /// <summary>The short question has a limit of its own: a model that hangs on it doesn't answer.</summary>
    [Fact]
    public async Task TheShortQuestion_EndsAfterTwoMinutes()
    {
        MineToMeasure();
        _settings.LlmUrl = "http://127.0.0.1:8000/v1";
        await _session.ConnectAsync(_settings, null, CancellationToken.None);
        _chat.Before = (_, token) => Task.Delay(Timeout.Infinite, token);
        var asked = _session.RepliesAsync(CancellationToken.None);
        _time.Advance(LlmSession.ReplyLimit - TimeSpan.FromSeconds(1));
        Assert.False(asked.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.False(await asked);
    }

    /// <summary>LM Studio lists a model the user ejected mid-run, but not its instance: nothing is asked of it, or it would load again (2026-12-30, #39).</summary>
    [Fact]
    public async Task LmStudio_AModelEjectedMidRun_IsAskedNothing()
    {
        bool loaded = false;
        StudioThatLoads(() => loaded, on => loaded = on);
        _chat.Answer = (at, _) =>
        {
            if (at < 3)
            {
                return [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];
            }

            loaded = false;
            throw new NeonSidekick.Llm.Hosted.HostedApiException("x", 404, null, "no such model");
        };

        var (batch, _) = await RunAsync();

        Assert.Equal([BenchText.MissingGone("qwen/q", "LMS")], batch.Skipped);
        Assert.True(Assert.Single(batch.Runs).Cancelled);
        Assert.Equal(4, _chat.Requests.Count);
        Assert.DoesNotContain(_chat.Requests, r => r.Text == LlmSession.ReplyQuestion);
    }

    // An LM Studio with qwen/q, one level, that loads as q:1 (or what a test makes of it) and lists what is loaded.
    private void StudioThatLoads(Func<bool> loaded, Action<bool> set, Func<HttpResponseMessage?>? load = null, Func<HttpResponseMessage?>? unload = null)
    {
        _http.Map(Lms + "v1/models", (_, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, loaded() ? "{\"data\":[{\"id\":\"q:1\",\"owned_by\":\"organization_owner\"}]}" : "{\"data\":[]}")))
            .Map(Lms + "api/v1/models/load", (_, _) => { if (load?.Invoke() is { } other) { return Task.FromResult(other); } set(true); return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"instance_id\":\"q:1\"}")); })
            .Map(Lms + "api/v1/models/unload", (_, _) => { if (unload?.Invoke() is { } other) { return Task.FromResult(other); } set(false); return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}")); })
            .Map(Lms + "api/v1/models", (_, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"models\":[{\"type\":\"llm\",\"key\":\"qwen/q\",\"loaded_instances\":[" + (loaded() ? "{\"id\":\"q:1\"}" : "") + "],\"capabilities\":{\"reasoning\":{\"allowed_options\":[\"on\"]}}}]}")));
        SavedServer(Lms + "v1", "LMS");
    }

    /// <summary>A load LM Studio refused owes nothing (2026-12-30, the last-15 review's #4): the user's own load of that model later was unloaded.</summary>
    [Fact]
    public async Task LmStudio_ARefusedLoad_LeavesTheUsersOwnLoadLaterAlone()
    {
        bool loaded = false;
        int unloads = 0;
        StudioThatLoads(() => loaded, on => loaded = on, load: () => { loaded = true; return StubHttpMessageHandler.Json(HttpStatusCode.InternalServerError, ""); }, unload: () => { unloads++; return null; });

        var (batch, _) = await RunAsync();

        Assert.StartsWith("qwen/q didn't load", Assert.Single(batch.Skipped), StringComparison.Ordinal);
        Assert.Equal(0, unloads);
        Assert.True(loaded);
    }

    /// <summary>An unload that failed is tried again by its own id (2026-12-30, the last-15 review's #37), and one that never works is named at the end.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(99)]
    public async Task LmStudio_AFailedUnload_IsTriedAgain_AndNamedWhenItStays(int failures)
    {
        bool loaded = false;
        int unloads = 0;
        StudioThatLoads(() => loaded, on => loaded = on, unload: () => ++unloads <= failures ? StubHttpMessageHandler.Json(HttpStatusCode.InternalServerError, "") : null);

        var (batch, host) = await RunAsync();

        Assert.Empty(batch.Skipped);
        Assert.Equal(2, unloads);
        Assert.Equal(failures > 1, loaded);
        Assert.Equal(failures > 1, host.Said.Contains("error: " + BenchText.MissingStillLoaded("LMS", "q:1")));
    }

    /// <summary>LM Studio back without the model    /// <summary>LM Studio back without the model: every later test would be an error, so the run ends.</summary>
    [Fact]
    public async Task LmStudioBackWithoutTheModel_EndsTheRun()
    {
        bool loaded = false;
        int refuse = 0;
        _http.Map(Lms + "v1/models", (_, _) => refuse-- > 0 ? throw new HttpRequestException("refused") : Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, loaded ? "{\"data\":[{\"id\":\"q:1\",\"owned_by\":\"organization_owner\"}]}" : "{\"data\":[]}")))
            .Map(Lms + "api/v1/models/load", (_, _) => { loaded = true; return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"instance_id\":\"q:1\"}")); })
            .Map(Lms + "api/v1/models/unload", (_, _) => { loaded = false; return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}")); })
            .Map(Lms + "api/v1/models", (_, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"models\":[{\"type\":\"llm\",\"key\":\"qwen/q\",\"loaded_instances\":[" + (loaded ? "{\"id\":\"q:1\"}" : "") + "],\"capabilities\":{\"reasoning\":{\"allowed_options\":[\"off\",\"on\"]}}}]}")));
        SavedServer(Lms + "v1", "LMS");
        _chat.Answer = (at, _) =>
        {
            if (at < 3)
            {
                return [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];
            }

            (loaded, refuse) = (false, 1);
            throw new HttpRequestException("connection refused");
        };

        var (batch, _) = await RunAsync();

        Assert.Equal(3, Assert.Single(batch.Runs).Results.Count);
        Assert.Equal([BenchText.MissingGone("qwen/q", "LMS")], batch.Skipped);
        Assert.Equal(4, _chat.Requests.Count);
    }

    /// <summary>
    /// A load that was sent and never answered well (2026-12-30, the review's #20): the model may be on the GPU all the same. It is looked for at once,
    /// before the next model and at the end, and unloaded where it turns up.
    /// </summary>
    [Theory]
    [InlineData(0)]   // there at once
    [InlineData(1)]   // there by the end alone
    public async Task LmStudio_ALoadThatFailed_ButLoadedAllTheSame_IsUnloaded(int late)
    {
        bool sent = false;
        int looks = 0, unloads = 0;
        _http.Map(Lms + "v1/models", HttpStatusCode.OK, "{\"data\":[]}")
            .Map(Lms + "api/v1/models/load", (_, _) => { sent = true; return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.GatewayTimeout, "")); })
            .Map(Lms + "api/v1/models/unload", (_, _) => { unloads++; return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}")); })
            .Map(Lms + "api/v1/models", (_, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"models\":[{\"type\":\"llm\",\"key\":\"qwen/q\",\"loaded_instances\":[" + (sent && unloads == 0 && looks++ >= late ? "{\"id\":\"q:1\"}" : "") + "]}]}")));
        SavedServer(Lms + "v1", "LMS");

        var (batch, _) = await RunAsync();

        Assert.StartsWith("qwen/q didn't load", Assert.Single(batch.Skipped), StringComparison.Ordinal);
        Assert.Equal(1, unloads);
        Assert.Equal(["{\"instance_id\":\"q:1\"}"], _http.Requests.Where(r => r.Uri.AbsolutePath.EndsWith("/unload", StringComparison.Ordinal)).Select(r => r.Body));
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

    /// <summary>The batch's table has the run's level (2027-01-01): Gemma's medium is on, and a run at the server's default says so, not none.</summary>
    [Fact]
    public void MissingSummary_HasTheLevelAsTheModelHasIt()
    {
        var on = Full("gemma", "medium");
        var byDefault = Full("gemma", BenchText.ReasoningDefault);
        (on.Levels, byDefault.Levels) = ([.. ReasoningChoices.OnOff.ByLevel], [.. ReasoningChoices.OnOff.ByLevel]);

        string table = BenchText.MissingSummary([on, byDefault, Full("old", null)], []);

        Assert.Contains("| gemma | on |", table, StringComparison.Ordinal);
        Assert.Contains("| gemma | default |", table, StringComparison.Ordinal);
        Assert.Contains("| old | " + BenchText.NoFigure + " |", table, StringComparison.Ordinal);
    }
}

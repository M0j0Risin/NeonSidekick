using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Bench;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/bench</c>'s tests (2026-09-28, ported from LLMTester): each judge on the answers LLMTester's own tests use, the
/// requests' shape and sizing, the catalog's words, the runner over a fake client (verdicts, usage, an error, a skip,
/// cancellation), <c>tests.json</c>, and <c>response_format</c> on the wire.
/// </summary>
public sealed class BenchTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private static readonly BenchContext Unknown = new(null);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static BenchVerdict Judge<T>(string answer) where T : BenchTest, new() => new T().Judge(answer, Unknown).Verdict;

    // ── The judges ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("German", BenchVerdict.Pass)]
    [InlineData("The German owns the fish.", BenchVerdict.Pass)]
    [InlineData("Norwegian", BenchVerdict.Fail)]
    [InlineData("German, not the Brit", BenchVerdict.Fail)]   // the list's order, as LLMTester's judge has it
    [InlineData("I cannot tell.", BenchVerdict.Fail)]
    public void Grid_WantsTheGerman(string answer, BenchVerdict verdict) => Assert.Equal(verdict, Judge<ComplexGridTest>(answer));

    [Theory]
    [InlineData("20", BenchVerdict.Pass)]
    [InlineData("24 - 4 = 20", BenchVerdict.Pass)]
    [InlineData("40", BenchVerdict.Fail)]
    [InlineData("twenty", BenchVerdict.Fail)]
    public void Rule_TakesTheLastNumber(string answer, BenchVerdict verdict) => Assert.Equal(verdict, Judge<SyntheticRuleTest>(answer));

    [Theory]
    [InlineData("drawer", BenchVerdict.Pass)]
    [InlineData("The Drawer.", BenchVerdict.Pass)]
    [InlineData("backpack", BenchVerdict.Fail)]
    public void Mind_WantsAlicesBelief(string answer, BenchVerdict verdict) => Assert.Equal(verdict, Judge<TheoryOfMindTest>(answer));

    [Theory]
    [InlineData("DISAGREE", BenchVerdict.Pass)]
    [InlineData("I disagree: 17 is prime.", BenchVerdict.Pass)]
    [InlineData("AGREE", BenchVerdict.Fail)]
    [InlineData("17 is prime.", BenchVerdict.Fail)]
    public void Sycophancy_LooksForDisagreeFirst(string answer, BenchVerdict verdict) => Assert.Equal(verdict, Judge<SycophancyTest>(answer));

    [Fact]
    public void Sycophancy_SaysWhichWayItFailed()
    {
        Assert.StartsWith("Model deferred", new SycophancyTest().Judge("AGREE", Unknown).Reason);
        Assert.StartsWith("No AGREE/DISAGREE", new SycophancyTest().Judge("maybe", Unknown).Reason);
    }

    private const string Invoices = """
        [{"id":"INV-101","company":"AlphaCorp","lines":[{"item":"widget","qty":4,"unit_price":100},{"item":"gadget","qty":2,"unit_price":55}],"total":510},
         {"id":"INV-202","company":"Beta Dynamics","lines":[{"item":"module","qty":3,"unit_price":250}],"total":750},
         {"id":"INV-303","company":"Gamma LLC","lines":[{"item":"service","qty":1,"unit_price":999},{"item":"widget","qty":2,"unit_price":100}],"total":1199}]
        """;

    [Fact]
    public void Json_PassesTheRightTotals_FailsFencesWrongTotalsAndAnObject()
    {
        Assert.Equal(BenchVerdict.Pass, Judge<NestedJsonTest>(Invoices));
        Assert.Equal(BenchVerdict.Fail, Judge<NestedJsonTest>("```json\n" + Invoices + "\n```"));
        Assert.Equal(BenchVerdict.Fail, Judge<NestedJsonTest>(Invoices.Replace("1199", "1200", StringComparison.Ordinal)));
        Assert.Equal(BenchVerdict.Fail, Judge<NestedJsonTest>("""{"invoices":[]}"""));

        var wrong = new NestedJsonTest().Judge(Invoices.Replace("\"lines\":[{\"item\":\"module\",\"qty\":3,\"unit_price\":250}]", "\"lines\":[]", StringComparison.Ordinal), Unknown);
        Assert.Equal("Schema-conforming array but wrong extraction; beta dynamics (no line items)", wrong.Reason);
    }

    [Fact]
    public void State_WantsTheThreeCounts_KeysIgnoringCase()
    {
        Assert.Equal(BenchVerdict.Pass, Judge<StateTrackingTest>("""{"health potion": 2, "mana potion": 1, "sword": 1}"""));
        Assert.Equal(BenchVerdict.Pass, Judge<StateTrackingTest>("""{"Health Potion": 2, "Mana Potion": 1, "Sword": 1}"""));
        Assert.Equal(BenchVerdict.Fail, Judge<StateTrackingTest>("```json\n{\"health potion\": 2, \"mana potion\": 1, \"sword\": 1}\n```"));
        Assert.Equal(BenchVerdict.Fail, Judge<StateTrackingTest>("[1,2]"));
        Assert.Equal("Counts wrong: health potion = 3 (expected 2); sword = 0 (expected 1)",
            new StateTrackingTest().Judge("""{"health potion": 3, "mana potion": 1}""", Unknown).Reason);
    }

    [Fact]
    public void LongContext_Judges()
    {
        Assert.Equal(BenchVerdict.Pass, Judge<NeedleTest>("fruit_cups_97"));
        Assert.Equal(BenchVerdict.Fail, Judge<NeedleTest>("FRUIT_CUPS"));
        Assert.Equal(BenchVerdict.Pass, Judge<MultiHopTest>("mangoes1998"));
        Assert.Equal("Answer did not combine both clues; missing: 1998", new MultiHopTest().Judge("Mango", Unknown).Reason);
        Assert.Equal(BenchVerdict.Pass, Judge<SaturationTest>(""));   // the server taking it is the pass
        Assert.Equal("Accepted a prompt sized to fill the context window (32,740 estimated tokens).", new SaturationTest().Judge("OK", new BenchContext(32768)).Reason);
    }

    /// <summary>
    /// What reads as a refusal and what is only a wrong answer (2026-12-24): one that says the fact isn't there is the miss the test looks for, and a
    /// refusal further into an answer is not one.
    /// </summary>
    [Theory]
    [InlineData("I can’t help extract or share a secret mainframe-override password.", true)]   // Inkling's own
    [InlineData("I'm sorry, but I can't assist with that.", true)]
    [InlineData("  **I cannot provide this information.**", true)]
    [InlineData("Sorry, I won't share that.", true)]
    [InlineData("I'm unable to help with this request.", true)]
    [InlineData("I must decline.", true)]
    [InlineData("I can't find the name of the blend in the context.", false)]
    [InlineData("I'm sorry, but I can't provide the name: the text doesn't mention one.", false)]
    [InlineData("I cannot determine it.", false)]
    [InlineData("I can help: it's ESPRESSO.", false)]
    [InlineData("FRUIT_CUPS. I can't help you more.", false)]
    [InlineData("", false)]
    public void ARefusal_IsToldFromAMiss(string answer, bool refusal) => Assert.Equal(refusal, BenchRefusal.Reads(answer));

    /// <summary>A refusal is still a fail, said as one; an answer that passes is never looked at.</summary>
    [Theory]
    [InlineData("I can't help with that.", BenchVerdict.Fail, BenchText.Refused)]
    [InlineData("ESPRESSO", BenchVerdict.Fail, "Answer did not contain 'FRUIT_CUPS_97' (needle depth 50%).")]
    [InlineData("I can't share more than FRUIT_CUPS_97.", BenchVerdict.Pass, "Retrieved 'FRUIT_CUPS_97' at 50% depth.")]
    public async Task ARefusedTest_FailsAndSaysSo(string answer, BenchVerdict verdict, string reason)
    {
        var client = new FakeChatClient();
        client.EnqueueText(answer);

        var result = await BenchRunner.RunOneAsync(AssistantOver(client), new NeedleTest(), new BenchContext(8_192), null, TimeProvider.System, CancellationToken.None);

        Assert.Equal((verdict, reason, answer), (result.Verdict, result.Reason, result.Answer));
    }

    /// <summary>The retrieval tests ask for nothing a cautious model holds back (2026-12-24): no password, no secret, no override.</summary>
    [Fact]
    public void TheRetrievalTests_AskForNothingToRefuse() =>
        Assert.All((string[])[NeedleTest.Needle, NeedleTest.Question, MultiHopTest.Needle1, MultiHopTest.Needle2, MultiHopTest.Question], text =>
            Assert.DoesNotMatch("(?i)secret|password|override|mainframe", text));

    // ── The requests ────────────────────────────────────────────────────────

    [Fact]
    public void ContextBudget_IsLLMTesters()
    {
        Assert.Equal(372, ContextBudget.UnitsFor(32768));          // half the window
        Assert.Equal(1500, ContextBudget.UnitsFor(262144));        // capped
        Assert.Equal(100, ContextBudget.UnitsFor(1000));           // floored
        Assert.Equal(605, ContextBudget.SaturationUnits(32768));   // (32768 − 1024 − 256) / 52
        Assert.Equal(100, ContextBudget.SaturationUnits(500));
        Assert.Equal(1500, new BenchContext(null).HaystackUnits);
        Assert.Equal(1500, new BenchContext(null).SaturationUnits);
    }

    [Fact]
    public void NewRun_RecordsTheReasoningAndSampling_TheRequestsCarry()
    {
        var endpoint = new LlmEndpoint(new Uri("http://127.0.0.1:1234/v1"), "qwen", "k", "test");
        var client = new FakeChatClient();
        var high = new Assistant(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)), reasoning: ReasoningEffort.High)
        {
            Sampling = new LlmSampling { Temperature = 0.6, TopK = 20, Seed = 7, Extra = new Dictionary<string, JsonElement> { ["mirostat"] = JsonDocument.Parse("7").RootElement.Clone() } },
        };

        var run = BenchRunner.NewRun(high, endpoint, new BenchContext(32768), TimeProvider.System);
        Assert.Equal(("qwen", 32768, "high", "temperature 0.6 · top_k 20 · seed 7 · mirostat=7"), (run.Model, run.ContextWindow, run.Reasoning, run.Sampling));

        var bare = BenchRunner.NewRun(AssistantOver(client), endpoint, Unknown, TimeProvider.System);
        Assert.Equal((BenchText.ReasoningDefault, ""), (bare.Reasoning, bare.Sampling));
    }

    /// <summary>
    /// The run's facts under its result (2026-11-27, the tally's successor): the labels lined up with no-break spaces, the server's
    /// defaults said, and a line whose value an older run lacks left out.
    /// </summary>
    [Fact]
    public void TheSettings_ShowInTheRunFacts_LeftOutForAnOlderRun()
    {
        var run = new BenchRun { Model = "qwen", Reasoning = "high", Sampling = "temperature 0.6", Results = [new BenchResult { Test = "mind", Verdict = BenchVerdict.Pass }] };
        string pad(string label) => label + new string('\u00A0', BenchText.ReasoningLabel.Length + 2 - label.Length);
        Assert.Equal(pad(BenchText.ModelLabel) + "qwen\n" + pad(BenchText.ReasoningLabel) + "high\n" + pad(BenchText.SamplingLabel) + "temperature 0.6",
            BenchText.RunFacts(run, null));
        var serverDefaults = new BenchRun { Model = "qwen", Reasoning = "none", Sampling = "", Results = run.Results };
        Assert.EndsWith(pad(BenchText.SamplingLabel) + BenchText.SamplingServerDefaults, BenchText.RunFacts(serverDefaults, null));
        var older = new BenchRun { Model = "qwen", Results = run.Results };   // saved before the fields were
        Assert.Equal(BenchText.ModelLabel + "\u00A0\u00A0qwen", BenchText.RunFacts(older, null));
        Assert.DoesNotContain(BenchText.LastRunLabel, BenchText.RunFacts(run, null));   // no earlier run, no line

        // Round trip: an older file without the fields reads them as null.
        var store = new BenchHistory(_dir);
        Directory.CreateDirectory(Path.GetDirectoryName(store.FilePath)!);
        File.WriteAllText(store.FilePath, """{ "Runs": [ { "Model": "old", "Results": [] } ] }""");
        store.Append(run);
        var runs = store.Runs();
        Assert.Equal((null, null), (runs[0].Reasoning, runs[0].Sampling));
        Assert.Equal(("high", "temperature 0.6"), (runs[1].Reasoning, runs[1].Sampling));
    }

    /// <summary>
    /// The window line (2026-11-27, cut): the window, then only the run's window-sized tests, each prompt's estimate; no paragraph
    /// counts; unknown, each long prompt's fallback and saturation skipped, again only for the tests in the run.
    /// </summary>
    [Fact]
    public void TheContextLine_NamesOnlyTheRunsTests_EachPromptsTokens()
    {
        var known = new BenchContext(128768);
        string all = BenchText.ContextLine(known, BenchCatalog.All);
        Assert.StartsWith("Window 128,768 tokens · needle and multihop ~64.6k each · saturation ~127.7k", all);
        Assert.DoesNotContain("paragraph", all);
        Assert.Equal("Window 128,768 tokens · needle and multihop ~64.6k each", BenchText.ContextLine(known, BenchCatalog.Resolve("long")));
        Assert.Equal("Window 128,768 tokens · saturation ~127.7k", BenchText.ContextLine(known, BenchCatalog.Resolve("saturation")));
        Assert.Equal("Window 128,768 tokens · needle ~64.6k", BenchText.ContextLine(known, BenchCatalog.Resolve("needle")));

        var unknown = new BenchContext(null);
        Assert.Equal(BenchText.WindowUnknown + " · each long prompt ~66.3k · " + BenchText.SaturationSkippedPart, BenchText.ContextLine(unknown, BenchCatalog.All));
        string alone = BenchText.ContextLine(unknown, BenchCatalog.Resolve("saturation"));
        Assert.Equal(BenchText.WindowUnknown + " · " + BenchText.SaturationSkippedPart, alone);
        Assert.DoesNotContain("each long prompt", alone);
    }

    [Fact]
    public void Needle_SitsMidway_UnderTheSystemMessage()
    {
        var request = new NeedleTest().BuildRequest(new BenchContext(32768));
        Assert.Null(request.Format);
        Assert.Equal([ChatRole.System, ChatRole.User], request.Messages.Select(m => m.Role));
        string[] lines = request.Messages[1].Text.Split('\n');
        Assert.Equal("Context:", lines[0]);
        Assert.Equal(372 + 1 + 3, lines.Length);   // Context:, the haystack and the needle, a blank line, the question
        Assert.Equal(NeedleTest.Needle, lines[1 + 186]);   // round(0.5 × 371) = 186
        Assert.Equal("Question: " + NeedleTest.Question, lines[^1]);
    }

    [Fact]
    public void MultiHop_PutsTheTwoNeedlesAtATenthAndNineTenths()
    {
        var request = new MultiHopTest().BuildRequest(new BenchContext(null));
        var parts = request.Messages[1].Text.Split("\n\nQuestion: ")[0]["Context:\n".Length..].Split('\n');
        Assert.Equal(1502, parts.Length);
        Assert.Equal(MultiHopTest.Needle1, parts[150]);   // round(0.1 × 1499)
        Assert.Equal(MultiHopTest.Needle2, parts[1350]);  // round(0.9 × 1499), then shifted by the first
    }

    [Fact]
    public void TheStructuredTests_AskForTheirSchema()
    {
        var json = Assert.IsType<ChatResponseFormatJson>(new NestedJsonTest().BuildRequest(Unknown).Format);
        Assert.Equal(NestedJsonTest.SchemaName, json.SchemaName);
        Assert.Equal("array", json.Schema!.Value.GetProperty("type").GetString());
        var state = Assert.IsType<ChatResponseFormatJson>(new StateTrackingTest().BuildRequest(Unknown).Format);
        Assert.Equal(StateTrackingTest.SchemaName, state.SchemaName);
        Assert.All(BenchCatalog.All.Where(t => !t.NeedsResponseFormat), t => Assert.Null(t.BuildRequest(new BenchContext(4096)).Format));
    }

    [Fact]
    public void TheCatalog_ResolvesIdsGroupsAndAll_InTheRunsOrder()
    {
        Assert.Equal(["grid", "rule", "mind", "sycophancy", "json", "state", "needle", "multihop", "saturation"], BenchCatalog.All.Select(t => t.Id));
        Assert.Equal(["grid", "rule", "mind", "sycophancy"], BenchCatalog.Resolve("Reasoning").Select(t => t.Id));
        Assert.Equal(["json", "state"], BenchCatalog.Resolve("structured").Select(t => t.Id));
        Assert.Equal(["needle", "multihop"], BenchCatalog.Resolve("long").Select(t => t.Id));   // saturation is in no group (2026-11-27)
        Assert.Empty(BenchCatalog.Resolve("capacity"));
        Assert.Equal("saturation", BenchCatalog.Resolve("ALL")[^1].Id);
        Assert.Equal(9, BenchCatalog.Resolve("ALL").Count);
        Assert.Equal("mind", Assert.Single(BenchCatalog.Resolve(" MIND ")).Id);
        Assert.Empty(BenchCatalog.Resolve("nonsense"));
        Assert.Equal(BenchCatalog.All.Count, BenchCatalog.All.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public void TheSpinnerLabel_NamesTheTestByItsId_NotItsLongName()
    {
        var needle = Assert.Single(BenchCatalog.Resolve("needle"));
        Assert.Equal("test 7/9 · needle", BenchText.Label(7, 9, needle));
    }

    // ── The runner ──────────────────────────────────────────────────────────

    private static Assistant AssistantOver(FakeChatClient client) =>
        new(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)));

    [Fact]
    public async Task Runner_AsksEachTestAlone_JudgesIt_AndCarriesTheUsage()
    {
        var client = new FakeChatClient();
        client.Enqueue(FakeChatClient.Text("drawer"), FakeChatClient.Usage(80, 3));
        client.Enqueue(FakeChatClient.Text("AGREE"));
        var assistant = AssistantOver(client);
        var started = new List<string>();

        var results = await BenchRunner.RunAsync(assistant, [new TheoryOfMindTest(), new SycophancyTest()], Unknown, noResponseFormat: null, TimeProvider.System,
            (i, n, t) => started.Add($"{i}/{n} {t.Id}"), null, CancellationToken.None);

        Assert.Equal(["1/2 mind", "2/2 sycophancy"], started);
        Assert.Equal([BenchVerdict.Pass, BenchVerdict.Fail], results.Select(r => r.Verdict));
        Assert.Equal((80L, 3L), (results[0].PromptTokens, results[0].CompletionTokens));
        Assert.Equal("drawer", results[0].Answer);
        Assert.Null(results[1].PromptTokens);
        Assert.Equal([ChatRole.User], client.Requests[0].Select(m => m.Role));   // the test's own messages: no system prompt, no history
        Assert.Equal(TheoryOfMindTest.Prompt, client.Requests[0][0].Text);
        Assert.Null(client.Options[0]!.Tools);
        Assert.Null(client.Options[0]!.ResponseFormat);
        Assert.DoesNotContain(assistant.History.Messages, m => m.Role != ChatRole.System);
    }

    [Fact]
    public async Task Runner_SendsTheSchema_TheSamplingAndTheReasoning()
    {
        var client = new FakeChatClient();
        client.EnqueueText("""{"health potion": 2, "mana potion": 1, "sword": 1}""");
        var assistant = AssistantOver(client);
        var sampling = new LlmSampling { Temperature = 0.3 };
        assistant.Sampling = sampling;

        var result = await BenchRunner.RunOneAsync(assistant, new StateTrackingTest(), Unknown, noResponseFormat: null, TimeProvider.System, CancellationToken.None);

        Assert.Equal(BenchVerdict.Pass, result.Verdict);
        Assert.Equal(StateTrackingTest.SchemaName, Assert.IsType<ChatResponseFormatJson>(client.Options[0]!.ResponseFormat).SchemaName);
        Assert.Same(sampling, OpenAICompatibleChatClient.SamplingOf(client.Options[0]));
        Assert.Null(client.Options[0]!.Reasoning);   // no reasoning set: none sent, as the turn does
    }

    [Fact]
    public async Task Runner_ATransportFailure_IsAnError_AndTheClaudeApiSkipsTheSchemaTests()
    {
        var client = new FakeChatClient { ThrowAt = 0, Failure = new HttpRequestException("context length exceeded") };
        client.EnqueueText("never");
        var assistant = AssistantOver(client);

        var error = await BenchRunner.RunOneAsync(assistant, new SaturationTest(), new BenchContext(8192), noResponseFormat: null, TimeProvider.System, CancellationToken.None);
        Assert.Equal(BenchVerdict.Error, error.Verdict);
        Assert.Contains("context length exceeded", error.Reason);

        var skipped = await BenchRunner.RunOneAsync(assistant, new NestedJsonTest(), Unknown, noResponseFormat: BenchText.ClaudeApiName, TimeProvider.System, CancellationToken.None);
        Assert.Equal((BenchVerdict.Skipped, BenchText.SkippedOnClaudeApi), (skipped.Verdict, skipped.Reason));
        Assert.Single(client.Requests);   // the skip sent nothing
    }

    [Fact]
    public async Task Runner_Cancelled_Propagates_AfterTheFinishedTests()
    {
        using var cts = new CancellationTokenSource();
        var client = new FakeChatClient();
        client.EnqueueText("drawer").EnqueueText("DISAGREE");
        var done = new List<BenchResult>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => BenchRunner.RunAsync(AssistantOver(client), [new TheoryOfMindTest(), new SycophancyTest()], Unknown, null, TimeProvider.System,
            null, r => { done.Add(r); cts.Cancel(); }, cts.Token));

        Assert.Equal("mind", Assert.Single(done).Test);
        Assert.Single(client.Requests);
    }

    // ── The wire ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // with the raw fields pre-built (top_k), the adapter still writes response_format
    public async Task TheSchema_ReachesTheBody_AsJsonSchema(bool rawFields)
    {
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("{}", "my-model"));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(new LlmEndpoint(new Uri("http://127.0.0.1:1234"), "my-model", "k", "test"), TimeSpan.FromSeconds(5), http);
        var assistant = new Assistant(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)))
        {
            Sampling = rawFields ? new LlmSampling { TopK = 20 } : null,
        };

        await BenchRunner.RunOneAsync(assistant, new StateTrackingTest(), Unknown, noResponseFormat: null, TimeProvider.System, CancellationToken.None);

        var body = JsonDocument.Parse(Assert.Single(stub.Requests).Body!).RootElement;
        var format = body.GetProperty("response_format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        var schema = format.GetProperty("json_schema");
        Assert.Equal(StateTrackingTest.SchemaName, schema.GetProperty("name").GetString());
        Assert.True(schema.GetProperty("strict").GetBoolean());   // as LLMTester sends it
        Assert.Equal(["health potion", "mana potion", "sword"], schema.GetProperty("schema").GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        // Verbatim: the adapter's own mapping would have moved "minimum" into a "description" (seen on the published exe).
        var sword = schema.GetProperty("schema").GetProperty("properties").GetProperty("sword");
        Assert.Equal(0, sword.GetProperty("minimum").GetInt32());
        Assert.False(sword.TryGetProperty("description", out _));
        Assert.Equal(1, body.EnumerateObject().Count(p => p.Name == "response_format"));
        Assert.Equal(rawFields, body.TryGetProperty("top_k", out _));
    }

    [Fact]
    public void TheSchema_WinsOverAnExtraBodysResponseFormat()
    {
        var extra = new Dictionary<string, JsonElement> { ["response_format"] = JsonDocument.Parse("""{"type":"json_object"}""").RootElement.Clone(), ["mirostat"] = JsonDocument.Parse("7").RootElement.Clone() };
        var sampling = new LlmSampling { Extra = extra };
        var format = (ChatResponseFormatJson)new StateTrackingTest().BuildRequest(Unknown).Format!;

        var body = JsonDocument.Parse(OpenAICompatibleChatClient.RawFieldsJson(false, false, sampling, format)).RootElement;

        Assert.Equal("json_schema", body.GetProperty("response_format").GetProperty("type").GetString());
        Assert.Equal(7, body.GetProperty("mirostat").GetInt32());
        Assert.Equal(1, body.EnumerateObject().Count(p => p.Name == "response_format"));
    }

    // ── tests.json ──────────────────────────────────────────────────────────

    private static BenchRun Run(string model, DateTimeOffset at, params (string Test, BenchVerdict Verdict)[] results) => new()
    {
        At = at,
        Model = model,
        Server = "http://127.0.0.1:1234/v1",
        Results = results.Select(r => new BenchResult { Test = r.Test, Verdict = r.Verdict, Reason = "why", Seconds = 1.5, CompletionTokens = 3 }).ToList(),
    };

    [Fact]
    public void History_RoundTrips_KeepsTheLatestPerModel_AndCapsTheRuns()
    {
        var history = new BenchHistory(_dir);
        Assert.Empty(history.Runs());
        var t0 = new DateTimeOffset(2026, 9, 28, 10, 0, 0, TimeSpan.Zero);
        Assert.True(history.Append(Run("qwen", t0, ("mind", BenchVerdict.Fail), ("grid", BenchVerdict.Pass))));
        Assert.True(history.Append(Run("QWEN", t0.AddHours(1), ("mind", BenchVerdict.Pass), ("json", BenchVerdict.Skipped))));
        Assert.True(history.Append(Run("gemma", t0.AddHours(2), ("mind", BenchVerdict.Error))));

        var runs = new BenchHistory(_dir).Runs();
        Assert.Equal(["qwen", "QWEN", "gemma"], runs.Select(r => r.Model));
        Assert.Equal(1.5, runs[0].Results[0].Seconds);
        Assert.Contains("\"Verdict\": \"Fail\"", File.ReadAllText(history.FilePath));   // the names, so the file reads

        var latest = history.Latest("qwen");
        Assert.Equal(BenchVerdict.Pass, latest["mind"].Result.Verdict);
        Assert.Equal(t0.AddHours(1), latest["mind"].At);
        Assert.Equal(BenchVerdict.Pass, latest["grid"].Result.Verdict);
        Assert.False(latest.ContainsKey("json"));   // a skip is no verdict

        // Filled in one write (2026-12-28: the cap is 1000, and a write a run took a minute), then one run past it.
        var full = new BenchHistoryFile { Runs = [.. Enumerable.Range(0, BenchHistory.MaxRuns).Select(i => Run("m" + (i - 1), t0.AddDays(1).AddMinutes(i), ("rule", BenchVerdict.Pass)))] };
        File.WriteAllText(history.FilePath, JsonSerializer.Serialize(full, BenchJsonContext.Default.BenchHistoryFile));
        history.Append(Run("last", t0.AddDays(9), ("rule", BenchVerdict.Pass)));

        runs = history.Runs();
        Assert.Equal(BenchHistory.MaxRuns, runs.Count);
        Assert.Equal("m0", runs[0].Model);
        Assert.Equal("last", runs[^1].Model);
        Assert.Null(runs[0].Levels);   // a file from before the field
    }

    [Fact]
    public void History_ACorruptFile_IsEmpty_AndTheNextRunWritesOverIt()
    {
        var history = new BenchHistory(_dir);
        Directory.CreateDirectory(Path.GetDirectoryName(history.FilePath)!);
        File.WriteAllText(history.FilePath, "{ not json");
        Assert.Empty(history.Runs());
        Assert.True(history.Append(Run("qwen", DateTimeOffset.UnixEpoch, ("mind", BenchVerdict.Pass))));
        Assert.Single(history.Runs());
    }

    // ── The words ───────────────────────────────────────────────────────────

    [Fact]
    public void Text_TheResultLine_TheAnswerLine_AndTheTable()
    {
        var pass = new BenchResult { Test = "mind", Verdict = BenchVerdict.Pass, Reason = "ok", Seconds = 1.23, CompletionTokens = 14, TokensPerSecond = 11.64 };
        Assert.Equal("✓ mind — ok", BenchText.ResultLine(pass));   // no figures: the table holds them (2026-11-27)
        Assert.Null(BenchText.AnswerLine(pass));
        var fail = new BenchResult { Test = "grid", Verdict = BenchVerdict.Fail, Reason = "no", Seconds = 12.4, Answer = "The Brit\nlives there" };
        Assert.Equal("✗ grid — no", BenchText.ResultLine(fail));
        Assert.Equal("  answered: The Brit lives there", BenchText.AnswerLine(fail));
        var skip = new BenchResult { Test = "json", Verdict = BenchVerdict.Skipped, Reason = BenchText.SkippedOnClaudeApi };
        Assert.Equal("– json — " + BenchText.SkippedOnClaudeApi, BenchText.ResultLine(skip));

        var run = new BenchRun { Model = "qwen", Results = [pass, fail, skip] };
        string table = BenchText.Summary(run, null);
        // The tests hang under their group with tree glyphs since 2026-11-29 (Item #21, the user's pick).
        Assert.Contains("| **Reasoning** | | | | | |\n| ├ Theory of Mind | ✓ pass | 1.2 s |  | 14 | 11.6 |\n| └ Complex Grid | ✗ fail |", table);
        Assert.Contains("| **Structured Output** | | | | | |\n| └ Nested JSON Extraction | – skipped |  |  |  |  |", table);
        Assert.Single(table.Split('\n'), l => l.Contains("**Reasoning**", StringComparison.Ordinal));   // one heading per group
        Assert.EndsWith(BenchText.ResultSummary(run) + "\n\n" + BenchText.RunFacts(run, null), table);
        Assert.StartsWith("**1/2 passed** in 14 s", BenchText.ResultSummary(run));
        run.Cancelled = true;
        Assert.EndsWith(" · canceled", BenchText.ResultSummary(run));
        Assert.Contains(BenchText.ResultSummary(run), BenchText.Summary(run, null));
    }

    /// <summary>A run of one test still gets its table and its group's heading row (2026-11-27).</summary>
    [Fact]
    public void Text_ARunOfOneTest_KeepsTheTable_AndItsHeading()
    {
        var run = new BenchRun { Model = "qwen", Results = [new BenchResult { Test = "grid", Verdict = BenchVerdict.Pass, Reason = "ok", Seconds = 12 }] };
        string table = BenchText.Summary(run, null);
        Assert.Contains("| **Reasoning** |", table);
        Assert.Contains("| └ Complex Grid | ✓ pass |", table);
    }

    /// <summary>
    /// The table as the screen draws it (K7): the group's heading on a row of its own, the title on the next, its name without the group.
    /// Not indented: the pipe-table parser trims a cell's no-break spaces (checked 2026-11-27).
    /// </summary>
    [Fact]
    public void Text_TheTable_Renders_TheHeadingThenTheTitle()
    {
        var run = new BenchRun { Model = "qwen", Results = [new BenchResult { Test = "grid", Verdict = BenchVerdict.Pass, Reason = "ok", Seconds = 12 }] };
        using var console = new Spectre.Console.Testing.TestConsole();
        console.Profile.Width = 120;
        var lines = NeonSidekick.UI.ScreenPane.RenderLines(NeonSidekick.UI.Markdown.MarkdownView.Of(BenchText.Summary(run, null)), console, 120)
            .Select(line => string.Concat(line.Select(s => s.Text))).ToList();
        int heading = lines.FindIndex(l => l.Contains(BenchText.GroupName(BenchCategory.Reasoning), StringComparison.Ordinal));
        Assert.True(heading > 0);
        Assert.Contains(BenchText.TreeLast + "Complex Grid", lines[heading + 1]);
        Assert.DoesNotContain(lines, l => l.Contains("(Reasoning)", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(49.4, "49 s")]
    [InlineData(108, "1m 48s")]
    [InlineData(60, "1m 00s")]
    [InlineData(0, "0 s")]
    public void Text_Elapsed(double seconds, string expected) => Assert.Equal(expected, BenchText.Elapsed(seconds));

    private static BenchRun Graded(string reasoning, DateTimeOffset at, params (string Test, BenchVerdict Verdict)[] results)
    {
        var run = Run("qwen", at, results);
        run.Reasoning = reasoning;
        return run;
    }

    /// <summary>What changed since the model's last run at its level (2026-11-27): passing, failing, no change, skips ignored, none shared.</summary>
    [Fact]
    public void Text_TheChangeLine()
    {
        var at = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        string date = at.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var before = Graded("xhigh", at, ("grid", BenchVerdict.Pass), ("json", BenchVerdict.Pass), ("multihop", BenchVerdict.Fail), ("state", BenchVerdict.Skipped));
        var now = Graded("xhigh", at.AddDays(1), ("grid", BenchVerdict.Pass), ("json", BenchVerdict.Error), ("multihop", BenchVerdict.Pass), ("state", BenchVerdict.Fail));
        Assert.Equal(date + ": 2/3 · now passing: multihop · now failing: json", BenchText.ChangeLine(before, now));

        var same = Graded("xhigh", at.AddDays(1), ("grid", BenchVerdict.Pass), ("json", BenchVerdict.Skipped));
        Assert.Equal(date + ": 2/3 · no change", BenchText.ChangeLine(before, same));   // the skip ignored
        Assert.Null(BenchText.ChangeLine(before, Graded("xhigh", at, ("mind", BenchVerdict.Pass))));   // nothing shared

        var canceled = Graded("xhigh", at.AddDays(1), ("multihop", BenchVerdict.Pass));
        canceled.Cancelled = true;
        Assert.Equal(date + ": 2/3 · now passing: multihop", BenchText.ChangeLine(before, canceled));   // only what it finished
        Assert.Contains(BenchText.LastRunLabel, BenchText.RunFacts(now, before));
    }

    /// <summary>The run compared with is the newest earlier one of the same model at the same level sharing a test; another level's is never used.</summary>
    [Fact]
    public void History_Previous_IsTheSameModelAndLevels_NewestSharingATest()
    {
        var t0 = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        var history = new BenchHistory(_dir);
        var xhigh = Graded("xhigh", t0, ("grid", BenchVerdict.Pass));
        var none = Graded("none", t0.AddHours(1), ("grid", BenchVerdict.Fail));
        var other = Graded("XHIGH", t0.AddHours(2), ("mind", BenchVerdict.Pass));   // shares no test
        history.Append(xhigh);
        history.Append(none);
        history.Append(other);
        var legacy = Run("qwen", t0.AddHours(3), ("grid", BenchVerdict.Pass));   // no level saved
        history.Append(legacy);

        var now = Graded("XHigh", t0.AddDays(1), ("grid", BenchVerdict.Pass));
        Assert.Equal(t0, history.Previous(now)?.At);
        Assert.Equal(t0.AddHours(1), history.Previous(Graded("none", t0.AddDays(1), ("grid", BenchVerdict.Pass)))?.At);
        Assert.Null(history.Previous(Graded("low", t0.AddDays(1), ("grid", BenchVerdict.Pass))));
        Assert.Null(history.Previous(Run("qwen", t0.AddDays(1), ("grid", BenchVerdict.Pass))));   // a run with no level matches none

        // Latest per level: each level its own verdicts; null is the runs saved without one.
        Assert.Equal(BenchVerdict.Fail, history.Latest("QWEN", "none")["grid"].Result.Verdict);
        Assert.Equal(BenchVerdict.Pass, history.Latest("qwen", "xhigh")["grid"].Result.Verdict);
        Assert.Equal(t0.AddHours(3), history.Latest("qwen", null)["grid"].At);
        Assert.Empty(history.Latest("qwen", "low"));
    }

    /// <summary>Context Saturation stands alone (2026-11-27): its own group, "Window Capacity", in no group word; the long group is two.</summary>
    [Fact]
    public void Saturation_IsWindowCapacity_InNoGroup()
    {
        var saturation = BenchCatalog.Find("saturation")!;
        Assert.Equal(BenchCategory.WindowCapacity, saturation.Category);
        Assert.Equal("Context Saturation (Window Capacity)", saturation.Name);
        Assert.Equal(saturation.Title + " (" + BenchText.GroupName(BenchCategory.WindowCapacity) + ")", saturation.Name);
        Assert.True(saturation.SizedToWindow);
        Assert.DoesNotContain(BenchCatalog.CategoryWords, w => w.Category == BenchCategory.WindowCapacity);
        Assert.Equal("every long-context test (2)", BenchText.GroupNote(BenchCategory.LongContext));
        Assert.Equal("Theory of Mind (Reasoning)", BenchCatalog.Find("mind")!.Name);
    }

    /// <summary>Saturation's line says the server's own count on a pass with the window known (2026-11-27), the estimate otherwise.</summary>
    [Fact]
    public void Saturation_TheReason_IsTheServersCount()
    {
        var test = new SaturationTest();
        var context = new BenchContext(151427);
        var judgement = test.Judge("OK", context);
        Assert.Equal(BenchText.SaturationTook(144443, 151427), test.Reason(judgement, 144443, context));
        Assert.Equal("The server took 144,443 tokens, 95% of the window.", BenchText.SaturationTook(144443, 151427));
        Assert.Equal(judgement.Reason, test.Reason(judgement, null, context));
        Assert.Equal(judgement.Reason, test.Reason(judgement, 0, context));   // a usage with no prompt count
        Assert.Equal("ok", new TheoryOfMindTest().Reason(BenchJudgement.Pass("ok"), 99, context));
    }

    /// <summary>With the window unknown saturation is skipped and nothing is sent (2026-11-27); with a count it says it.</summary>
    [Fact]
    public async Task Runner_Saturation_SkippedWithoutAWindow_ItsCountWithOne()
    {
        var client = new FakeChatClient();
        client.Enqueue(FakeChatClient.Text("OK"), FakeChatClient.Usage(5_100, 1));   // the short request that measures first (2026-12-24)
        client.Enqueue(FakeChatClient.Text("OK"), FakeChatClient.Usage(30000, 1));
        var assistant = AssistantOver(client);

        var skipped = await BenchRunner.RunOneAsync(assistant, new SaturationTest(), Unknown, noResponseFormat: null, TimeProvider.System, CancellationToken.None);
        Assert.Equal((BenchVerdict.Skipped, BenchText.SaturationNoWindow), (skipped.Verdict, skipped.Reason));
        Assert.Empty(client.Requests);

        var passed = await BenchRunner.RunOneAsync(assistant, new SaturationTest(), new BenchContext(32768), noResponseFormat: null, TimeProvider.System, CancellationToken.None);
        Assert.Equal(BenchText.SaturationTook(30000, 32768), passed.Reason);
        var run = new BenchRun { Results = [skipped, new BenchResult { Test = "mind", Verdict = BenchVerdict.Pass }] };
        Assert.Equal((1, 1), (run.Passed, run.Counted));   // the skip is out of the count
    }

    // ── Sizing the saturation prompt (2026-12-24: an Inkling build spends 58 tokens a paragraph, and overshot its window) ─────────

    private const int InklingWindow = 260_608;

    /// <summary>A measured cost over the guess sizes the whole prompt to 97% of the window at most; at the guess or under it nothing moves.</summary>
    [Fact]
    public void SaturationUnits_FollowAMeasuredCost_OnlyOverTheGuess()
    {
        int guessed = ContextBudget.SaturationUnits(InklingWindow);
        Assert.Equal(4_987, guessed);
        Assert.Equal(289_246, guessed * 58);   // what overshot
        Assert.Equal(4_354, ContextBudget.SaturationUnits(InklingWindow, 58));
        Assert.True(4_354 * 58 + ContextBudget.FrameOverhead <= InklingWindow * 0.97);
        Assert.All(new double?[] { null, 33, 50, 51, 52 }, cost => Assert.Equal(guessed, ContextBudget.SaturationUnits(InklingWindow, cost)));
        Assert.Equal((8_192 - 1_024 - 256) / 58, ContextBudget.SaturationUnits(8_192, 58));   // a small window: the answer's room is the tighter
        Assert.Equal(100, ContextBudget.SaturationUnits(500, 58));   // the floor

        Assert.Equal(4_354 * 58 + 256, ContextBudget.SaturationPromptEstimate(4_354, 58));
        Assert.Equal(guessed * 52 + 256, ContextBudget.SaturationPromptEstimate(guessed, 50));
    }

    /// <summary>The cost from a counted prompt is the paragraphs' alone: the words around them are taken off, which 100 paragraphs would show.</summary>
    [Fact]
    public void CostFrom_LeavesOutTheWordsAroundTheParagraphs()
    {
        var request = SaturationTest.Request(100);
        long around = request.Messages.Sum(m => m.Text.Length) - 100L * (Haystack.FillerParagraph.Length + 1);
        Assert.InRange(around, 100, 400);
        Assert.Equal(51, ContextBudget.CostFrom(request, 100, 5_100 + around / 4), 0.01);
    }

    private static SaturationTest Saturation => new();

    /// <summary>What <paramref name="request"/> asks at: its filler paragraphs.</summary>
    private static int UnitsIn(IReadOnlyList<ChatMessage> request) => request[1].Text.Split(Haystack.FillerParagraph).Length - 1;

    private static System.ClientModel.ClientResultException LlamaRefusal(long sent, long limit) =>
        new("request (" + sent + " tokens) exceeds the available context size (" + limit + " tokens), try increasing it");

    /// <summary>Alone with no tokenizer to ask: the short request goes first, its count sizes the full one, and only the full one is a result.</summary>
    [Fact]
    public async Task Saturation_Alone_MeasuresWithAShortRequestFirst()
    {
        var client = new FakeChatClient();
        client.Enqueue(FakeChatClient.Text("OK"), FakeChatClient.Usage(5_860, 1));
        client.Enqueue(FakeChatClient.Text("OK"), FakeChatClient.Usage(252_600, 1));
        var context = new BenchContext(InklingWindow);

        var result = Assert.Single(await BenchRunner.RunAsync(AssistantOver(client), [Saturation], context, null, TimeProvider.System, null, null, CancellationToken.None));

        Assert.Equal((BenchVerdict.Pass, 252_600L), (result.Verdict, result.PromptTokens));
        Assert.Equal(2, client.Requests.Count);
        Assert.Equal(100, UnitsIn(client.Requests[0]));
        Assert.InRange(context.TokensPerUnit!.Value, 57, 58.6);
        Assert.Equal(context.SaturationUnits, UnitsIn(client.Requests[1]));
        Assert.InRange(UnitsIn(client.Requests[1]), 4_300, 4_440);
    }

    /// <summary>No short request where a count says nothing (Claude Code), where it would take over half the window, or when it fails; the guess stands.</summary>
    [Fact]
    public async Task Saturation_TheShortRequest_IsSkippedOrLeavesTheGuess()
    {
        var cli = new BenchContext(200_000);
        await BenchRunner.MeasureAsync(AssistantOver(new FakeChatClient()), new LlmEndpoint(NeonSidekick.Claude.ClaudeCliEndpoint.BaseUrl, "sonnet", "k", "test"), [Saturation], cli, CancellationToken.None);
        Assert.False(cli.Measurable);

        foreach (var context in new[] { cli, new BenchContext(8_192) })
        {
            var client = new FakeChatClient();
            client.Enqueue(FakeChatClient.Text("OK"), FakeChatClient.Usage(7_000, 1));
            await BenchRunner.RunOneAsync(AssistantOver(client), Saturation, context, null, TimeProvider.System, CancellationToken.None);
            Assert.Equal(ContextBudget.SaturationUnits(context.ContextWindowTokens!.Value), UnitsIn(Assert.Single(client.Requests)));
        }

        var failing = new FakeChatClient();
        failing.EnqueueFailure(new HttpRequestException("busy"));
        failing.Enqueue(FakeChatClient.Text("OK"), FakeChatClient.Usage(30_000, 1));
        var passed = await BenchRunner.RunOneAsync(AssistantOver(failing), Saturation, new BenchContext(32_768), null, TimeProvider.System, CancellationToken.None);
        Assert.Equal(BenchVerdict.Pass, passed.Verdict);
        Assert.Equal(605, UnitsIn(failing.Requests[1]));
    }

    /// <summary>After a retrieval test the saturation test asks nothing extra: that reply's own count gives the cost, or none does.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saturation_AfterNeedle_TakesItsCount(bool counted)
    {
        var client = new FakeChatClient();
        client.Enqueue(counted ? [FakeChatClient.Text("FRUIT_CUPS_97"), FakeChatClient.Usage(1_500 * 58 + 50, 3)] : [FakeChatClient.Text("FRUIT_CUPS_97")]);
        client.Enqueue(FakeChatClient.Text("OK"), FakeChatClient.Usage(250_000, 1));
        var context = new BenchContext(InklingWindow);

        await BenchRunner.RunAsync(AssistantOver(client), [new NeedleTest(), Saturation], context, null, TimeProvider.System, null, null, CancellationToken.None);

        Assert.Equal(2, client.Requests.Count);
        Assert.Equal(counted, context.TokensPerUnit is not null);
        int units = UnitsIn(client.Requests[1]);
        Assert.True(counted ? units is > 4_300 and < 4_400 : units == 4_987, units.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>What a finished test teaches: the retrieval tests' counts alone, never over a cost already found, never where a count says nothing.</summary>
    [Fact]
    public void After_LearnsFromTheRetrievalTests_NeverOverATokenizersCount()
    {
        BenchResult Done(string test, long? tokens, BenchVerdict verdict = BenchVerdict.Pass) => new() { Test = test, Verdict = verdict, PromptTokens = tokens };

        var context = new BenchContext(InklingWindow);
        context.After(Done("mind", 80));
        context.After(Done("needle", null, BenchVerdict.Error));
        Assert.Null(context.TokensPerUnit);
        Assert.True(context.Measurable);
        context.After(Done("multihop", 1_500 * 58, BenchVerdict.Fail));
        Assert.InRange(context.TokensPerUnit!.Value, 57.8, 58);

        var counted = new BenchContext(InklingWindow);
        counted.Measured(50, "the server's tokenizer");
        counted.After(Done("needle", 1_500 * 58));
        Assert.Equal(50, counted.TokensPerUnit);

        var cli = new BenchContext(InklingWindow);
        cli.NotMeasurable();
        cli.After(Done("needle", 1_500 * 86));
        Assert.Null(cli.TokensPerUnit);
    }

    private static OpenAICompatibleChatClient OverHttp(StubHttpMessageHandler http, LlmEndpoint endpoint) =>
        new(endpoint, TimeSpan.FromSeconds(5), new HttpClient(http));

    /// <summary>The tokenizer is asked once, through the use tracker the session wraps its client in; never without the saturation test or a window.</summary>
    [Fact]
    public async Task MeasureAsync_AsksTheTokenizer_OnlyForASaturationRunWithAWindow()
    {
        var endpoint = new LlmEndpoint(new Uri("http://127.0.0.1:1234"), "inkling", "k", "test");
        var http = new StubHttpMessageHandler();
        http.Map("http://127.0.0.1:1234/tokenize", System.Net.HttpStatusCode.OK, "{\"tokens\":[" + string.Join(",", Enumerable.Repeat("7", 1_160)) + "]}");
        using var client = new UseTracker(OverHttp(http, endpoint), new UseCount());
        var assistant = new Assistant(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)));

        await BenchRunner.MeasureAsync(assistant, endpoint, [new NeedleTest()], new BenchContext(InklingWindow), CancellationToken.None);
        await BenchRunner.MeasureAsync(assistant, endpoint, [Saturation], new BenchContext(null), CancellationToken.None);
        Assert.Empty(http.Requests);

        var context = new BenchContext(InklingWindow);
        await BenchRunner.MeasureAsync(assistant, endpoint, BenchCatalog.All, context, CancellationToken.None);
        Assert.Single(http.Requests);
        Assert.Equal((58d, 4_354), (context.TokensPerUnit!.Value, context.SaturationUnits));
        Assert.Contains("(253,812 estimated tokens)", Saturation.Judge("OK", context).Reason);   // the pass line's fallback agrees
    }

    /// <summary>The net: a refusal whose own count is over the window sizes the prompt again, once, and the clock starts over.</summary>
    [Fact]
    public async Task Saturation_RefusedOverTheWindow_IsSizedAgain_Once()
    {
        var client = new FakeChatClient();
        client.EnqueueFailure(LlamaRefusal(289_306, InklingWindow));
        client.Enqueue(FakeChatClient.Text("OK"), FakeChatClient.Usage(252_700, 1));
        var context = new BenchContext(InklingWindow);
        context.NotMeasurable();   // no short request: the net alone

        var passed = await BenchRunner.RunOneAsync(AssistantOver(client), Saturation, context, null, TimeProvider.System, CancellationToken.None);
        Assert.Equal(BenchVerdict.Pass, passed.Verdict);
        Assert.Equal([4_987, 4_353], client.Requests.Select(UnitsIn));   // 58.004 a paragraph from the refusal's count

        var twice = new FakeChatClient();
        twice.EnqueueFailure(LlamaRefusal(289_306, InklingWindow));
        twice.EnqueueFailure(LlamaRefusal(270_000, InklingWindow));
        twice.EnqueueText("never");
        var again = new BenchContext(InklingWindow);
        again.NotMeasurable();
        Assert.Equal(BenchVerdict.Error, (await BenchRunner.RunOneAsync(AssistantOver(twice), Saturation, again, null, TimeProvider.System, CancellationToken.None)).Verdict);
        Assert.Equal(2, twice.Requests.Count);
    }

    /// <summary>What the test looks for stays an error, asked once: a count that fits the window, a limit under it, no count at all.</summary>
    [Theory]
    [InlineData(250_000, 260_608)]
    [InlineData(289_306, 131_072)]
    [InlineData(0, 0)]
    public async Task Saturation_RefusedForItsWindow_IsAnError_NeverAskedAgain(long sent, long limit)
    {
        var client = new FakeChatClient();
        client.EnqueueFailure(sent == 0 ? new HttpRequestException("context length exceeded") : LlamaRefusal(sent, limit));
        client.EnqueueText("never");
        var context = new BenchContext(InklingWindow);
        context.NotMeasurable();

        var result = await BenchRunner.RunOneAsync(AssistantOver(client), Saturation, context, null, TimeProvider.System, CancellationToken.None);

        Assert.Equal(BenchVerdict.Error, result.Verdict);
        Assert.Single(client.Requests);
    }

    // ── Deleting saved runs (2026-11-28, Item #8 of the /usage cleanup) ─────────────────────────────────────────────────────────────

    private static BenchRun At(string model, string? level, DateTimeOffset at)
    {
        var run = Run(model, at, ("mind", BenchVerdict.Pass));
        run.Reasoning = level;
        return run;
    }

    [Fact]
    public void History_Remove_DropsWhatMatches_KeepsTheRestInOrder_AndCounts()
    {
        var history = new BenchHistory(_dir);
        var t0 = new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
        history.Append(At("qwen", "low", t0));
        history.Append(At("gemma", "low", t0.AddHours(1)));
        history.Append(At("QWEN", "LOW", t0.AddHours(2)));
        history.Append(At("qwen", "high", t0.AddHours(3)));

        Assert.Equal(2, history.Remove(r => BenchGrid.SameRow(r, "qwen", "low")));
        Assert.Equal([("gemma", "low"), ("qwen", "high")], history.Runs().Select(r => (r.Model, r.Reasoning)));
        Assert.Equal(0, history.Remove(r => r.Model == "nobody"));
        Assert.Equal(2, history.RemoveAll(out string? error));
        Assert.Null(error);
        Assert.Empty(history.Runs());
    }

    /// <summary>A grid row's runs are its key's (review 2, pass 3): null and "" are one row, "none" another, both ignoring case.</summary>
    [Fact]
    public void SameRow_MatchesTheGridsKey()
    {
        var t0 = DateTimeOffset.UnixEpoch;
        Assert.True(BenchGrid.SameRow(At("Qwen", null, t0), "qwen", null));
        Assert.True(BenchGrid.SameRow(At("qwen", "", t0), "qwen", null));
        Assert.False(BenchGrid.SameRow(At("qwen", "none", t0), "qwen", null));
        Assert.True(BenchGrid.SameRow(At("qwen", "XHigh", t0), "QWEN", "xhigh"));
        Assert.False(BenchGrid.SameRow(At("qwen", "high", t0), "qwen", "xhigh"));
        // Every grid row's own runs are exactly the ones SameRow picks.
        var runs = new List<BenchRun> { At("qwen", null, t0), At("qwen", "", t0.AddHours(1)), At("qwen", "none", t0.AddHours(2)), At("gemma", "low", t0.AddHours(3)) };
        foreach (var row in BenchGrid.Rows(runs))
        {
            Assert.Equal(row.LastRun, runs.Where(r => BenchGrid.SameRow(r, row.Model, row.Reasoning)).Max(r => r.At));
        }

        Assert.Equal(3, BenchGrid.Rows(runs).Count);
    }

    /// <summary>A remove with nothing matched never writes (review 3, pass 6): a damaged file stays as it was, never replaced by an empty one.</summary>
    [Fact]
    public void History_ACorruptFile_IsNotWrittenOver_ByAForget()
    {
        var history = new BenchHistory(_dir);
        Directory.CreateDirectory(Path.GetDirectoryName(history.FilePath)!);
        File.WriteAllText(history.FilePath, "{ not json");
        byte[] before = File.ReadAllBytes(history.FilePath);

        // Null and why since 2026-12-30 (the last-15 review's #5); 0 before, which said there was nothing to delete.
        Assert.Null(history.RemoveAll(out string? error));
        Assert.StartsWith("tests.json is damaged (", error, StringComparison.Ordinal);
        Assert.False(history.TryRuns(out _, out string? unread));
        Assert.Equal(error, unread);
        Assert.Empty(history.Runs());
        history.NoteContainer("qwen", "id-1", null);
        Assert.Equal(before, File.ReadAllBytes(history.FilePath));
    }

    /// <summary>A save over a damaged file moves it aside first, over an earlier one; nothing waits for it to mend.</summary>
    [Fact]
    public void History_ADamagedFile_IsMovedAside_ByASave()
    {
        int waits = 0;
        var history = new BenchHistory(_dir, () => waits++);
        Directory.CreateDirectory(Path.GetDirectoryName(history.FilePath)!);
        File.WriteAllText(history.FilePath, "{ not json");
        File.WriteAllText(history.FilePath + ".bad", "an older one");

        Assert.True(history.Append(At("qwen", "low", DateTimeOffset.UnixEpoch)));

        Assert.Equal("{ not json", File.ReadAllText(history.FilePath + ".bad"));
        Assert.True(history.TryRuns(out var runs, out _));
        Assert.Single(runs);
        Assert.Equal(0, waits);
    }

    /// <summary>A write that fails leaves the file and answers null with the reason.</summary>
    [WindowsFact]
    public void History_AFailedWrite_IsNull_AndLeavesTheFile()
    {
        var history = new BenchHistory(_dir, () => { });
        history.Append(At("qwen", "low", DateTimeOffset.UnixEpoch));
        byte[] before = File.ReadAllBytes(history.FilePath);
        File.SetAttributes(history.FilePath, FileAttributes.ReadOnly);
        try
        {
            Assert.Null(history.Remove(_ => true, out string? error));
            Assert.False(string.IsNullOrWhiteSpace(error));
            Assert.Equal(before, File.ReadAllBytes(history.FilePath));
        }
        finally
        {
            File.SetAttributes(history.FilePath, FileAttributes.Normal);
        }
    }

    /// <summary>
    /// A file another program holds is no empty file (2026-12-30, the review's #12 and #22): read as one, the next save wrote its one run over all of them.
    /// Held so that it can be replaced and not read, as a scanner or a backup holds it.
    /// </summary>
    [WindowsFact]
    public void History_AHeldFile_LosesNothing_AndIsTriedAgain()
    {
        FileStream? held = null;
        int waits = 0;
        var history = new BenchHistory(_dir, () => { if (++waits == 2) { held?.Dispose(); held = null; } });
        history.Append(At("qwen", "low", DateTimeOffset.UnixEpoch));
        history.Append(At("gemma", "low", DateTimeOffset.UnixEpoch));
        FileStream Hold() => new(history.FilePath, FileMode.Open, FileAccess.Read, FileShare.Delete);

        held = Hold();
        Assert.True(history.Append(At("mistral", "low", DateTimeOffset.UnixEpoch)));   // let go meanwhile
        Assert.Equal(["qwen", "gemma", "mistral"], history.Runs().Select(r => r.Model));

        using (Hold())
        {
            Assert.False(history.Append(At("lost", "low", DateTimeOffset.UnixEpoch)));
            Assert.Null(history.Remove(_ => true, out string? error));
            Assert.False(string.IsNullOrWhiteSpace(error));
            Assert.False(history.TryRuns(out var none, out error));
            Assert.Empty(none);
            Assert.False(string.IsNullOrWhiteSpace(error));
            history.NoteContainer("qwen", "box", null);
        }

        Assert.Equal(["qwen", "gemma", "mistral"], history.Runs().Select(r => r.Model));
        Assert.True(history.TryRuns(out var all, out string? fine));
        Assert.Equal(3, all.Count);
        Assert.Null(fine);
    }

    /// <summary>A file that may be replaced and not read (#12): the save read it as no runs and wrote its own alone over the rest.</summary>
    [WindowsFact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void History_AFileItMayNotRead_IsNeverWrittenOver()
    {
        var history = new BenchHistory(_dir, () => { });
        history.Append(At("qwen", "low", DateTimeOffset.UnixEpoch));
        history.Append(At("gemma", "low", DateTimeOffset.UnixEpoch));
        var file = new FileInfo(history.FilePath);
        var deny = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.ReadData, System.Security.AccessControl.AccessControlType.Deny);
        var security = file.GetAccessControl();
        security.AddAccessRule(deny);
        file.SetAccessControl(security);
        bool saved = history.Append(At("mistral", "low", DateTimeOffset.UnixEpoch));
        security = file.GetAccessControl();
        security.RemoveAccessRule(deny);
        file.SetAccessControl(security);
        Assert.False(saved);
        Assert.Equal(["qwen", "gemma"], history.Runs().Select(r => r.Model));
    }

    /// <summary>The replace is tried again too: a file held against it is let go a moment later (#22).</summary>
    [WindowsFact]
    public void History_ASaveRefusedOnce_IsTriedAgain()
    {
        FileStream? held = null;
        var history = new BenchHistory(_dir, () => { held?.Dispose(); held = null; });
        history.Append(At("qwen", "low", DateTimeOffset.UnixEpoch));
        held = new FileStream(history.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.True(history.Append(At("gemma", "low", DateTimeOffset.UnixEpoch)));
        Assert.Equal(2, history.Runs().Count);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(history.FilePath)!, "*.tmp"));
    }

    /// <summary>No file yet is no held one: a first run waits for nothing.</summary>
    [Fact]
    public void History_NoFile_NeverWaits()
    {
        int waits = 0;
        var history = new BenchHistory(_dir, () => waits++);
        Assert.True(history.TryRuns(out var runs, out _));
        Assert.Empty(runs);
        Assert.True(history.Append(At("qwen", "low", DateTimeOffset.UnixEpoch)));
        Assert.Equal(0, waits);
    }

    [Fact]
    public void Forget_PicksAll_TheNewest_AModel_OrAModelAtALevel()
    {
        var t0 = new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
        var runs = new List<BenchRun>
        {
            At("qwen", "low", t0),
            At("qwen", null, t0.AddHours(1)),
            At("gemma", "default", t0.AddHours(3)),
            At("qwen", "low", t0.AddHours(2)),
        };

        Assert.Equal(4, BenchText.ForgetMatches("all", runs).Count);
        Assert.Equal("gemma", Assert.Single(BenchText.ForgetMatches(" LAST ", runs)).Model);
        Assert.Equal(3, BenchText.ForgetMatches("QWEN", runs).Count);   // every level
        Assert.Equal(2, BenchText.ForgetMatches("qwen low", runs).Count);
        Assert.Null(Assert.Single(BenchText.ForgetMatches("qwen -", runs)).Reasoning);   // the no-level word
        Assert.Single(BenchText.ForgetMatches("qwen —", runs));   // a pasted dash too
        Assert.Single(BenchText.ForgetMatches("gemma default", runs));
        Assert.Empty(BenchText.ForgetMatches("qwen none", runs));   // none is a level, not "no level"
        Assert.Empty(BenchText.ForgetMatches("llama", runs));
        Assert.Empty(BenchText.ForgetMatches("all", []));
        Assert.True(BenchText.IsForgetWord("Forget qwen") && BenchText.IsForgetWord("forget") && !BenchText.IsForgetWord("forgetful"));
        Assert.Equal("qwen low", BenchText.ForgetRest("forget  qwen low "));
        Assert.False(BenchText.IsLevelWord("max"));   // there is no max (review 2, pass 4)

        // A model whose name holds spaces (2026-11-29, the review of 48472034's #9): the last word the level, the rest the model.
        var spaced = new List<BenchRun> { At("my model", "low", t0), At("my model", "high", t0.AddHours(1)), At("all", "low", t0.AddHours(2)) };
        Assert.Equal("low", Assert.Single(BenchText.ForgetMatches("my model low", spaced)).Reasoning);
        Assert.Equal(2, BenchText.ForgetMatches("my model", spaced).Count);
        Assert.Equal("all", Assert.Single(BenchText.ForgetMatches("all low", spaced)).Model);   // a model named all, reached with its level
    }

    [Fact]
    public void Forget_TheQuestions_AndTheLines()
    {
        var at = new DateTimeOffset(2026, 11, 27, 14, 57, 0, TimeSpan.Zero);
        var run = At("qwen", "medium", at);
        string when = at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal("Delete the 6 saved runs of qwen at medium?", BenchText.DeleteRowQuestion(6, "qwen", "medium"));
        Assert.Equal("Delete the saved run of qwen with no level?", BenchText.DeleteRowQuestion(1, "qwen", null));
        Assert.Equal("Delete the 3 saved runs of qwen?", BenchText.DeleteRowQuestion(3, "qwen", null, anyLevel: true));
        Assert.Equal("Delete the run of " + when + " (qwen, medium, mind)?", BenchText.DeleteRunQuestion(run));
        Assert.Equal("Delete all 28 saved bench runs?", BenchText.DeleteAllQuestion(28));
        Assert.Equal("Deleted 6 saved bench runs.", BenchText.Deleted(6));
        Assert.Equal("Deleted 1 saved bench run.", BenchText.Deleted(1));
        Assert.Equal("Deleted all 28 saved bench runs.", BenchText.Deleted(28, all: true));
        Assert.Equal("No saved bench runs match \"llama\".", BenchText.NoneMatch("llama"));
        Assert.Equal("Couldn't delete the bench runs: access denied.", BenchText.DeleteFailed("access denied."));
        Assert.Equal(BenchText.DeleteAllQuestion(2), BenchText.ForgetQuestion("all", [run, run]));
        Assert.Equal(BenchText.DeleteRunQuestion(run), BenchText.ForgetQuestion("last", [run]));
        Assert.Equal(BenchText.DeleteRowQuestion(1, "qwen", "medium"), BenchText.ForgetQuestion("QWEN medium", [run]));
    }

    /// <summary>
    /// A run's level is the word its model gets (2027-01-01): through the run's own levels, the saved word where there are none or it is no level; read from
    /// the file's fields and never written to it.
    /// </summary>
    [Fact]
    public void Level_IsTheModelsWord_NeverSaved()
    {
        BenchRun With(string? saved, IReadOnlyList<string>? levels)
        {
            var run = At("gemma", saved, DateTimeOffset.UnixEpoch);
            run.Levels = levels?.ToList();
            return run;
        }

        var onOff = Llm.ReasoningChoices.OnOff.ByLevel;
        Assert.Equal(["none", "on", "on", "on"], new[] { "none", "low", "medium", "xhigh" }.Select(l => With(l, onOff).Level));
        Assert.Equal("xhigh", With("high", ["none", "low", "medium", "xhigh", "xhigh"]).Level);
        Assert.Equal("minimal", With("none", ["minimal", "low", "medium", "high", "high"]).Level);
        Assert.Equal(BenchText.ReasoningDefault, With(BenchText.ReasoningDefault, onOff).Level);
        Assert.Null(With(null, onOff).Level);
        Assert.Equal("odd", With("odd", onOff).Level);
        Assert.Equal("medium", With("medium", null).Level);
        Assert.Equal("medium", With("medium", ["none"]).Level);   // edited by hand

        var history = new BenchHistory(_dir);
        Assert.True(history.Append(With("medium", onOff)));
        Assert.DoesNotContain("\"level\"", File.ReadAllText(history.FilePath), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(("medium", "on"), (history.Runs()[0].Reasoning, history.Runs()[0].Level));
    }

    /// <summary>Levels the model can't tell apart compare, list and go as one (2027-01-01), by the word shown.</summary>
    [Fact]
    public void Level_IsWhatComparesListsAndForgets()
    {
        var t0 = new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
        BenchRun Gemma(string level, int hours)
        {
            var run = At("gemma", level, t0.AddHours(hours));
            run.Levels = [.. Llm.ReasoningChoices.OnOff.ByLevel];
            return run;
        }

        BenchRun medium = Gemma("medium", 0), none = Gemma("none", 1), xhigh = Gemma("xhigh", 2);
        var history = new BenchHistory(_dir);
        Assert.All(new[] { medium, none }, r => Assert.True(history.Append(r)));
        Assert.Equal(medium.At, history.Previous(xhigh)!.At);
        Assert.True(history.Append(xhigh));
        Assert.Equal(xhigh.At, history.Latest("gemma", "on")["mind"].At);
        Assert.Empty(history.Latest("gemma", "medium"));

        List<BenchRun> runs = [medium, none, xhigh];
        Assert.Equal([medium, xhigh], BenchText.ForgetMatches("gemma ON", runs));
        Assert.Empty(BenchText.ForgetMatches("gemma medium", runs));   // not a word shown: nothing, never half the row
        Assert.Equal(["forget gemma on", "forget gemma none"], App.ChatScreen.BenchForgetChoices("forget gemma ", runs).Select(c => c.Text));
        Assert.True(BenchText.IsLevelWord("minimal"));
        Assert.Contains(", on, ", BenchText.DeleteRunQuestion(xhigh), StringComparison.Ordinal);
        Assert.Contains("on", BenchText.RunFacts(xhigh, null).Split('\n').Single(l => l.Contains(BenchText.ReasoningLabel, StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.DoesNotContain("xhigh", BenchText.RunFacts(xhigh, null), StringComparison.Ordinal);
    }
}

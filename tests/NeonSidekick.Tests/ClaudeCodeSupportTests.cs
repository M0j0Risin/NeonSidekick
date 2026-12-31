using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Claude;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Skills;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The Claude Code support batch (2026-12-11, the user's asks): the plan's limits read off the stream into one store, the window the CLI
/// reports, titles on haiku, private side loops with their tools, the Reflection › Profile's rules and its apart billing, and the
/// <c>/botchat</c> helpers for a Claude Code bot with tools.
/// </summary>
public class ClaudeCodeSupportTests
{
    private const string Session = "11111111-2222-3333-4444-555555555555";

    private static string[] Fixture(string name) =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "claude", name));

    private static ClaudeCliChatClient Client(IClaudeServerHost host, ClaudePlanLimits? limits = null, Func<Shell.ProcessLaunch, IAsyncEnumerable<ClaudeEvent>>? oneShot = null, bool ephemeral = false, string model = "sonnet") =>
        new(LlmSession.ClaudeCliEndpointOf(model), host, new ClaudeCliContext(() => @"C:\tools\claude.exe", @"C:\home\claude-cli",
            oneShot is null ? null : (launch, _, _) => oneShot(launch), limits), TimeSpan.FromMinutes(1), ownsHost: false, ephemeral: ephemeral);

    private static async IAsyncEnumerable<ClaudeEvent> Events(params ClaudeEvent[] events)
    {
        foreach (var evt in events)
        {
            await Task.Yield();
            yield return evt;
        }
    }

    /// <summary>A <c>resetsAt</c> in milliseconds, past FromUnixTimeSeconds' range, reads as none (2026-12-13, review #5), never a failed turn.</summary>
    [Fact]
    public void AMillisecondResetsAt_ReadsAsNone()
    {
        var limit = ClaudePlanLimit.Read(JsonDocument.Parse(LimitLine("allowed_warning", reset: 1_790_788_800_000_000)).RootElement)!;
        Assert.Null(limit.ResetsAt);
        Assert.All(limit.Windows.Where(w => w.Key == "five_hour"), w => Assert.Null(w.ResetsAt));
        Assert.NotNull(ClaudePlanLimit.Read(JsonDocument.Parse(LimitLine("allowed")).RootElement)!.ResetsAt);
    }

    private static string ResultLine(int window) =>
        "{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"session_id\":\"" + Session + "\",\"total_cost_usd\":0.01" +
        (window > 0 ? ",\"modelUsage\":{\"claude-opus\":{\"contextWindow\":" + window + "}}" : "") + "}";

    private static string LimitLine(string status, string type = "five_hour", double five = 0.86, long reset = 1790788800) =>
        "{\"type\":\"rate_limit_event\",\"rate_limit_info\":{\"status\":\"" + status + "\",\"resetsAt\":" + reset + ",\"rateLimitType\":\"" + type + "\",\"unifiedWindows\":{\"five_hour\":{\"utilization\":"
        + five.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"resetsAt\":" + reset + "},\"seven_day\":{\"utilization\":0.66,\"resetsAt\":1790823600}}},\"session_id\":\"" + Session + "\"}";

    /// <summary>The host answers each user line with <paramref name="lines"/>, as the CLI's turn.</summary>
    private static void Answer(FakeClaudeServerHost host, params string[] lines) =>
        host.OnWrite = line =>
        {
            if (line.StartsWith("{\"type\":\"user\"", StringComparison.Ordinal))
            {
                host.Feed(lines);
            }

            return Task.CompletedTask;
        };

    private static async Task RunAsync(Assistant assistant, string text)
    {
        await foreach (var _ in assistant.RunTurnAsync(text, CancellationToken.None))
        {
        }
    }

    // ── the plan's limits (Item #4) ─────────────────────────────────────────

    [Fact]
    public void BothParsers_ReadTheCapturedRateLimitLines()
    {
        foreach (string name in new[] { "server-tool-turns.jsonl", "text-reply.jsonl" })
        {
            string line = Fixture(name).First(l => l.Contains("\"rate_limit_event\"", StringComparison.Ordinal));
            var server = Assert.IsType<ClaudeServerEvent.RateLimit>(Assert.Single(new ClaudeServerStream().Read(line))).Limit;
            var oneShot = Assert.IsType<ClaudeEvent.RateLimit>(Assert.Single(new ClaudeStreamParser().Read(line))).Limit;
            Assert.Equal(server, oneShot with { Windows = server.Windows });
            Assert.Equal(ClaudePlanLimit.Allowed, server.Status);
            Assert.False(server.Warns);
            Assert.Equal("five_hour", server.Type);
            Assert.NotNull(server.ResetsAt);
            Assert.Equal(["five_hour", "seven_day"], server.Windows.Select(w => w.Key));
            Assert.All(server.Windows, w => Assert.InRange(w.Utilization, 0, 1));
            Assert.Same(server.Windows[0], server.Current);
        }

        // A bare event stays nothing, as it always was; a subagent's limit line is still the account's.
        Assert.Empty(new ClaudeStreamParser().Read("{\"type\":\"rate_limit_event\"}"));
        Assert.Empty(new ClaudeServerStream().Read("{\"type\":\"rate_limit_event\"}"));
        Assert.Single(new ClaudeServerStream().Read(LimitLine("allowed").Replace("\"session_id\"", "\"parent_tool_use_id\":\"toolu_1\",\"session_id\"", StringComparison.Ordinal)));
    }

    [Fact]
    public void AnUnknownStatus_IsShownAsGiven_AndWarnedOncePerWindowAndStatus()
    {
        var store = new ClaudePlanLimits();
        int woken = 0;
        store.Warned += () => woken++;
        ClaudePlanLimit Read(string line) => ((ClaudeServerEvent.RateLimit)new ClaudeServerStream().Read(line)[0]).Limit;

        store.Note(Read(LimitLine("allowed")));
        Assert.Empty(store.TakeWarnings());
        Assert.False(store.HasWarnings);

        store.Note(Read(LimitLine("allowed_warning")));
        store.Note(Read(LimitLine("allowed_warning")));   // the same window and status: once
        Assert.True(store.HasWarnings);
        var warned = Assert.Single(store.TakeWarnings());
        Assert.Empty(store.TakeWarnings());
        store.Note(Read(LimitLine("rejected")));           // once more when rejected
        store.Note(Read(LimitLine("allowed_warning", reset: 1790806800)));   // the next window warns again
        store.Note(Read(LimitLine("throttled_somehow")));  // a word never seen: kept as given
        Assert.Equal(3, store.TakeWarnings().Count);
        Assert.Equal(4, woken);
        Assert.Equal("throttled_somehow", store.Latest!.Status);

        var zone = TimeZoneInfo.Utc;
        var now = DateTimeOffset.FromUnixTimeSeconds(1790788800 - 3600);
        Assert.Equal("Claude Code plan: the 5-hour limit is near (86% used, resets 5:20 PM).", ClaudeCliText.PlanWarning(warned, now, zone));
        Assert.Equal("Claude Code plan: the 5-hour limit is reached; it resets 5:20 PM.", ClaudeCliText.PlanWarning(Read(LimitLine("rejected")), now, zone));
        Assert.Equal("Claude Code plan: the 5-hour limit says throttled_somehow (86% used, resets 5:20 PM).", ClaudeCliText.PlanWarning(store.Latest, now, zone));
        Assert.Equal([("5-hour", "86% · resets 5:20 PM"), ("7-day", "66% · resets Thu 3:00 AM"), (ClaudeCliText.PlanStatusLabel, "throttled_somehow")], ClaudeCliText.PlanRows(store.Latest, now, zone));
        Assert.Equal("Dec 18 9:00 AM", ClaudeCliText.PlanWhen(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), zone));
    }

    [Fact]
    public async Task ALimitRead_ByAServerTurn_OrAOneShot_ReachesTheRunsOneStore()
    {
        var store = new ClaudePlanLimits();
        await using var host = new FakeClaudeServerHost();
        Answer(host, LimitLine("allowed", five: 0.25), ResultLine(0));
        using var chat = Client(host, store);
        await RunAsync(new Assistant(chat, new ConversationHistory("sys"), LlmTimeouts.Default) { ConversationId = Session }, "hi");
        Assert.Equal(0.25, store.Latest!.Current!.Utilization);

        // A one-shot (a title's) beside it: the same store.
        var limit = ClaudePlanLimit.Read(JsonDocument.Parse(LimitLine("allowed", five: 0.5)).RootElement)!;
        using var titles = Client(new FakeClaudeServerHost(), store, _ => Events(new ClaudeEvent.RateLimit(limit), new ClaudeEvent.TextDelta("A title"), FakeClaudeCli.Ok("x")));
        await titles.GetResponseAsync([new ChatMessage(ChatRole.User, "title it")]);
        Assert.Equal(0.5, store.Latest!.Current!.Utilization);
    }

    [Fact]
    public void ThePlanLimits_AreASection_AfterTheTokens_InThePaneAndTheCard()
    {
        IReadOnlyList<(string, string)> rows = [("5-hour", "14% · resets 3:00 PM")];
        var sections = UsageText.Sections(new TokenTally(), null, rows);
        Assert.False(sections.Nothing);   // nothing counted, no window: the limits still show
        Assert.Contains(sections.Sections, s => s.Heading == ClaudeCliText.PlanLimitsHeading && s.Rows.SequenceEqual(rows));
        Assert.True(UsageText.Sections(new TokenTally(), null).Nothing);
        var card = WebUi.WebUsageView.Of(new TokenTally(), null, rows);
        Assert.Contains(card.Sections, tile => tile.Heading == ClaudeCliText.PlanLimitsHeading);
        Assert.Equal(["Plan limits — 5-hour: 14% · resets 3:00 PM"], UsageText.PlanLimitLines(rows));
    }

    // ── the window, the title model, private side clients (Items #2, #3, #6) ──

    [Fact]
    public async Task TheReportedWindow_IsTheSessionsContextLength_TheDefaultUntilThen()
    {
        await using var host = new FakeClaudeServerHost();
        using var session = new LlmSession(new LlmEndpointProbe(new HttpClient(), TimeSpan.FromMilliseconds(100)), new ContextLengthProbe(new HttpClient(), TimeSpan.FromMilliseconds(100)),
            (endpoint, _) => Client(host, model: endpoint.ModelId));
        Assert.True(session.Connect(new AppSettingsData { LlmUrl = "claude-code", LlmModel = "opus" }, LlmSession.ClaudeCliEndpointOf("opus")));
        Assert.Equal(ClaudeCliEndpoint.DefaultContextWindow, session.ContextLength!.Value.Tokens);

        Answer(host, ResultLine(0));
        session.Assistant!.ConversationId = Session;
        await RunAsync(session.Assistant, "a result naming no window");
        Assert.Equal(ClaudeCliEndpoint.DefaultContextWindow, session.ContextLength!.Value.Tokens);

        Answer(host, ResultLine(1_000_000));
        await RunAsync(session.Assistant, "hi");
        Assert.Equal(new ContextLength(1_000_000, LlmSession.ClaudeCliReportedSource), session.ContextLength);

        // A set Model › Context length still wins.
        Assert.True(session.Connect(new AppSettingsData { LlmUrl = "claude-code", LlmModel = "opus", LlmContextLength = 50_000 }, LlmSession.ClaudeCliEndpointOf("opus")));
        Assert.Equal(50_000, session.ContextLength!.Value.Tokens);
    }

    [Fact]
    public async Task AOneShot_TakesTheRequestsModel_ElseTheChats()
    {
        Shell.ProcessLaunch? launch = null;
        using var client = Client(new FakeClaudeServerHost(), oneShot: l => { launch = l; return Events(new ClaudeEvent.TextDelta("t"), FakeClaudeCli.Ok("x")); }, model: "opus");
        var assistant = new Assistant(client, new ConversationHistory("sys"), LlmTimeouts.Default);
        await assistant.RequestAsync([new ChatMessage(ChatRole.User, "title")], [], ReasoningEffort.None, CancellationToken.None, modelId: ClaudeCliEndpoint.TitleModel);
        Assert.Equal(ClaudeCliEndpoint.TitleModel, ModelOf(launch!));
        await assistant.RequestAsync([new ChatMessage(ChatRole.User, "summary")], [], ReasoningEffort.None, CancellationToken.None);
        Assert.Equal("opus", ModelOf(launch!));
        Assert.Equal("haiku", ClaudeCliEndpoint.TitleModel);

        static string ModelOf(Shell.ProcessLaunch launch)
        {
            var args = launch.ArgumentList!.ToList();
            return args[args.IndexOf("--model") + 1];
        }
    }

    [Fact]
    public async Task RequestAsync_SendsItsOwnModelAndConversation_NeverTheInstancesConversation()
    {
        var fake = new FakeChatClient();
        fake.EnqueueText("ok");
        fake.EnqueueText("ok");
        var assistant = new Assistant(fake, new ConversationHistory("sys"), LlmTimeouts.Default) { ConversationId = "the-chats-own" };
        await assistant.RequestAsync([new ChatMessage(ChatRole.User, "x")], [], null, CancellationToken.None, modelId: "haiku", conversationId: "side");
        await assistant.RequestAsync([new ChatMessage(ChatRole.User, "x")], [], null, CancellationToken.None);
        Assert.Equal(("haiku", "side"), (fake.Options[0]!.ModelId, fake.Options[0]!.ConversationId));
        Assert.Equal((null, null), (fake.Options[1]!.ModelId, fake.Options[1]!.ConversationId));
    }

    [Fact]
    public async Task AnEphemeralClient_LaunchesPrivate_OutsideAPrivateConversation()
    {
        await using var host = new FakeClaudeServerHost();
        Answer(host, ResultLine(0));
        using var side = Client(host, ephemeral: true);
        var assistant = new Assistant(side, new ConversationHistory("sys"), LlmTimeouts.Default);
        await assistant.RequestAsync([new ChatMessage(ChatRole.System, "sys"), new ChatMessage(ChatRole.User, "x")], [new DraftSkillTool()], null, CancellationToken.None, conversationId: Session);
        var start = Assert.Single(host.Starts);
        Assert.True(start.Launch.Private);
        Assert.False(start.Resume);
        Assert.Equal(DraftSkillTool.AnswerName, Assert.Single(start.Tools).Name);   // its tool over MCP, not a one-shot's none

        await using var other = new FakeClaudeServerHost();
        Answer(other, ResultLine(0));
        using var linked = Client(other);
        await new Assistant(linked, new ConversationHistory("sys"), LlmTimeouts.Default).RequestAsync([new ChatMessage(ChatRole.User, "x")], [], null, CancellationToken.None, conversationId: Session);
        Assert.False(Assert.Single(other.Starts).Launch.Private);   // a bot's or an advisor's launch is unchanged
    }

    [Fact]
    public void ASideAssistant_OnClaudeCode_IsItsOwnPrivateClient_ElseTheSessions()
    {
        var made = new List<(LlmEndpoint Endpoint, ChatClientFor For, FakeChatClient Client)>();
        using var session = new LlmSession(new LlmEndpointProbe(new HttpClient(), TimeSpan.FromMilliseconds(100)), new ContextLengthProbe(new HttpClient(), TimeSpan.FromMilliseconds(100)),
            (endpoint, _, owner) =>
            {
                var client = new FakeChatClient();
                made.Add((endpoint, owner, client));
                return client;
            });
        Assert.True(session.Connect(new AppSettingsData { LlmUrl = "http://localhost:1234" }, new LlmEndpoint(new Uri("http://localhost:1234/v1"), "qwen", "", "test")));
        using (var shared = session.CreateSideAssistant(new ConversationHistory("s")))
        {
            Assert.Null(shared!.ConversationId);
            Assert.Single(made);   // the session's one client
        }

        Assert.False(made[0].Client.Disposed);

        Assert.True(session.Connect(new AppSettingsData { LlmUrl = "claude-code" }, LlmSession.ClaudeCliEndpointOf("opus")));
        var side = session.CreateSideAssistant(new ConversationHistory("s"))!;
        Assert.NotNull(side.ConversationId);
        var own = made[^1];
        Assert.True(own.For.Ephemeral && own.For.Linked);
        side.Dispose();
        Assert.True(own.Client.Disposed);   // its process goes with it
    }

    // ── the Reflection › Profile (Item #7) ────────────────────────────────────

    private static readonly LlmEndpoint Embedded = new(EmbeddedLlm.EmbeddedEndpoint.BaseUrl, "gemma-a", "", "test");
    private static readonly LlmEndpoint Local = new(new Uri("http://localhost:1234/v1"), "qwen3", "", "test");
    private static readonly LlmEndpoint Hosted = new(Llm.Anthropic.ClaudeApi.BaseUrl, "claude-sonnet-4-5", "k", "test");

    [Fact]
    public void TheGpuRule_SkipsOnlyAnotherServerOnThisPc_WhileTheChatIsOnThisPcToo()
    {
        var onLocal = new AppSettingsData { LlmUrl = "http://localhost:1234" };
        var onEmbedded = new AppSettingsData { LlmUrl = "embedded", LlmModel = "gemma-b" };
        var onOtherPc = new AppSettingsData { LlmUrl = "http://192.0.2.10:1234" };
        var onClaude = new AppSettingsData { LlmUrl = "claude-code" };
        var blank = new AppSettingsData { LlmModel = "other" };

        Assert.True(ReflectionProfile.SharesGpu(onLocal, Embedded));      // chat embedded, profile localhost: skipped
        Assert.True(ReflectionProfile.SharesGpu(onEmbedded, Local));      // chat localhost, profile embedded: skipped, the model never starts
        Assert.False(ReflectionProfile.SharesGpu(onEmbedded, Embedded));  // the same server: it uses the loaded model
        Assert.False(ReflectionProfile.SharesGpu(onLocal, Hosted));       // chat hosted: the GPU is free
        Assert.False(ReflectionProfile.SharesGpu(onOtherPc, Local));      // another PC's server
        Assert.False(ReflectionProfile.SharesGpu(onClaude, Local));
        Assert.False(ReflectionProfile.SharesGpu(blank, Local));          // a blank URL borrows the chat's server

        Assert.True(ReflectionProfile.SameServer(null, Local));
        Assert.True(ReflectionProfile.SameServer("http://LOCALHOST:1234/v1", Local));
        Assert.False(ReflectionProfile.SameServer("http://localhost:1235", Local));
        Assert.True(ReflectionProfile.SameServer("embedded", Embedded));

        // Another loopback name for the same port and path is the same server (2026-12-12 review #3): no GPU skip, the loaded model.
        Assert.True(ReflectionProfile.SameServer("http://127.0.0.1:1234/v1", Local));
        Assert.False(ReflectionProfile.SharesGpu(new AppSettingsData { LlmUrl = "http://127.0.0.1:1234" }, Local));
        Assert.True(ReflectionProfile.UsesLoadedModel(new LlmEndpoint(new Uri("http://127.0.0.1:1234/v1"), "qwen3", "", "test"), Local));
        Assert.False(ReflectionProfile.SameServer("http://127.0.0.1:1235/v1", Local));
        Assert.True(ReflectionProfile.SharesGpu(new AppSettingsData { LlmUrl = "http://127.0.0.1:1235" }, Local));
    }

    [Fact]
    public void TheDecision_ReadsTheProfileOnce_AMissingOneIsAReason_TheLoadedOneIsThisProfile()
    {
        var ada = new AppSettingsData { LlmUrl = "claude-code", LlmModel = "haiku", LlmReasoning = "low" };
        AppSettingsData? Read(string name) => name == "ada" ? ada : null;

        Assert.Same(ReflectionTarget.Chat, ReflectionProfile.Decide("", "neon", Read, Local));
        Assert.Same(ReflectionTarget.Chat, ReflectionProfile.Decide("NEON", "neon", Read, Local));   // naming the loaded profile itself
        var target = ReflectionProfile.Decide("ada", "neon", Read, Local);
        Assert.Equal(("ada", null, false), (target.Name, target.Skip, target.OnChatServer));
        Assert.Same(ada, target.Saved);
        var gone = ReflectionProfile.Decide("ghost", "neon", Read, Local);
        Assert.Equal(ReflectionProfile.MissingReason("ghost"), gone.Skip);
        Assert.Equal("the Reflection › Profile ghost no longer exists", gone.Skip);
        var shares = ReflectionProfile.Decide("ada", "neon", _ => new AppSettingsData { LlmUrl = "embedded" }, Local);
        Assert.Equal("ada's server shares this PC's GPU with the chat", shares.Skip);

        // Reflection › Reasoning profile reads the Reflection › Profile's level when one is set.
        var chat = new AppSettingsData { LlmReasoning = "high" };
        Assert.Equal(ReasoningEffort.Low, ReflectionReasoning.Resolve(chat, ada));
        Assert.Equal(ReasoningEffort.High, ReflectionReasoning.Resolve(chat));
        Assert.Equal("ada's: low", ReflectionProfile.ReasoningNote("ada", ada));
    }

    [Fact]
    public void TheRowsNote_SaysTheServerAndModel_TheLoadedModel_OrWhatDiffers()
    {
        var chatSettings = new AppSettingsData { LlmUrl = "http://localhost:1234", LlmReasoning = "medium" };
        Func<AppSettingsData, string?> linked = _ => null;
        Assert.Equal("Claude Code · haiku", ReflectionProfile.Note("ada", new AppSettingsData { LlmUrl = "claude-code", LlmModel = "haiku" }, Local, chatSettings, linked));
        Assert.Equal("ada wants gemma-b; reflections use the loaded qwen3", ReflectionProfile.Note("ada", new AppSettingsData { LlmModel = "gemma-b" }, Local, chatSettings, linked));
        Assert.Equal(ReflectionProfile.SameAsChat, ReflectionProfile.Note("ada", new AppSettingsData { LlmUrl = "http://localhost:1234", LlmReasoning = "medium" }, Local, chatSettings, linked));
        Assert.Equal("same server and model; its own reasoning", ReflectionProfile.Note("ada", new AppSettingsData { LlmReasoning = "low" }, Local, chatSettings, linked));
        Assert.Equal(ReflectionProfile.AnotherServerOnThisPc, ReflectionProfile.Note("ada", new AppSettingsData { LlmUrl = "embedded" }, Local, chatSettings, linked));
        // By the connection's own way with sampling (2026-12-30, the last-15 review's #24), not a local server's.
        var ada = new AppSettingsData { LlmReasoning = "medium", LlmSampling = new() { ["qwen3"] = new() { Temperature = 0.2 } } };
        Assert.Equal("same server and model; its own sampling", ReflectionProfile.Note("ada", ada, Local, chatSettings, linked));
        Assert.Equal(ReflectionProfile.SameAsChat, ReflectionProfile.Note("ada", ada, Local, chatSettings, linked, _ => LlmSampling.Resolve(new AppSettingsData(), "qwen3", local: false)));
        Assert.Equal("not needed: ada runs on another server", ReflectionProfile.YieldNote("ada"));

        Assert.Equal("ada is on Claude Code: your recent turns go to Anthropic.", ReflectionProfile.PrivacyNote("ada", new AppSettingsData { LlmUrl = "claude-code" }, Local));
        Assert.Null(ReflectionProfile.PrivacyNote("ada", new AppSettingsData { LlmUrl = "claude-code" }, Hosted));   // the chat's turns go out already
        Assert.Null(ReflectionProfile.PrivacyNote("ada", new AppSettingsData { LlmUrl = "http://localhost:1234" }, Local));
        // Another company than the chat's still gets the line (2026-12-12 review #12).
        var gemini = new LlmEndpoint(Llm.Hosted.HostedProviders.Gemini.BaseUrl, "gemini-3-flash", "k", "test");
        Assert.Equal("ada is on Claude Code: your recent turns go to Anthropic.", ReflectionProfile.PrivacyNote("ada", new AppSettingsData { LlmUrl = "claude-code" }, gemini));
        Assert.Null(ReflectionProfile.PrivacyNote("ada", new AppSettingsData { LlmUrl = Llm.Anthropic.ClaudeApi.BaseUrl.AbsoluteUri }, new LlmEndpoint(Claude.ClaudeCliEndpoint.BaseUrl, "haiku", "", "test")));
        Assert.Equal(ReflectionProfile.ThisProfile, ReflectionProfile.Value(" ", "neon", missing: false));
        Assert.Equal("ghost (missing)", ReflectionProfile.Value("ghost", "neon", missing: true));
    }

    [Fact]
    public async Task ALink_OnTheChatsLocalServer_TakesTheLoadedModel_AHostedOneItsOwn()
    {
        var made = new List<LlmEndpoint>();
        using var session = new LlmSession(new LlmEndpointProbe(new HttpClient(), TimeSpan.FromMilliseconds(100)), new ContextLengthProbe(new HttpClient(), TimeSpan.FromMilliseconds(100)),
            (endpoint, _) => { made.Add(endpoint); return new FakeChatClient(); });
        Assert.True(session.Connect(new AppSettingsData { LlmUrl = "http://localhost:1234" }, Local));
        var profile = new AppSettingsData { LlmModel = "gemma-b" };
        var (loaded, _) = await session.LinkAsync(profile, BotEmbeddedMode.ParentServer, EmbeddedLlm.ExtraOwner.Advisor, CancellationToken.None, loadedModel: true);
        var (own, _) = await session.LinkAsync(profile, BotEmbeddedMode.ParentServer, EmbeddedLlm.ExtraOwner.Advisor, CancellationToken.None);
        Assert.Equal("qwen3", loaded!.Endpoint.ModelId);
        Assert.Equal("gemma-b", own!.Endpoint.ModelId);
        loaded.Dispose();
        own.Dispose();

        Assert.True(session.Connect(new AppSettingsData(), Hosted));
        var (hosted, _) = await session.LinkAsync(new AppSettingsData { LlmModel = "claude-haiku-4-5" }, BotEmbeddedMode.ParentServer, EmbeddedLlm.ExtraOwner.Advisor, CancellationToken.None, loadedModel: true);
        Assert.Equal("claude-haiku-4-5", hosted!.Endpoint.ModelId);   // a hosted API always gets the profile's own model
        hosted.Dispose();
    }

    [Fact]
    public void AReflectionOnAnotherModel_IsBilledApart_Named()
    {
        var tally = new TokenTally();
        var usage = new TokenUsage(1_000, 200, 1_200, 1, TimeSpan.Zero, TimeSpan.Zero);
        tally.AddLearningApart(usage, 2, "ada", "haiku", "low");
        Assert.Equal((usage, 2), (tally.LearningApart, tally.LearningApartRequests));
        Assert.True(tally.Conversation.IsEmpty);   // not in the chat's own totals
        var run = Assert.Single(tally.LearningApartRuns);
        Assert.Equal(("ada", "haiku", "low"), (run.Name, run.Model, run.Reasoning));
        var lines = UsageText.Lines(tally);
        Assert.Contains(lines, l => l.StartsWith(UsageText.LearningApartLabel.ToLowerInvariant() + ": ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith(UsageText.SubRowIndent + "ada: haiku · low", StringComparison.Ordinal));
    }

    // ── /botchat (Item #1) ──────────────────────────────────────────────────

    [Fact]
    public void AClaudeCodeBot_GetsOneMoreRound_AndItsWrittenCallsTakenOut()
    {
        Assert.Equal(BotChat.ToolIterations(null, image: true, skill: false, memory: false) + 1,
            BotChat.ClaudeCodeToolIterations(BotChat.ToolIterations(null, image: true, skill: false, memory: false)));
        var forms = BotChat.ClaudeCodeWrittenForms([new SaveMemoryTool(new Memory.MemoryStore(Path.Combine(Path.GetTempPath(), "neon-cc-" + Guid.NewGuid().ToString("N") + ".json"))), new DraftSkillTool()], noSkillTool: true);
        Assert.Equal([SaveMemoryTool.ToolName, LoadSkillTool.ToolName], forms.Select(f => f.Name));   // a main-chat tool's form is never caught
    }
}

using System.Net;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The saved LLM servers' pure rules (2026-12-09, the twinkling-stream plan's Item #6): the URL's form, finding and adding an entry, the names,
/// the keys each request carries, the load-time migration of the single key, and discovery with saved servers.
/// </summary>
public sealed class SelfHostedServersTests
{
    [Theory]
    [InlineData("http://192.168.1.101:1234", "http://192.168.1.101:1234/v1")]
    [InlineData("http://192.168.1.101:1234/", "http://192.168.1.101:1234/v1")]
    [InlineData("http://192.168.1.101:1234/v1/", "http://192.168.1.101:1234/v1")]
    [InlineData("http://box:8080/openai", "http://box:8080/openai/v1")]
    [InlineData("HTTP://Box:1234", "http://box:1234/v1")]
    public void Normalize_GivesOneForm(string typed, string expected) =>
        Assert.Equal(expected, SelfHostedServers.Normalize(typed).AbsoluteUri);

    [Fact]
    public void Normalize_AddsTheScheme_OnlyWhenAsked_AndRefusesAnother()
    {
        Assert.Equal("http://192.168.1.101:1234/v1", SelfHostedServers.Normalize("192.168.1.101:1234", addScheme: true).AbsoluteUri);
        Assert.Equal("http://localhost:8000/v1", SelfHostedServers.Normalize("localhost:8000", addScheme: true).AbsoluteUri);
        Assert.Throws<ArgumentException>(() => SelfHostedServers.Normalize("localhost:8000"));
        Assert.Throws<ArgumentException>(() => SelfHostedServers.Normalize("ftp://box:21", addScheme: true));
    }

    [Theory]
    [InlineData("http://box", false)]
    [InlineData("box", false)]
    [InlineData("http://box:80", true)]
    [InlineData("box:1234/v1", true)]
    [InlineData("http://[::1]/v1", false)]
    [InlineData("http://[::1]:8000", true)]
    public void HasPort_IsReadFromTheTypedText(string typed, bool expected) => Assert.Equal(expected, SelfHostedServers.HasPort(typed));

    [Fact]
    public void SearchPorts_AreTheUsualOnes_ThenTheSchemes()
    {
        Assert.Equal([1234, 8000, 30000, 8080, 11434, 8888, 80], SelfHostedServers.SearchPorts(new Uri("http://box/v1")));
        Assert.Equal(443, SelfHostedServers.SearchPorts(new Uri("https://box/v1"))[^1]);
    }

    [Fact]
    public async Task FindPorts_ReturnsTheAnsweringOnes_InOrder()
    {
        var answering = new HashSet<int> { 8000, 80 };
        var found = await SelfHostedServers.FindPortsAsync(new Uri("http://box/v1"),
            (url, _) => Task.FromResult(answering.Contains(url.Port) ? new ProbeResult(true, ["m"], "1 chat model") : ProbeResult.Missing("refused")), CancellationToken.None);
        Assert.Equal([8000, 80], found.Select(f => f.Url.Port));
    }

    [Fact]
    public void Sentinels_AreNeverSelfHosted_NorAdded()
    {
        Assert.False(SelfHostedServers.IsSelfHosted(EmbeddedLlm.EmbeddedEndpoint.BaseUrl));
        Assert.False(SelfHostedServers.IsSelfHosted(Claude.ClaudeCliEndpoint.BaseUrl));
        Assert.False(SelfHostedServers.IsSelfHosted(Docker.DockerEndpoint.BaseUrl("vllm")));
        Assert.False(SelfHostedServers.IsSelfHosted(Llm.Anthropic.ClaudeApi.BaseUrl));
        Assert.False(SelfHostedServers.IsSelfHosted(Llm.OpenAIPlatform.OpenAIApi.BaseUrl));
        Assert.False(SelfHostedServers.IsSelfHosted("embedded"));
        Assert.False(SelfHostedServers.IsSelfHosted("docker:vllm"));
        Assert.False(SelfHostedServers.IsSelfHosted(""));
        Assert.True(SelfHostedServers.IsSelfHosted("http://10.0.0.5:8000"));
        Assert.Null(SelfHostedServers.Added(null, EmbeddedLlm.EmbeddedEndpoint.BaseUrl));
        Assert.Null(SelfHostedServers.Added(null, Docker.DockerEndpoint.BaseUrl("vllm")));
    }

    [Fact]
    public void Added_JoinsOnce_ByNormalizedUrl_AndTakesAKeyOnlyWhenGiven()
    {
        var list = SelfHostedServers.Added(null, new Uri("http://Box:1234"))!;
        Assert.Equal([new SelfHostedServer("http://box:1234/v1")], list);
        Assert.Null(SelfHostedServers.Added(list, new Uri("http://box:1234/v1/")));   // already there
        var keyed = SelfHostedServers.Added([new("http://box:1234/v1", "gaming PC")], new Uri("http://box:1234"), "dpapi:k")!;
        Assert.Equal(new SelfHostedServer("http://box:1234/v1", "gaming PC", "dpapi:k"), Assert.Single(keyed));
        Assert.Same(keyed[0], SelfHostedServers.Find(keyed, "http://box:1234/v1"));
        Assert.Same(keyed[0], SelfHostedServers.Find(keyed, "http://box:1234"));   // /server http://x:1234 finds the saved entry
    }

    [Fact]
    public void KeyedDocker_IsAKeyOnlyEntry_FoundByTheContainer()
    {
        var list = SelfHostedServers.KeyedDocker(null, "vllm", "dpapi:d");
        Assert.Equal(new SelfHostedServer("docker:vllm", ApiKey: "dpapi:d"), Assert.Single(list));
        Assert.Same(list[0], SelfHostedServers.Find(list, Docker.DockerEndpoint.BaseUrl("vllm")));
        Assert.Null(SelfHostedServers.Find(list, Docker.DockerEndpoint.BaseUrl("sglang")));
        Assert.True(SelfHostedServers.IsDockerEntry(list[0]));
    }

    [Fact]
    public void Names_FollowTheirRules()
    {
        var list = new List<SelfHostedServer> { new("http://a:1/v1", "gaming PC"), new("http://b:2/v1") };
        Assert.Equal("gaming PC", SelfHostedServers.TrimName("  gaming PC  "));
        Assert.Null(SelfHostedServers.TrimName("   "));
        Assert.Null(SelfHostedServers.NameProblem(new string('x', 32), list, null));
        Assert.Equal(LlmServerText.NameTooLong(32), SelfHostedServers.NameProblem(new string('x', 33), list, null));
        Assert.Equal(LlmServerText.NameHasControl, SelfHostedServers.NameProblem("a\tb", list, null));
        Assert.Equal(LlmServerText.NameHasControl, SelfHostedServers.NameProblem("evil‮name", list, null));
        Assert.Equal(LlmServerText.NameHasControl, SelfHostedServers.NameProblem("zero​width", list, null));
        Assert.Null(SelfHostedServers.NameProblem("👩‍💻 box", list, null));   // a ZWJ inside an emoji sequence
        Assert.Equal(LlmServerText.NameTaken("Gaming pc"), SelfHostedServers.NameProblem("Gaming pc", list, null));
        Assert.Null(SelfHostedServers.NameProblem("gaming PC", list, list[0]));   // renaming an entry to its own name
        foreach (string reserved in new[] { "Anthropic API", "openai api", "Claude Code", "Docker", "embedded", "endpoint", "Self-hosted" })
        {
            Assert.Equal(LlmServerText.NameReserved(reserved), SelfHostedServers.NameProblem(reserved, list, null));
        }

        foreach (string port in LlmServer.PortNames.Values)
        {
            Assert.Null(SelfHostedServers.NameProblem(port, list, null));   // naming a server for what it really is
        }
    }

    [Fact]
    public void ASavedName_WinsForASelfHostedUrl_Only()
    {
        var url = new Uri("http://192.168.1.111:1234/v1");
        Assert.Equal("SGLang", LlmServer.NameFor(url, "organization_owner", "SGLang"));
        Assert.Equal("LM Studio", LlmServer.NameFor(url, null));
        Assert.Equal(Llm.Anthropic.ClaudeApi.ServerName, LlmServer.NameFor(Llm.Anthropic.ClaudeApi.BaseUrl, null, "mine"));
    }

    /// <summary>
    /// The name column widens to fit (2026-12-10, the user's pick; cut to 15 cells from 2026-12-09): a section's names show whole, two cells before their
    /// URL, every URL of the section in one column; 15 stays the floor; another section's URLs don't move.
    /// </summary>
    [Fact]
    public void ServerLabels_ShowALongNameWhole_AndItsSectionsUrlsLineUp()
    {
        static LlmServer Row(string name, int port = 1234) => new(new Uri("http://127.0.0.1:" + port + "/v1"), name, new ProbeResult(true, ["m"], "1 chat model"));
        static string Plain(string markup) => Spectre.Console.Markup.Remove(markup);
        static int UrlAt(string label) => UI.TextCells.Width(label[..label.IndexOf("http", StringComparison.Ordinal)]);
        string longName = new('n', 32);
        const string Wide = "サーバーのなまえです";
        var openAi = new LlmServer(Llm.Anthropic.ClaudeApi.BaseUrl, Llm.Anthropic.ClaudeApi.ServerName, new ProbeResult(true, ["m"], "1 chat model"));
        var labels = SettingsMenu.ServerLabels([Row("LM Studio"), Row(longName, 1235), Row(Wide, 1236), Row("LM Studio (remote)", 1237), openAi], headed: true).Select(Plain).ToList();

        Assert.StartsWith(longName + "  http", labels[1], StringComparison.Ordinal);
        Assert.Contains(Wide, labels[2], StringComparison.Ordinal);
        Assert.Contains("LM Studio (remote)", labels[3], StringComparison.Ordinal);
        Assert.All(labels.Take(4), l => Assert.Equal(UrlAt(labels[1]), UrlAt(l)));
        Assert.DoesNotContain(labels, l => l.Contains('…', StringComparison.Ordinal));
        Assert.Equal(SettingsMenu.ServerNameWidth, UrlAt(labels[4]));   // Frontier, headed: its own column, untouched

        // 15 stays the floor: short names pad to it, as before.
        Assert.StartsWith("LM Studio".PadRight(SettingsMenu.ServerNameWidth) + "http", Plain(SettingsMenu.ServerLabels([Row("LM Studio")])[0]), StringComparison.Ordinal);
        // The bare form widens for its own name; the renderer's guard still cuts a name past the column it's given.
        Assert.StartsWith(longName + "  http", Plain(SettingsMenu.ServerLabel(Row(longName))), StringComparison.Ordinal);
        Assert.StartsWith("nnnnnnn…  http", Plain(SettingsMenu.ServerLabel(Row(longName), 0, 0, nameWidth: 10)), StringComparison.Ordinal);
        Assert.Contains("[[red]]x[[/]]", SettingsMenu.ServerLabel(Row("[red]x[/]")));
    }

    [Fact]
    public void ANeedsKeyRow_SaysSo_AndTheFooterSaysKeyAndSaved()
    {
        var server = new LlmServer(new Uri("http://10.0.0.5:8000/v1"), "vLLM", new ProbeResult(true, [], "401 on /v1/models; the server wants a key") { NeedsKey = true });
        Assert.Contains(LlmServerText.NeedsKeyDetail, SettingsMenu.ServerLabel(server));
        var footer = SettingsMenu.ServerFooter(server, [new("http://10.0.0.5:8000/v1", ApiKey: "dpapi:k")]);
        Assert.Equal("401 on /v1/models; the server wants a key · key set · saved", footer.Last);
        Assert.Equal("401 on /v1/models; the server wants a key · no key · not saved", SettingsMenu.ServerFooter(server, []).Last);
    }

    // ── keys ────────────────────────────────────────────────────────────────

    [Fact]
    public void ApiKeys_EachServerItsOwn_TheVariableOnlyForTheServerInUse()
    {
        var data = new AppSettingsData
        {
            LlmUrl = "http://10.0.0.5:8000",
            LlmServers = [new("http://10.0.0.5:8000/v1", ApiKey: "vllm-key"), new("http://10.0.0.6:1234/v1", ApiKey: "studio-key"), new("docker:sglang", ApiKey: "docker-key")],
            AnthropicApiKey = "claude-key",
        };
        Assert.Equal("vllm-key", ApiKeys.For(data, new Uri("http://10.0.0.5:8000/v1")));
        Assert.Equal("studio-key", ApiKeys.For(data, new Uri("http://10.0.0.6:1234/v1")));
        Assert.Equal("docker-key", ApiKeys.For(data, Docker.DockerEndpoint.BaseUrl("sglang")));
        Assert.Equal(LlmEndpoint.DefaultApiKey, ApiKeys.For(data, new Uri("http://10.0.0.7:1234/v1")));   // a scanned server: the placeholder
        Assert.Equal("claude-key", ApiKeys.For(data, Llm.Anthropic.ClaudeApi.BaseUrl));

        data.LlmApiKey = "from-the-variable";
        Assert.Equal("from-the-variable", ApiKeys.For(data, new Uri("http://10.0.0.5:8000/v1")));   // the server in use
        Assert.Equal("studio-key", ApiKeys.For(data, new Uri("http://10.0.0.6:1234/v1")));
        Assert.Equal(LlmEndpoint.DefaultApiKey, ApiKeys.For(data, new Uri("http://10.0.0.7:1234/v1")));   // never another host
        Assert.Equal("claude-key", ApiKeys.For(data, Llm.Anthropic.ClaudeApi.BaseUrl));
    }

    // ── the migration ───────────────────────────────────────────────────────

    [Fact]
    public void Upgrade_MovesTheKey_OntoTheUrlsEntry_StillAsStored()
    {
        var data = new AppSettingsData { LlmUrl = "http://192.168.1.101:1234", LlmApiKey = "dpapi:abc" };
        Assert.True(LlmServersUpgrade.Apply(data));
        Assert.Equal(new SelfHostedServer("http://192.168.1.101:1234/v1", ApiKey: "dpapi:abc"), Assert.Single(data.LlmServers!));
        Assert.Equal(LlmEndpoint.DefaultApiKey, data.LlmApiKey);
        Assert.False(LlmServersUpgrade.Apply(data));   // idempotent
    }

    [Fact]
    public void Upgrade_ADockerUrl_KeysItsContainer_AndNoSelfHostedUrl_HoldsItPending()
    {
        var docker = new AppSettingsData { LlmUrl = "docker:vllm", LlmApiKey = "k" };
        LlmServersUpgrade.Apply(docker);
        Assert.Equal(new SelfHostedServer("docker:vllm", ApiKey: "k"), Assert.Single(docker.LlmServers!));

        var embedded = new AppSettingsData { LlmUrl = "embedded", LlmApiKey = "k" };
        LlmServersUpgrade.Apply(embedded);
        Assert.Null(embedded.LlmServers);
        Assert.Equal("k", embedded.LlmServersPendingKey);

        // Accepted by a server (2026-12-10, review #28, #68): the server added with it, the pending key cleared, in one write.
        LlmServersUpgrade.Accept(embedded, new Uri("http://10.0.0.5:8000"), "k");
        Assert.Equal("k", Assert.Single(embedded.LlmServers!).ApiKey);
        Assert.Equal("", embedded.LlmServersPendingKey);
    }

    /// <summary>
    /// The variable reaches the server a blank Model › Server settles on, and only it (2026-12-10, review #36); two spellings of one server are the same
    /// server (review #51).
    /// </summary>
    [Fact]
    public void TheVariable_ReachesTheChosenServer_WhenLlmUrlIsBlank_AndNoScanProbe()
    {
        var data = new AppSettingsData { LlmUrl = "", LlmApiKey = "secret" };
        var url = new Uri("http://10.0.0.5:8000/v1");
        Assert.Equal(LlmEndpoint.DefaultApiKey, ApiKeys.For(data, url));
        Assert.Equal("secret", ApiKeys.For(data, url, chosen: true));
        Assert.Equal(LlmEndpoint.DefaultApiKey, ApiKeys.For(new AppSettingsData { LlmUrl = "http://10.0.0.9:8000/v1", LlmApiKey = "secret" }, url, chosen: true));
        Assert.True(ApiKeys.VariableSet(data));
        Assert.False(ApiKeys.VariableSet(new AppSettingsData { LlmApiKey = LlmEndpoint.DefaultApiKey }));

        Assert.True(ApiKeys.SameServer("http://10.0.0.5:8000", "http://10.0.0.5:8000/v1/"));
        Assert.False(ApiKeys.SameServer("http://10.0.0.5:8000", "http://10.0.0.6:8000/v1"));
    }

    /// <summary>
    /// The keys copy keeps the target's server keys the source lacks and adds only keyed servers, a name the target uses left off; the pending key
    /// travels only when the source has one; the servers copy drops a kept server's name the source took (2026-12-10, review #19, #54).
    /// </summary>
    [Fact]
    public void TheKeysCopy_KeepsTheTargetsKeys_AndAddsOnlyKeyedServers()
    {
        List<SelfHostedServer> from = [new("http://a:8000/v1", Name: "gpu", ApiKey: "ka"), new("http://b:8000/v1", Name: "nokey"), new("http://c:8000/v1", Name: "home", ApiKey: "kc")];
        List<SelfHostedServer> to = [new("http://a:8000/v1", ApiKey: "ta"), new("http://d:8000/v1", Name: "home", ApiKey: "td"), new("http://b:8000/v1", ApiKey: "tb")];

        var merged = ChatScreen.MergedServerKeys(from, to)!;

        Assert.Equal(["http://a:8000/v1", "http://d:8000/v1", "http://b:8000/v1", "http://c:8000/v1"], merged.Select(e => e.Url));
        Assert.Equal(["ka", "td", "tb", "kc"], merged.Select(e => e.ApiKey));
        Assert.Null(merged[3].Name);   // "home" is the target's d

        var target = new AppSettingsData { LlmServersPendingKey = "kept" };
        ChatScreen.CopyKeys(new AppSettingsData(), target);
        Assert.Equal("kept", target.LlmServersPendingKey);

        var servers = ChatScreen.ServersWithoutSourceKeys([new("http://a:8000/v1", Name: "home")], [new("http://d:8000/v1", Name: "home", ApiKey: "td")])!;
        Assert.Equal(new (string?, string?)[] { ("home", null), (null, "td") }, servers.Select(e => (e.Name, e.ApiKey)));
    }

    /// <summary>The first usable server: one that answered without wanting a key beats a saved silent one and a keyed one before it (2026-12-10, review #2, #47).</summary>
    [Fact]
    public void FirstUsable_PrefersAnAnswerWithoutAKey()
    {
        var silent = LlmServer.From(new Uri("http://10.0.0.1:8000/v1"), ProbeResult.Missing("no"), "saved");
        var keyed = LlmServer.From(new Uri("http://10.0.0.2:8000/v1"), new ProbeResult(true, [], "401") { NeedsKey = true }, null);
        var open = LlmServer.From(new Uri("http://localhost:1234/v1"), new ProbeResult(true, ["m"], "1 model"), null);

        Assert.Same(open, LlmEndpointProbe.FirstUsable([silent, keyed, open]));
        Assert.Same(keyed, LlmEndpointProbe.FirstUsable([silent, keyed]));
        Assert.Null(LlmEndpointProbe.FirstUsable([silent]));
    }

    [Fact]
    public void Upgrade_LeavesThePlaceholder_AndAnEntrysOwnKey()
    {
        var data = new AppSettingsData { LlmUrl = "http://10.0.0.5:8000/v1" };
        Assert.False(LlmServersUpgrade.Apply(data));
        Assert.Null(data.LlmServers);

        var keyed = new AppSettingsData { LlmUrl = "http://10.0.0.5:8000/v1", LlmApiKey = "old", LlmServers = [new("http://10.0.0.5:8000/v1", ApiKey: "own")] };
        LlmServersUpgrade.Apply(keyed);
        Assert.Equal("own", Assert.Single(keyed.LlmServers!).ApiKey);
    }

    [Fact]
    public void ProtectAtRest_EncryptsAnEntrysPlainKey()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var data = new AppSettingsData { LlmServers = [new("http://10.0.0.5:8000/v1", ApiKey: "sk-plain"), new("http://10.0.0.6:1234/v1")], LlmServersPendingKey = "sk-pending" };
        Assert.True(SettingsSecrets.ProtectAtRest(data));
        Assert.True(Sql.WindowsCredentials.IsProtected(data.LlmServers[0].ApiKey!));
        Assert.Equal("sk-plain", SettingsSecrets.Reveal(data.LlmServers[0].ApiKey));
        Assert.Null(data.LlmServers[1].ApiKey);
        Assert.Equal("sk-pending", SettingsSecrets.Reveal(data.LlmServersPendingKey));
        Assert.False(SettingsSecrets.ProtectAtRest(data));
    }

    [Fact]
    public void TheVariablesHelp_SaysItSetsTheKeyOfTheServerInUse()
    {
        string answer = Help.HelpStartup.Variable(EnvironmentOverrides.LlmApiKeyVariable, windows: true, mac: false);
        Assert.Contains(Help.HelpStartup.LlmApiKeyHeading, answer);
        Assert.Contains("Setting: " + LlmServerText.ListName, answer);
    }

    // ── discovery with saved servers ───────────────────────────────────────

    private static (StubHttpMessageHandler Stub, LlmEndpointProbe Probe) Probe()
    {
        var stub = new StubHttpMessageHandler();
        return (stub, new LlmEndpointProbe(new HttpClient(stub), TimeSpan.FromMilliseconds(500)));
    }

    [Fact]
    public async Task Discover_SendsASavedServerItsKey_AndOthersThePlaceholder()
    {
        var (stub, probe) = Probe();
        stub.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("a"));
        stub.Map("http://10.0.0.5:8000/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("b"));
        var data = new AppSettingsData { LlmServers = [new("http://10.0.0.5:8000/v1", "vLLM box", "saved-key")] };

        var servers = await probe.DiscoverAllAsync(url => ApiKeys.For(data, url), extra: null, ScanScope.Local, CancellationToken.None, data.LlmServers);

        Assert.Equal(["vLLM box", "LM Studio"], servers.Select(s => s.Name));   // saved first, its name
        Assert.Equal("Bearer saved-key", stub.Requests.Single(r => r.Uri.Host == "10.0.0.5").Authorization);
        Assert.All(stub.Requests.Where(r => r.Uri.Host != "10.0.0.5"), r => Assert.Equal("Bearer empty", r.Authorization));
    }

    [Fact]
    public async Task Discover_ASilentSavedServer_StaysAsAMissingRow_EvenWithTheScanOff()
    {
        var (_, probe) = Probe();
        IReadOnlyList<SelfHostedServer> saved = [new("http://10.0.0.5:8000/v1")];
        var servers = await probe.DiscoverAllAsync(_ => "empty", extra: null, ScanScope.Disabled, CancellationToken.None, saved);
        var row = Assert.Single(servers);
        Assert.False(row.Result.Exists);
    }

    [Fact]
    public async Task Discover_ASavedLocalhost_StandsForTheScansLoopbackRow()
    {
        var (stub, probe) = Probe();
        stub.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("a"));
        stub.Map("http://localhost:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("a"));
        IReadOnlyList<SelfHostedServer> saved = [new("http://localhost:1234/v1", "studio")];
        var servers = await probe.DiscoverAllAsync(_ => "empty", extra: null, ScanScope.Local, CancellationToken.None, saved);
        Assert.Equal("http://localhost:1234/v1", Assert.Single(servers).BaseUrl.AbsoluteUri);
    }

    /// <summary>
    /// A loopback find on a saved loopback entry's port and path is that entry (2026-12-11: one rule for the probe's merge and <c>Saved servers</c>' scan
    /// rows); another port, another path, a host off this machine or a Docker entry is not. (A saved loopback server under the <c>lan</c> scan, left
    /// unasked, went with the scan setting.)
    /// </summary>
    [Fact]
    public void LoopbackTwin_IsTheSamePortAndPath_OnThisMachine()
    {
        IReadOnlyList<SelfHostedServer> saved = [new("http://localhost:1234/v1", "studio"), new("docker:vllm_b", ApiKey: "k")];
        Assert.True(SelfHostedServers.LoopbackTwin(saved, new Uri("http://127.0.0.1:1234/v1")));
        Assert.False(SelfHostedServers.LoopbackTwin(saved, new Uri("http://127.0.0.1:8000/v1")));
        Assert.False(SelfHostedServers.LoopbackTwin(saved, new Uri("http://127.0.0.1:1234/api/v1")));
        Assert.False(SelfHostedServers.LoopbackTwin(saved, new Uri("http://10.0.0.5:1234/v1")));
        Assert.False(SelfHostedServers.LoopbackTwin(null, new Uri("http://127.0.0.1:1234/v1")));
    }

    [Fact]
    public async Task AServerWantingAKey_IsFlagged()
    {
        var (stub, probe) = Probe();
        stub.Map("http://10.0.0.5:8000/v1/models", HttpStatusCode.Unauthorized, "");
        var result = await probe.ProbeAsync(new Uri("http://10.0.0.5:8000/v1"), "empty", CancellationToken.None);
        Assert.True(result.Exists);
        Assert.True(result.NeedsKey);
    }
}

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
        foreach (string reserved in new[] { "Anthropic API", "openai api", "Claude Code", "Docker", "embedded", "self-hosted" })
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

    [Fact]
    public void ServerLabel_CutsALongName_To15Cells_AndTheUrlStaysPut()
    {
        string studio = SettingsMenu.ServerLabel(new LlmServer(new Uri("http://127.0.0.1:1234/v1"), "LM Studio", new ProbeResult(true, ["m"], "1 chat model")));
        string longName = SettingsMenu.ServerLabel(new LlmServer(new Uri("http://127.0.0.1:1234/v1"), new string('n', 32), new ProbeResult(true, ["m"], "1 chat model")));
        string wide = SettingsMenu.ServerLabel(new LlmServer(new Uri("http://127.0.0.1:1234/v1"), "サーバーのなまえです", new ProbeResult(true, ["m"], "1 chat model")));
        int at = studio.IndexOf("http", StringComparison.Ordinal);
        Assert.Equal(at, longName.IndexOf("http", StringComparison.Ordinal));
        Assert.Contains(new string('n', 14) + "…", longName);
        Assert.Contains("…", wide);
        Assert.Contains("[[red]]x[[/]]", SettingsMenu.ServerLabel(new LlmServer(new Uri("http://127.0.0.1:1234/v1"), "[red]x[/]", new ProbeResult(true, ["m"], "1 chat model"))));
    }

    [Fact]
    public void ANeedsKeyRow_SaysSo_AndTheFooterSaysKeyAndSaved()
    {
        var server = new LlmServer(new Uri("http://10.0.0.5:8000/v1"), "vLLM", new ProbeResult(true, [], "401 on /v1/models; the server wants a key") { NeedsKey = true });
        Assert.Contains(LlmServerText.NeedsKeyDetail, SettingsMenu.ServerLabel(server));
        var footer = SettingsMenu.ServerFooter(server, [new("http://10.0.0.5:8000/v1", ApiKey: "dpapi:k")]);
        Assert.Equal("401 on /v1/models; the server wants a key · key set · saved", footer.Last);
        Assert.Equal("401 on /v1/models; the server wants a key · no key · found by the scan", SettingsMenu.ServerFooter(server, []).Last);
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

        embedded.LlmServers = [new("http://10.0.0.5:8000/v1")];
        Assert.True(LlmServersUpgrade.TakePending(embedded, new Uri("http://10.0.0.5:8000")));
        Assert.Equal("k", Assert.Single(embedded.LlmServers).ApiKey);
        Assert.Equal("", embedded.LlmServersPendingKey);
        Assert.False(LlmServersUpgrade.TakePending(embedded, new Uri("http://10.0.0.5:8000")));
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

    [Fact]
    public async Task Discover_ASavedLoopback_UnderRemote_IsNotAsked()
    {
        var (stub, probe) = Probe();
        IReadOnlyList<SelfHostedServer> saved = [new("http://127.0.0.1:1234/v1")];
        var servers = await probe.DiscoverAllAsync(_ => "empty", extra: null, ScanScope.Remote, CancellationToken.None, saved);
        Assert.DoesNotContain(stub.Requests, r => r.Uri.IsLoopback);
        Assert.Equal(LlmServerText.LoopbackOffUnderLan, servers.Single(s => s.BaseUrl.IsLoopback).Result.Detail);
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

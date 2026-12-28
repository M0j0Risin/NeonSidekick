using System.Net;
using NeonSidekick.App;
using NeonSidekick.Bench;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary><c>/bench missing</c> headless (2026-12-28).</summary>
public partial class SidekickAppTests
{
    [WindowsFact]
    public async Task Headless_BenchMissing_RunsUnasked_AFailedLoadIsAnError_AndTheNextMessageGoesToTheRunsOwnModel()
    {
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:59999/props", HttpStatusCode.OK, "{\"default_generation_settings\":{\"n_ctx\":32768}}");
        var embedded = new FakeEmbeddedLlm().Installed("gemma-4-e2b");
        embedded.ReasoningLevels = new EmbeddedReasoningLevels(_settings.ProfileDirectory);
        embedded.ReasoningLevels.Save(embedded.Catalog.Single(m => m.Id == "gemma-4-e2b"), new TemplateEfforts([], [], TemplateThinking.Switch));
        _settings.Update(d => { d.EmbeddedLlmServer = true; d.LlmUrl = "http://127.0.0.1:1234/v1"; d.LlmModel = "llama"; d.LlmServers = []; });
        var clients = new List<(LlmEndpoint Endpoint, EndlessChatClient Client)>();
        Microsoft.Extensions.AI.IChatClient Chat(LlmEndpoint endpoint, LlmTimeouts _)
        {
            var client = new EndlessChatClient();
            clients.Add((endpoint, client));
            return client;
        }

        string output = await Headless("/bench missing\nhello there\n", chat: Chat, embeddedLlm: () => embedded);

        Assert.Contains("[notice] 2 runs on 1 model.", output);
        Assert.Contains("[notice] Embedded › gemma-4-e2b: none, on", output);
        Assert.Contains("[notice] 1 of 2 · gemma-4-e2b · none", output);
        Assert.Contains("[notice] ✓ mind — ", output);
        Assert.Equal(2, new BenchHistory(_settings.ProfileDirectory).Runs().Count(BenchMissing.IsFull));
        Assert.Contains(clients[^1].Client.Requests, r => r.Text.Contains("hello there", StringComparison.Ordinal));
        Assert.Equal(1234, clients[^1].Endpoint.BaseUrl.Port);

        embedded.StartFailure = "out of memory";
        new BenchHistory(_settings.ProfileDirectory).Remove(_ => true, out _);
        output = await Headless("/bench missing\n", chat: Chat, embeddedLlm: () => embedded, exitCode: SidekickApp.HeadlessFailedExitCode);
        Assert.Contains("[error] gemma-4-e2b didn't load", output);
    }
}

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

    /// <summary>
    /// Containers that ran before a headless batch (2026-12-30, the review's #1, #10, #25): started again after it, and after a Ctrl+C under it too, whose
    /// own model goes.
    /// </summary>
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Headless_BenchMissing_ContainersThatRanBefore_ComeBack_AfterCtrlCToo(bool ctrlC)
    {
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:59999/props", HttpStatusCode.OK, "{\"default_generation_settings\":{\"n_ctx\":32768}}");
        var embedded = new FakeEmbeddedLlm().Installed("gemma-4-e2b");
        var docker = new FakeDockerServers { List = new Docker.DockerServerList([ChatScreenTests.RunningBox("sglang_a", 30000), ChatScreenTests.RunningBox("vllm_b", 8000)], [], null) };
        _settings.Update(d =>
        {
            (d.EmbeddedLlmServer, d.LlmOneLocalModel, d.LlmUrl, d.LlmModel, d.LlmServers) = (true, false, "http://127.0.0.1:1234/v1", "llama", []);
            (d.DockerServers, d.DockerServerContainers) = (true, ["sglang_a", "vllm_b"]);
        });
        using var cts = new CancellationTokenSource();
        var client = new EndlessChatClient
        {
            Before = (_, _) =>
            {
                if (ctrlC && embedded.Running is not null)
                {
                    cts.Cancel();
                }

                return Task.CompletedTask;
            },
        };
        var stdout = new StringWriter();
        var app = App(stdin: new StringReader("/bench missing\n"), stdout: stdout, chat: (_, _) => { client.ReasoningChoices = null; return client; }, embeddedLlm: () => embedded, dockerServers: () => docker);

        await app.RunAsync(SidekickOptions.None with { Headless = true }, cts.Token);

        Assert.NotEmpty(embedded.Starts);
        Assert.Null(embedded.Running);
        Assert.Equal((true, true), (docker.IsRunning("sglang_a"), docker.IsRunning("vllm_b")));
        Assert.Contains("[notice] Started again", stdout.ToString());
    }

    /// <summary>The saved runs' file held by another program (2026-12-30, the review's #12): an error, for the batch, an export and a forget alike.</summary>
    [WindowsFact]
    public async Task Headless_Bench_AHeldFile_IsAnError_NeverNoneSaved()
    {
        ServerOn1234("llama");
        var history = new BenchHistory(_settings.ProfileDirectory);
        history.Append(BenchMissingTests.Full("llama", "low"));
        string output;
        using (new FileStream(history.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            output = await Headless("/bench missing\n/bench export\n/bench forget all\n", exitCode: SidekickApp.HeadlessFailedExitCode);
        }

        Assert.Equal(3, output.Split("[error] Couldn't read the saved bench runs: ").Length - 1);
        Assert.DoesNotContain(BenchText.NoneSaved, output);
        Assert.Single(history.Runs());
    }
}

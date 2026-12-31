using System.Net;
using NeonSidekick.App;
using NeonSidekick.Bench;
using NeonSidekick.Docker;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>/bench missing</c> on the screen (2026-12-28): the checklist, the batch, and the profile's own model again after it. Its rules are <see cref="BenchMissingTests"/>'.</summary>
public partial class ChatScreenTests
{
    private readonly EndlessChatClient _endless = new();

    /// <summary>Two embedded models installed, each thinking on or off, the screen on a pane; the profile on <paramref name="url"/> and <paramref name="model"/>.</summary>
    private FakeEmbeddedLlm UseBenchModels(string url = "http://127.0.0.1:1234/v1", string model = "llama", FakeDockerServers? docker = null)
    {
        UsePane();
        var embedded = new FakeEmbeddedLlm().Installed("gemma-4-e2b", "gemma-4-e4b-qat");
        embedded.ReasoningLevels = new EmbeddedReasoningLevels(_settings.ProfileDirectory);
        foreach (string id in new[] { "gemma-4-e2b", "gemma-4-e4b-qat" })
        {
            embedded.ReasoningLevels.Save(embedded.Catalog.Single(m => m.Id == id), new TemplateEfforts([], [], TemplateThinking.Switch));
        }

        UseEmbedded(embedded);
        _session.Dispose();
        _session = new LlmSession(new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)), new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (endpoint, _) => { _endpoints.Add(endpoint); _endless.ReasoningChoices = null; return _endless; }, _time, embedded: embedded, dockerServers: docker);
        _settings.Update(d => { d.TtsOutput = false; d.EmbeddedLlmServer = true; d.LlmUrl = url; d.LlmModel = model; d.LlmReasoning = "high"; d.LlmServers = []; });
        if (docker is not null)
        {
            _settings.Update(d => { d.DockerServers = true; d.DockerServerContainers = [.. docker.List.Chosen.Select(c => c.Name)]; });
        }

        return embedded;
    }

    /// <summary>A container as the engine lists it, running on <paramref name="port"/>.</summary>
    internal static DockerContainer RunningBox(string name, int port) =>
        new("id-" + name, name, "vllm/vllm-openai:latest", "sha", "running", "Up", 0, [new DockerPort("0.0.0.0", port, port, "tcp")], new Dictionary<string, string>(), [], []);

    /// <summary>Two containers started by hand before the batch.</summary>
    private static FakeDockerServers TwoRunningBoxes() => new() { List = new DockerServerList([RunningBox("sglang_a", 30000), RunningBox("vllm_b", 8000)], [], null) };

    private static (bool A, bool B) BoxesRun(FakeDockerServers docker) => (docker.IsRunning("sglang_a"), docker.IsRunning("vllm_b"));

    /// <summary>
    /// The containers that ran before the batch come back after it (2026-12-30, the review's #1 and #25): it stops each for the next model. They are still
    /// nobody's of this run, so <c>Docker containers stop on exit</c> leaves them.
    /// </summary>
    [WindowsFact]
    public async Task BenchMissing_ContainersThatRanBefore_AreStartedAgain_AndStayTheUsers()
    {
        var docker = TwoRunningBoxes();
        UseBenchModels(docker: docker);
        _settings.Update(d => { d.LlmOneLocalModel = false; d.DockerServerStopOnExit = true; });
        IReadOnlyList<string>? kept = null;
        StepsWhenIdle(input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); }, input => { kept = _session.DockerRunning; PushLine(input, "/exit"); });

        string output = await RunAsync();

        Assert.Contains(SavedBenchRuns(), r => r.ContainerId is not null);
        Assert.Equal((true, true), BoxesRun(docker));
        Assert.Contains("Started again", output);
        Assert.Equal([], kept);
        Assert.Equal(1234, _session.Endpoint?.BaseUrl.Port);
    }

    /// <summary>With <c>One local model</c> on, connecting the profile's own model would stop them anyway: they stay stopped.</summary>
    [WindowsFact]
    public async Task BenchMissing_ContainersTheProfilesOwnConnectWouldStop_StayStopped()
    {
        var docker = TwoRunningBoxes();
        UseBenchModels(docker: docker);
        StepsWhenIdle(input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); }, Line("/exit"));

        await RunAsync();

        Assert.Equal((false, false), BoxesRun(docker));
    }

    /// <summary>
    /// The profile's server is a container by its typed address: started before the reconnect, which would find nobody there. After the kill switch too:
    /// that connect is still made, and nothing else comes back.
    /// </summary>
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BenchMissing_AContainerAtTheProfilesTypedAddress_IsUpBeforeTheReconnect(bool kill)
    {
        var docker = TwoRunningBoxes();
        _http.Map("http://127.0.0.1:30000/v1/models", (_, _) => docker.IsRunning("sglang_a")
            ? Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"data\":[{\"id\":\"sglang-model\",\"owned_by\":\"sglang\",\"max_model_len\":32768}]}")) : throw new HttpRequestException("refused"));
        var embedded = UseBenchModels("http://127.0.0.1:30000/v1", "sglang-model", docker);
        bool killed = false;
        _endless.Before = async (_, token) =>
        {
            if (kill && !killed && embedded.Running is not null)
            {
                killed = true;
                _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z), Keys.CtrlAlt(ConsoleKey.Z));
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        StepsWhenIdle(input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); }, Line("/exit"));

        await RunAsync();

        Assert.Equal(kill, killed);
        Assert.NotEmpty(embedded.Starts);
        Assert.Equal((true, false), BoxesRun(docker));
        Assert.Equal(30000, _session.Endpoint?.BaseUrl.Port);
        Assert.NotNull(_session.Assistant);
        Assert.NotEqual(LlmEndpointProbe.NotAnsweringSource, _session.Endpoint!.Source);
    }

    /// <summary>
    /// An end that connects nothing again, a queued <c>/exit</c> or the app told to close (2026-12-30, the review's #10): the batch's model goes, and the
    /// containers that ran before come back, unless <c>Docker containers stop on exit</c> is on.
    /// </summary>
    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task BenchMissing_AnExitUnderIt_LetsItsModelGo_AndTheContainersComeBack(bool closed, bool stopOnExit)
    {
        var docker = TwoRunningBoxes();
        var embedded = UseBenchModels(docker: docker);
        _settings.Update(d => d.DockerServerStopOnExit = stopOnExit);
        using var close = new CancellationTokenSource();
        bool left = false;
        _endless.Before = async (_, token) =>
        {
            if (embedded.Running is not null && !left)
            {
                left = true;
                if (closed)
                {
                    await close.CancelAsync();
                }
                else
                {
                    PushLine("/exit");
                }

                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        StepsWhenIdle(input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); });

        await RunAsync(close.Token);

        Assert.True(left);
        Assert.Null(embedded.Running);
        Assert.Equal((!stopOnExit, !stopOnExit), BoxesRun(docker));
        Assert.Empty(_session.DockerRunning);
    }

    /// <summary>
    /// A pick handed over with a reconnect owed (2026-12-30, the review's #17): the pick's own connect stands for it only when it makes one. Switched off, or
    /// still to download, it made none, and the session stayed without the server the profile names.
    /// </summary>
    [WindowsTheory]
    [InlineData("gemma-4-e2b", false, 1234)]        // installed, embedded servers off: said, and nothing connected
    [InlineData("gemma-4-e2b", true, 59999)]        // it connects: once
    [InlineData("gemma-4-12b", true, 59999)]        // a download: the owed one first, and it still switches when it ends
    public async Task APickHandedOver_NeverSwallowsTheOwedReconnect(string id, bool on, int port)
    {
        var embedded = UseBenchModels();
        _settings.Update(d => d.EmbeddedLlmServer = on);
        var pick = embedded.Catalog.First(m => m.Id == id);
        bool installed = embedded.State(pick).IsInstalled;
        bool owed = false;
        int before = 0;
        _endless.Before = (_, _) =>
        {
            if (!owed)
            {
                owed = true;
                before = _endpoints.Count;
                _running!.OweForTests(SettingsChanges.Llm, pick);
            }

            return Task.CompletedTask;
        };
        StepsWhenIdle(Line("hello"), Line("/keys"), Key(Keys.Escape), Line("/exit"));

        await RunAsync();

        Assert.True(owed);
        var after = _endpoints.Skip(before).ToList();
        Assert.Equal(!on || !installed, after.Any(e => e.BaseUrl.Port == 1234));
        Assert.Equal(port == 59999, EmbeddedEndpoint.IsEmbedded(_session.Endpoint?.BaseUrl));
        Assert.Equal(installed ? 1 : 2, after.Count);
        Assert.NotNull(_session.Assistant);
    }

    private IReadOnlyList<BenchRun> SavedBenchRuns() => new BenchHistory(_settings.ProfileDirectory).Runs();

    [WindowsFact]
    public async Task BenchMissing_TheChecklist_RunsTheTickedModel_ThenConnectsTheProfilesOwnAgain()
    {
        var embedded = UseBenchModels();
        StepsWhenIdle(
            input => { PushLine(input, "/bench missing"); input.Push(Keys.Down, Keys.Char(' '), Keys.Up, Keys.Enter); },   // the first model unticked, then Start
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(BenchText.MissingTitle, output);
        // The server in use is a saved one, its llama's levels not known yet.
        Assert.Contains("4 runs on 2 models, and 1 more model whose levels are read when it loads.", output);
        Assert.Contains("2 runs on 1 model, and 1 more model", output);   // the count follows the tick
        Assert.Contains("Every test on each ticked model", output);
        var runs = SavedBenchRuns();
        Assert.Equal(["llama"], runs.Skip(2).Select(r => r.Model));   // it answered every level alike: one run
        Assert.Single(runs.Take(2).Select(r => r.Model).Distinct());
        Assert.Single(embedded.Starts.Distinct());
        Assert.Contains("1 of 2+ · ", output);
        Assert.Contains("3 of 3 · llama · none", output);
        Assert.Contains("Level", output);
        Assert.Contains(BenchText.SeeResults, output);
        // The profile's own model and settings as they were.
        Assert.Equal(("http://127.0.0.1:1234/v1", "llama", "high"), (_settings.Current.LlmUrl, _settings.Current.LlmModel, _settings.Current.LlmReasoning));
        Assert.Equal("http://127.0.0.1:1234/v1", _session.Endpoint?.BaseUrl.AbsoluteUri);
        Assert.Null(embedded.Running);
    }

    /// <summary>
    /// The saved runs' file held by another program (2026-12-30, the review's #12): read as none, every level of every model was offered again. The Bench
    /// tab and the argument list keep the last list they read, and read again once it is let go.
    /// </summary>
    [WindowsFact]
    public async Task BenchMissing_AHeldFile_IsAnError_AndTheTabKeepsItsLastRuns()
    {
        UseBenchModels();
        var history = new BenchHistory(_settings.ProfileDirectory);
        history.Append(BenchMissingTests.Full("llama", "low"));
        FileStream? held = null;
        int before = 0, during = 0, after = 0;
        StepsWhenIdle(
            input =>
            {
                before = _running!.BenchCompletionRuns().Count;
                history.Append(BenchMissingTests.Full("llama", "high"));
                held = new FileStream(history.FilePath, FileMode.Open, FileAccess.Read, FileShare.None);
                during = _running.BenchCompletionRuns().Count;
                PushLine(input, "/bench missing");
            },
            input =>
            {
                held!.Dispose();
                after = _running!.BenchCompletionRuns().Count;
                PushLine(input, "/exit");
            });

        string output = await RunAsync();

        Assert.Equal((1, 1, 2), (before, during, after));
        Assert.Contains("Couldn't read the saved bench runs: ", output);
        Assert.DoesNotContain(BenchText.MissingTitle, output);
        Assert.Equal(2, SavedBenchRuns().Count);
    }

    [WindowsFact]
    public async Task BenchMissing_EscOnTheChecklist_RunsAndForgetsNothing()
    {
        UseBenchModels();
        StepsWhenIdle(
            Line("hello"),
            input => { PushLine(input, "/bench missing"); input.Push(Keys.Escape); },
            Line("again"),
            Line("/exit"));

        await RunAsync();

        Assert.Empty(SavedBenchRuns());
        Assert.Contains("hello", _endless.Requests[^1].Text);   // the conversation goes on
    }

    [WindowsFact]
    public async Task BenchMissing_EscInTheBatch_KeepsWhatFinished_AndNothingMissing_SaysSo()
    {
        UseBenchModels("embedded", "gemma-4-e2b");
        _settings.Update(d => d.LlmUrl = EmbeddedEndpoint.BaseUrl.AbsoluteUri);
        int asked = 0;
        _endless.Before = async (_, token) =>
        {
            if (++asked == 14)   // in the second level
            {
                _scripted!.Push(Keys.Escape);
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        StepsWhenIdle(
            input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); },
            input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); },
            Line("/bench missing"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(BenchText.MissingStopped, output);
        var runs = SavedBenchRuns();
        Assert.Equal(5, runs.Count);
        Assert.Single(runs, r => r.Cancelled);
        Assert.Contains(BenchText.MissingNone, output);
        Assert.Equal("gemma-4-e2b", _session.Endpoint?.ModelId);
        Assert.Equal("high", _settings.Current.LlmReasoning);
    }

    [WindowsFact]
    public async Task BenchMissing_ExitUnderTheBatch_LoadsNothingAgain()
    {
        var embedded = UseBenchModels();
        int asked = 0;
        _endless.Before = async (_, token) =>
        {
            if (++asked == 3)
            {
                PushLine("/exit");
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        StepsWhenIdle(input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); });

        await RunAsync();

        Assert.True(Assert.Single(SavedBenchRuns()).Cancelled);
        Assert.Single(embedded.Starts);
        Assert.Equal(1, _endpoints.Count(e => e.BaseUrl.Port == 1234));   // the start's connect alone
    }

    [WindowsFact]
    public async Task BenchMissing_TheKillSwitch_LoadsNothingAgain_AndLetsTheModelGo()
    {
        UseBenchModels();
        _settings.Update(d => { d.LlmUrl = EmbeddedEndpoint.BaseUrl.AbsoluteUri; d.LlmModel = "gemma-4-e2b"; });
        int asked = 0;
        _endless.Before = async (_, token) =>
        {
            if (++asked == 3)
            {
                _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z), Keys.CtrlAlt(ConsoleKey.Z));
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        StepsWhenIdle(input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); }, Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("Embedded model unloaded", output);
        Assert.Null(_session.Assistant);
        Assert.Null(_session.Endpoint);
    }

    /// <summary>
    /// One press during a batch on the embedded models (2026-12-30): the batch stops, no model is loaded again, and the one asleep is the profile's own,
    /// whichever was under test.
    /// </summary>
    [WindowsFact]
    public async Task BenchMissing_ASleep_LoadsNothingAgain_AndTheProfilesOwnModelIsTheOneAsleep()
    {
        var embedded = UseBenchModels();
        _settings.Update(d => { d.LlmUrl = EmbeddedEndpoint.BaseUrl.AbsoluteUri; d.LlmModel = "gemma-4-e2b"; });
        bool pressed = false;
        int starts = 0;
        _endless.Before = async (_, token) =>
        {
            if (!pressed && embedded.Running?.ModelId == "gemma-4-e4b-qat")
            {
                pressed = true;
                starts = embedded.Starts.Count;
                _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z));
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        StepsWhenIdle(input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); }, Line("/exit"));

        string output = await RunAsync();

        Assert.True(pressed);
        Assert.Equal(starts, embedded.Starts.Count);
        Assert.Contains(AsleepE2b, output);
        Assert.Equal("gemma-4-e2b", _session.IdleUnloaded?.Model.Id);
        Assert.True(_session.ShownUnloaded);
    }

    [WindowsFact]
    public async Task BenchMissing_NeedsNoConnectedModel_AndASamplingSaveMidRun_LandsAtTheNextLevel()
    {
        UseBenchModels();
        _http.Requests.Clear();
        _settings.Update(d => { d.LlmUrl = "http://127.0.0.1:9/v1"; });   // nothing answers there
        string? shown = null;
        _endless.Before = async (at, _) =>
        {
            if (at == 0)
            {
                shown = _running!.ReasoningShown("high");
            }
            else if (at == 3)
            {
                PushLine("/sampling temperature 0.2");
                for (int waited = 0; _settings.Current.LlmSampling is not { Count: > 0 } && waited < 1000; waited++)
                {
                    await Task.Delay(5, CancellationToken.None);   // read and saved while the first level runs
                }
            }
        };
        StepsWhenIdle(input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); }, Line("/exit"));

        await RunAsync();

        Assert.Equal(4, SavedBenchRuns().Count);
        Assert.Equal("none", shown);   // the level that runs, not the saved one
        var runs = SavedBenchRuns();
        Assert.DoesNotContain("0.2", runs[0].Sampling);
        int second = _endless.Requests.FindIndex(r => r.Effort != _endless.Requests[0].Effort);
        Assert.All(_endless.Requests.Take(second), r => Assert.Equal(_endless.Requests[0].Temperature, r.Temperature));
        Assert.Contains("0.2", runs[1].Sampling);
        Assert.Equal(runs[0].Model, runs[1].Model);
        Assert.Equal([runs[0].Model], _settings.Current.LlmSampling!.Keys);   // the model that ran as it was typed, no later one
    }

    /// <summary>A <c>/sampling</c> value typed while the batch loads a model waits for the batch's end: the connected model is changing under it.</summary>
    [WindowsFact]
    public async Task BenchMissing_ASamplingValueUnderALoad_WaitsForTheEnd_AndIsTheProfilesOwnModels()
    {
        var embedded = UseBenchModels();
        bool typed = false;
        embedded.StartGate = async _ =>
        {
            if (!typed)
            {
                typed = true;
                PushLine("/sampling temperature 0.2");
                for (int waited = 0; _scripted!.Queued > 0 && waited < 1000; waited++)
                {
                    await Task.Delay(5, CancellationToken.None);
                }

                await Task.Delay(50, CancellationToken.None);   // the Enter taken by the live row
            }
        };
        StepsWhenIdle(input => { PushLine(input, "/bench missing"); input.Push(Keys.Enter); }, Line("/exit"));

        await RunAsync();

        Assert.True(typed);
        Assert.All(SavedBenchRuns(), r => Assert.DoesNotContain("0.2", r.Sampling));
        Assert.Equal(["llama"], _settings.Current.LlmSampling!.Keys);
    }

    /// <summary>The Bench tab's run picker: its <c>missing</c> row is the command typed, and the runs it saved are on the tab opened after it.</summary>
    [WindowsFact]
    public async Task BenchMissing_FromTheRunPicker_IsTheCommand_AndTheTabShowsItsRuns()
    {
        UseBenchModels();
        StepsWhenIdle(
            Line("/usage bench"),
            input => input.Push([Keys.Alt(UsageText.BenchRunKey), .. Enumerable.Repeat(Keys.Down, ChatScreen.BenchRunChoices().Count - 1), Keys.Enter]),   // the last row since 2026-12-29
            Key(Keys.Enter),   // the checklist's Start
            Line("/usage bench"),
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(BenchText.MissingTitle, output);
        Assert.Equal(5, SavedBenchRuns().Count);
        string after = output[output.IndexOf(BenchText.SeeResults, StringComparison.Ordinal)..];
        after = after[after.IndexOf(UsageText.BenchRunButton, StringComparison.Ordinal)..];   // the tab opened again
        Assert.Contains("gemma-4-e4b", after);
    }

    /// <summary>From the page: a yes/no with the totals on both, no checklist, and a yes runs it.</summary>
    [WindowsFact]
    public async Task BenchMissing_FromThePage_AsksYesOrNoWithTheTotals()
    {
        UseBenchModels();
        _settings.Update(d => { d.LlmUrl = "http://127.0.0.1:9/v1"; d.WebUiCommands = true; });
        var input = WebSteps(_ => "yes", _ => SendFromPage("/bench missing"), i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        var ask = Assert.Single(_pageAsks);
        Assert.Equal("confirm", ask.Kind);
        Assert.DoesNotContain(BenchText.MissingTitle, output);
        Assert.Equal(4, SavedBenchRuns().Count);
    }

    [WindowsFact]
    public async Task BenchMissing_WithoutPanes_AsksYesOrNo()
    {
        UseBenchModels();
        _geometry = null;
        _scripted = null;
        PushLine("/bench missing");
        PushLine("n");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("4 runs on 2 models", output.Replace("\r", "").Replace("\n    ", " "));
        Assert.Empty(SavedBenchRuns());
    }
}

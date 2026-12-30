using System.Net;
using NeonSidekick.App;
using NeonSidekick.Bench;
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
    private FakeEmbeddedLlm UseBenchModels(string url = "http://127.0.0.1:1234/v1", string model = "llama")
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
            (endpoint, _) => { _endpoints.Add(endpoint); return _endless; }, _time, embedded: embedded);
        _settings.Update(d => { d.TtsOutput = false; d.EmbeddedLlmServer = true; d.LlmUrl = url; d.LlmModel = model; d.LlmReasoning = "high"; d.LlmServers = []; });
        return embedded;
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
                _scripted!.Push(Keys.CtrlAlt(ConsoleKey.X), Keys.CtrlAlt(ConsoleKey.X));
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

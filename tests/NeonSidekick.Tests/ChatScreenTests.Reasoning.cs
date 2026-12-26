using System.Net;
using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The model's own reasoning levels on the screen (2026-12-25, the user's ask): the icon, the page's card, a typed level, the question after a model's
/// first load and before the next, and <c>/usage</c>'s count before a first reply.
/// </summary>
public partial class ChatScreenTests
{
    private EmbeddedReasoningLevels LevelsFile() => new(Path.Combine(_dir, "models", "llm"));

    [Fact]
    public async Task TheIcon_ShowsTheLevelInForce_NotTheOneSaved()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmReasoning = "high"; });
        _console.Profile.Height = 40;
        _console.Profile.Width = 240;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _chat.ReasoningChoices = ReasoningChoices.NoneOnly;
        string shown = "";
        StepsWhenIdle(input => { shown = _session.ReasoningInForce("high"); PushLine(input, "/exit"); });

        string output = await RunAsync();

        Assert.Equal("none", shown);
        Assert.Contains(ScreenPane.TrailerText("llama", ChatScreen.ModelMark("llama", "none")), output);
        Assert.Equal("high", _settings.Current.LlmReasoning);
    }

    [Fact]
    public async Task BareReasoningFromThePage_ListsTheModelsOwnRows()
    {
        _settings.Update(d => { d.TtsOutput = false; d.WebUiCommands = true; d.LlmReasoning = "none"; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.ReasoningChoices = ReasoningChoices.OnOff;
        var input = WebSteps(ask => ItemId(ask, "on"), _ => SendFromPage("/reasoning"), i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        var card = Assert.Single(_pageAsks);
        Assert.Equal(["none", "on"], card.Items!.Select(i => i.Label));
        Assert.Equal(ItemIdOf(card, "none"), card.Current);
        Assert.Equal("medium", _settings.Current.LlmReasoning);
        Assert.Contains("Reasoning: on", output);
    }

    [Fact]
    public async Task ATypedLevel_TheModelLacks_IsRefusedByName_AndItsOwnWordWorks()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmReasoning = "none"; });
        _chat.ReasoningChoices = ReasoningChoices.OnOff;
        PushLine("/reasoning high");
        PushLine("/reasoning on");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  ✗ llama takes none or on.", output);
        Assert.Contains("Reasoning: on", output);
        Assert.Equal("medium", _settings.Current.LlmReasoning);
    }

    /// <summary>A model never loaded before: the load first, then the picker; the same model again: the picker first.</summary>
    [Fact]
    public async Task AnEmbeddedModelsFirstLoad_AsksAfterIt_TheNextBefore()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmReasoning = "none"; });
        var levels = LevelsFile();
        var embedded = UseEmbedded(new FakeEmbeddedLlm { ReasoningLevels = levels }.Installed("gemma-4-e2b"));
        var model = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        _chat.ReasoningChoices = ReasoningChoices.OnOff;
        embedded.StartGate = _ => { levels.Save(model, new TemplateEfforts([], [], TemplateThinking.Switch)); return Task.CompletedTask; };
        var input = new ScriptedInput();
        int step = 0;
        input.OnWait = () =>
        {
            // The picker's keys only once it is up: keys typed during the load are the next line's, and a notice names the choices instead.
            switch (step)
            {
                case 0:
                    step++;
                    PushLine(input, "/server embedded");
                    input.Push(Keys.Enter);             // the one row
                    break;
                case 1 when _console.Output.Contains(SettingsMenu.ReasoningTitle, StringComparison.Ordinal):
                    step++;
                    input.Push(Keys.Down, Keys.Enter);  // on
                    break;
                case 2:
                    step++;
                    PushLine(input, "/server embedded");
                    input.Push(Keys.Enter, Keys.Escape);
                    PushLine(input, "/exit");
                    break;
            }
        };

        string output = await RunAsync(input);

        int connected = output.IndexOf(EmbeddedConnectedE2b, StringComparison.Ordinal);
        int asked = output.IndexOf(SettingsMenu.ReasoningTitle, StringComparison.Ordinal);
        Assert.True(connected >= 0 && asked > connected, output);
        Assert.Contains("Reasoning: on", output);
        Assert.Equal("medium", _settings.Current.LlmReasoning);
        int second = output.LastIndexOf(SettingsMenu.ReasoningTitle, StringComparison.Ordinal);
        Assert.True(output.IndexOf(EmbeddedConnectedE2b, second, StringComparison.Ordinal) > second, output);   // the second time: asked, then connected
    }

    [Fact]
    public async Task AFirstLoadThatFails_AsksNothing()
    {
        _settings.Update(d => d.TtsOutput = false);
        UseEmbedded(new FakeEmbeddedLlm { ReasoningLevels = LevelsFile(), StartFailure = "no room" }.Installed("gemma-4-e2b"));
        PushLine("/server embedded");
        _console.Input.PushKey(Keys.Enter);
        PushLine("/exit");

        Assert.DoesNotContain(SettingsMenu.ReasoningTitle, await RunAsync());
    }

    /// <summary>A <c>/server</c> pick's update download ends while a line is being typed: no picker over it, one notice, and the line is still there.</summary>
    [Fact]
    public async Task ADownloadsEnd_OverADraft_NamesTheChoicesInstead()
    {
        _settings.Update(d => d.TtsOutput = false);
        UsePane();
        _chat.ReasoningChoices = ReasoningChoices.OnOff;
        var input = Scripted();
        var embedded = UseEmbedded(new FakeEmbeddedLlm { ReasoningLevels = LevelsFile() }.Outdated("gemma-4-e2b"));
        var release = new TaskCompletionSource();
        bool idle = false;
        embedded.InstallGate = async ct =>
        {
            StepPastTheGrace(() => Volatile.Read(ref idle));
            await release.Task.WaitAsync(ct);
        };
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    PushLine(input, "/server embedded");
                    input.Push(Keys.Enter);
                    break;
                case 1 when _console.Output.Contains("has a newer file", StringComparison.Ordinal):
                    step++;
                    input.Push(Keys.Down, Keys.Enter);   // yes
                    break;
                case 2:
                    step++;
                    Volatile.Write(ref idle, true);
                    input.Push(Keys.Char('/'), Keys.Char('c'), Keys.Char('w'));
                    break;
                case 3:
                    step++;
                    release.SetResult();
                    break;
                case 4 when _console.Output.Contains("/reasoning picks one.", StringComparison.Ordinal):
                    step++;
                    PushLine(input, "d");
                    PushLine(input, "/exit");
                    break;
            }
        };

        string output = await RunAsync();

        Assert.Contains("takes none or on for reasoning: /reasoning picks one.", output);
        Assert.DoesNotContain(SettingsMenu.ReasoningTitle, output);
        Assert.Contains("› /cwd", output);
    }

    // ── /usage before a first reply ─────────────────────────────────────────

    private OpenAICompatibleChatClient CountsRequests(string body = "{\"input_tokens\":2222}")
    {
        _http.Map("http://127.0.0.1:7777/v1/chat/completions/input_tokens", HttpStatusCode.OK, body);
        var client = new OpenAICompatibleChatClient(new LlmEndpoint(new Uri("http://127.0.0.1:7777"), "llama", "k", "test"), TimeSpan.FromSeconds(5), new HttpClient(_http)) { LlamaCpp = true };
        _chat.Inner = client;
        return client;
    }

    private List<string> CountBodies => [.. _http.Requests.Where(r => r.Uri.AbsolutePath.EndsWith("/input_tokens", StringComparison.Ordinal)).Select(r => r.Body!)];

    [Fact]
    public async Task Usage_BeforeAFirstReply_ShowsTheServersCount_AndTheTallyDoesNot()
    {
        _settings.Update(d => d.TtsOutput = false);
        using var client = CountsRequests();
        PushLine("/usage context");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · Context: 2,222 ", output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.NothingSentYet, output, StringComparison.Ordinal);
        string body = Assert.Single(CountBodies);
        Assert.Contains("\"content\":\"" + Assistant.WarmUserText + "\"", body, StringComparison.Ordinal);
        Assert.Contains("\"tools\":[", body, StringComparison.Ordinal);
        Assert.Contains("\"system\"", body, StringComparison.Ordinal);
        Assert.Empty(_chat.Requests);                          // nothing generated
        Assert.Equal(0, _session.Usage.LastRequest.Total);     // and nothing tallied
        Assert.Empty(_session.History.Messages);
    }

    [Fact]
    public async Task Usage_InThePane_AsksOncePerOpen()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 80;
        _geometry = new ScreenGeometry(() => null);
        using var client = CountsRequests();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Single(CountBodies);
        Assert.Contains("2,222", output, StringComparison.Ordinal);
    }

    /// <summary>After a counted reply the count is the last request's, nothing asked; the route missing leaves the estimate.</summary>
    [Fact]
    public async Task Usage_AfterACountedReply_AsksNothing_AndWithoutTheRoute_Estimates()
    {
        _settings.Update(d => d.TtsOutput = false);
        using var client = CountsRequests("{}");
        ReplyWithUsage();
        PushLine("/usage context");
        PushLine("hi");
        PushLine("/usage context");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · Context: ~", output, StringComparison.Ordinal);
        Assert.Contains(UsageText.NothingSentYet, output, StringComparison.Ordinal);
        Assert.Single(CountBodies);
    }
}

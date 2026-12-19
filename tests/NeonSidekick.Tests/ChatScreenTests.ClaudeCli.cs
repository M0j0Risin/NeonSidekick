using NeonSidekick.App;
using NeonSidekick.Claude;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>/server</c> and the Claude Code server (2026-09-30): the row while offered, the refusal while not, and nothing started before a message.</summary>
public partial class ChatScreenTests
{
    /// <summary>The screen over a session whose Claude CLI is offered or not, its process a <see cref="FakeClaudeServerHost"/>.</summary>
    private FakeClaudeServerHost UseClaudeCli(bool offered = true)
    {
        var host = new FakeClaudeServerHost();
        _session.Dispose();
        _session = new LlmSession(new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)), new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (endpoint, _) => { _endpoints.Add(endpoint); return _chat; }, _time, claudeServer: host, claudeCliOffered: _ => offered);
        return host;
    }

    [Fact]
    public async Task Server_ClaudeCli_PicksItsModel_SavesTheSentinel_AndStartsNothingYet()
    {
        _settings.Update(d => d.TtsOutput = false);
        var host = UseClaudeCli();
        PushLine("/server claude-code");
        _console.Input.PushKey(Keys.Enter);    // the model picker's cursor on the CLI's first, the default, sonnet (A to Z since 2026-10-03)
        _console.Input.PushKey(Keys.Escape);   // keep the reasoning
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal("http://claude-code.localhost/v1", _settings.Current.LlmUrl);
        Assert.Equal(ClaudeCliEndpoint.DefaultModel, _settings.Current.LlmModel);
        Assert.Equal(ClaudeCliEndpoint.BaseUrl, _endpoints[^1].BaseUrl);
        Assert.Contains("LLM: http://claude-code.localhost/v1 model=sonnet", output);
        Assert.Equal(new ContextLength(ClaudeCliEndpoint.DefaultContextWindow, LlmSession.ClaudeCliSource), _session.ContextLength);
        Assert.Empty(host.Starts);   // the CLI starts with the first message, its prompt and tools known
    }

    /// <summary>Esc at the startup picker takes the first Frontier row, Claude Code since 2026-12-18, where it took the Anthropic API.</summary>
    [Fact]
    public async Task Startup_Escape_WithClaudeCodeAndTheAnthropicApi_LandsOnClaudeCode()
    {
        _http.Map("https://api.anthropic.com/v1/models", System.Net.HttpStatusCode.OK, "{\"data\":[{\"id\":\"claude-sonnet-5\"}]}");
        _settings.Update(d => { d.TtsOutput = false; d.LlmUrl = ""; d.LlmServers = []; d.AnthropicApi = true; d.AnthropicApiKey = "sk-ant-test"; });
        UseClaudeCli();
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(SettingsMenu.StartupServerTitle, output);
        Assert.Equal(ClaudeCliEndpoint.BaseUrl, _endpoints[^1].BaseUrl);
        Assert.Equal("", _settings.Current.LlmUrl);
    }

    [Fact]
    public async Task Server_ClaudeCli_NotOffered_SaysHowToTurnItOn()
    {
        _settings.Update(d => d.TtsOutput = false);
        string url = _settings.Current.LlmUrl;
        UseClaudeCli(offered: false);
        PushLine("/server claude-code");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("The Claude Code server is not offered", output);
        Assert.Equal(url, _settings.Current.LlmUrl);
    }

    /// <summary>
    /// <c>/botchat</c> on the Claude Code server (2026-10-10, the advisors' lesson: a text-only advisor there says why): every bot's request is a
    /// <c>claude -p</c> of its own with no tools, and the chat says so once, before the first reply.
    /// </summary>
    [Fact]
    public async Task BotChat_OnTheClaudeCodeServer_SaysTheBotsAreTextOnly()
    {
        BotChatFixture();
        UseClaudeCli();
        _settings.Update(d => { d.LlmUrl = ClaudeCliEndpoint.BaseUrl.AbsoluteUri.TrimEnd('/'); d.LlmModel = ClaudeCliEndpoint.DefaultModel; });
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Ada ", "answers.");
        EscDuringRequest(2);
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · " + BotChat.ClaudeCodeTextOnlyNotice(["neon", "ada"]) + "\n", output);
        Assert.True(output.IndexOf(BotChat.ClaudeCodeTextOnlyNotice(["neon", "ada"]), StringComparison.Ordinal) < output.IndexOf("Hello from Neon.", StringComparison.Ordinal));
    }
    /// <summary>
    /// <c>/botchat</c> under <c>multi</c> on the Claude Code server (2026-12-11, the user's ask): the starter is linked too, each bot names a session
    /// of its own (the same one across its replies), and no bot is called text-only.
    /// </summary>
    [Fact]
    public async Task BotChat_Multi_OnTheClaudeCodeServer_EachBotHasItsOwnSession_AndNoneIsTextOnly()
    {
        BotChatFixture();
        UseClaudeCli();
        Settings.Profiles.WriteProfileFile(Settings.Profiles.ProfileFile(_dir, "ada"), new Settings.AppSettingsData { LlmUrl = ClaudeCliEndpoint.Alias, LlmModel = "haiku", TtsVoice = "bm_george" });
        _settings.Update(d => { d.LlmUrl = ClaudeCliEndpoint.BaseUrl.AbsoluteUri.TrimEnd('/'); d.LlmModel = ClaudeCliEndpoint.DefaultModel; d.BotChatLlmMode = "multi"; });
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.EnqueueText("Neon again.");
        EscDuringRequest(3);
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.DoesNotContain("text only", output, StringComparison.OrdinalIgnoreCase);
        var ids = _chat.Options.Take(3).Select(o => o?.ConversationId).ToList();
        Assert.All(ids, Assert.NotNull);
        Assert.Equal(ids[0], ids[2]);      // neon's own session across its replies
        Assert.NotEqual(ids[0], ids[1]);   // ada's is another
        Assert.True(_endpoints.Count(e => ClaudeCliEndpoint.IsClaudeCli(e.BaseUrl)) >= 3);   // the chat's, then a link each, the starter's too
    }

    /// <summary>
    /// <c>/learn</c> on the Claude Code server (2026-12-11, the user's ask: a reflection there never learned, its one-shot had no tools): the
    /// reflection names a session of its own, never the chat's, and is offered its tools; the session's title asks for haiku with no session.
    /// </summary>
    [Fact]
    public async Task Learn_OnTheClaudeCodeServer_RunsOnASessionOfItsOwn_WithItsTools_AndTheTitleOnHaiku()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmUrl = ClaudeCliEndpoint.BaseUrl.AbsoluteUri.TrimEnd('/'); d.LlmModel = "opus"; d.ReflectionAutoLearn = false; });
        UseClaudeCli();
        _chat.EnqueueText("Hello.");
        _chat.EnqueueText("Nothing to keep.");
        _chat.EnqueueText("Nothing to keep.");
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0: step++; PushLine(input, "hi"); break;
                case 1: step++; PushLine(input, "/learn"); break;
                case 2:
                    if (_session.Learning is { IsCompleted: true } && _session.Titling is not { IsCompleted: false })
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        await RunAsync();

        string? chat = _chat.Options[0]!.ConversationId;
        Assert.NotNull(chat);
        var reflection = Assert.Single(_chat.Options, o => o?.ConversationId is { } id && id != chat);
        Assert.Contains(reflection!.Tools!, t => t.Name == SkillEditorTool.ToolName);
        Assert.All(_chat.Options.Where(o => o?.ModelId == ClaudeCliEndpoint.TitleModel), o => Assert.Null(o!.ConversationId));
    }

    /// <summary>A Reflection › Profile that is gone (2026-12-11): the reflection isn't run, never falling back to the chat's model, and says why.</summary>
    [Fact]
    public async Task Learn_WithAMissingReflectionProfile_SaysWhy_AndAsksNothing()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ReflectionProfile = "ghost"; d.ReflectionAutoLearn = false; d.SessionLogging = false; });
        _chat.EnqueueText("Hello.");
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0: step++; PushLine(input, "hi"); break;
                case 1: step++; PushLine(input, "/learn"); break;
                case 2:
                    if (Output.Contains(ChatScreen.LearnFailedPrefix, StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.Contains(ChatScreen.LearnFailedPrefix + ReflectionProfile.MissingReason("ghost") + ")", output);
        Assert.Single(_chat.Requests);   // the turn's alone
    }
}

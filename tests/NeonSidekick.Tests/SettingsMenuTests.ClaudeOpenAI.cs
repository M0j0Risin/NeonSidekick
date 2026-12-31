using NeonSidekick.App;
using NeonSidekick.Claude;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The Claude and OpenAI tabs of <c>/settings</c> (2026-10-03): after Docker, every row a reconnect, the keys typed masked.</summary>
public partial class SettingsMenuTests
{
    [Fact]
    public void ClaudeExecutable_TheBand_NamesTheClaudeFound_LookingOncePerValue()
    {
        // 2026-12-05, the user's ask: the row reads (auto), and its band says which claude /claude would run.
        const string found = @"C:\Users\me\.local\bin\claude.exe";
        string? answer = found;
        var asked = new List<string?>();
        string Band() => _menu.FieldFooter(SettingsField.ClaudeCodeExecutable, _settings.Current).Text;
        string Brief() => SettingsMenu.FieldFooter(SettingsField.ClaudeCodeExecutable).Text;

        Assert.Equal(Brief(), Band());   // no lookup seam (a test screen): today's band, nothing looked at
        _menu.LocateClaude = c => { asked.Add(c); return answer; };
        Assert.Equal(Brief() + " " + ClaudeText.ExecutableFound(found), Band());
        Assert.Equal(Brief() + " " + ClaudeText.ExecutableFound(found), Band());
        Assert.Single(asked);   // kept for the visit, keyed by the value

        answer = null;
        _settings.Update(d => d.ClaudeCodeExecutable = @"C:\gone\claude.exe");   // a saved path whose file went away
        Assert.Equal(Brief() + " " + ClaudeText.ExecutableNotFound(set: true), Band());
        Assert.Equal(2, asked.Count);
        Assert.Equal(@"C:\gone\claude.exe", asked[1]);

        _settings.Update(d => d.ClaudeCodeExecutable = "");   // emptied: looked up again, none found
        Assert.Equal(Brief() + " " + ClaudeText.ExecutableNotFound(set: false), Band());
        Assert.Equal(3, asked.Count);

        // An override is the value that runs: the band locates it, and names it when it is no file.
        _overrides[SettingsField.ClaudeCodeExecutable] = "NEONSIDEKICK_CLAUDE_CODE_EXE";
        _menu.Effective = () => new AppSettingsData { ClaudeCodeExecutable = @"D:\tools\claude.exe" };
        answer = @"D:\tools\claude.exe";
        Assert.Equal(Brief() + " " + ClaudeText.ExecutableFound(@"D:\tools\claude.exe"), Band());
        Assert.Equal(@"D:\tools\claude.exe", asked[^1]);
        _menu.Effective = () => new AppSettingsData { ClaudeCodeExecutable = @"D:\nope.exe" };
        answer = null;
        Assert.Equal(Brief() + " " + ClaudeText.ExecutableNotFoundOverride, Band());
    }

    [Fact]
    public void ClaudeExecutable_TheBandsTexts_ArePinned()
    {
        Assert.Equal("(auto)", SettingsMenu.ClaudeAutoLabel);   // (looked up) until 2026-12-05
        Assert.Equal(@"Found: C:\x\claude.exe", ClaudeText.ExecutableFound(@"C:\x\claude.exe"));
        Assert.Equal("Not found: install Claude Code, or set its path here.", ClaudeText.ExecutableNotFound(set: false));
        Assert.Equal("Not found: no file at that path.", ClaudeText.ExecutableNotFound(set: true));
        Assert.Equal("Not found: no file at the path NEONSIDEKICK_CLAUDE_CODE_EXE gives.", ClaudeText.ExecutableNotFoundOverride);
    }

    [Fact]
    public void TheClaudeAndOpenAITabs_AreAfterDocker_BeforeAdvisors()
    {
        // Advisors before TTS and STT (the Voice group) later still on 2026-10-10 (the user's order).
        // Chat (General until then), Sessions and Botchat first, the Client group, since later on 2026-10-10 (the user's call); Common and Http in its place since 2026-10-10
        // (the user's call: the Model tab split); LLM second since 2026-10-04 (the user's order); after OpenAI from 2026-10-03 until then.
        Assert.Equal(["Interface", "Model", "Sessions", "WebUI", "Voice", "Layout", "Mentions", "Embedded", "Endpoints", "Docker", "Sampling", "Anthropic", "OpenAI", "Gemini", "OpenRouter", "Advisors", "Plans", "Botchat"], SettingsMenu.TabTitles);   // Gemini and OpenRouter after OpenAI since 2026-12-11 (the hosted-providers plan)   // Botchat last, a root tab, since 2026-12-07 (the user's ask); LLM second and Embedded before Self-hosted since 2026-12-06 (the user's asks: Client, Local, Frontier, Agents); Embedded before Http, renamed Self-hosted, since 2026-12-04 (the user's asks); Web UI before Botchat and Toolbars a root tab last since 2026-11-29 (the user's asks); Automation between Advisors and Voice since 2026-10-21 (the user's ask); Toolbars after Web UI since 2026-11-21
        Assert.Equal(SettingsMenu.AnthropicTabTitle, SettingsMenu.TabTitles[(int)SettingsTab.Anthropic]);
        Assert.Equal(SettingsMenu.OpenAITabTitle, SettingsMenu.TabTitles[(int)SettingsTab.OpenAI]);
        Assert.Equal(30, SettingsMenu.LabelWidthOf(SettingsMenu.TabFields[(int)SettingsTab.Anthropic]));   // "Anthropic API prompt caching" since 2026-12-12 (the /claude command rows lost their prefix); "Anthropic › /claude command › Permissions" since later on 2026-10-10 ("slash command", 39, from 2026-10-10, /claude's rows here); "Anthropic API prompt caching" (30) from 2026-10-04, "Claude API prompt caching" (27) before
        Assert.Equal(25, SettingsMenu.LabelWidthOf(SettingsMenu.TabFields[(int)SettingsTab.OpenAI]));   // "OpenAI API organization"
        Assert.Equal("must be 0 (the model's own) or 1024 to 128000 tokens", SettingsMenu.OpenAIApiMaxTokensRangeError);
        // The OpenAI tab kept its rows' whole names from 2026-10-10 (the user's call: "API key" said nothing of whose) until 2026-12-12 (the user's call: trimmed, its title says whose).
        Assert.False(SettingsMenu.KeepsWholeNames(SettingsMenu.OpenAITabTitle));
        Assert.False(SettingsMenu.KeepsWholeNames("Botchat") || SettingsMenu.KeepsWholeNames(SettingsMenu.AnthropicTabTitle));
        // The Model tab (LLM until 2026-12-12, the user's pick) keeps whole names: Model ID must never read "ID".
        Assert.Equal("Model", SettingsMenu.LlmTabTitle);
        Assert.True(SettingsMenu.KeepsWholeNames(SettingsMenu.LlmTabTitle));
        Assert.Equal("ID", SettingsMenu.RowName(SettingsField.LlmModel, SettingsMenu.LlmTabTitle));   // the short form KeepsWholeNames spares: the pane draws "Model ID" (the Groups test)
        Assert.Equal("Saved servers", SettingsMenu.RowName(SettingsField.LlmServers, SettingsMenu.SelfHostedTabTitle));
    }

    [Fact]
    public async Task OnThePane_TheOpenAITab_TrimsItsTitleOffTheRows()
    {
        // Whole names on the tab from 2026-10-10 until 2026-12-12 (the user's call: trimmed, the tab's title says whose; whole off the tab).
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.OpenAI);
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Contains("▸ API enabled ", Output);
        Assert.Contains("\n  API organization ", Output);
        Assert.DoesNotContain("▸ " + SettingsMenu.FieldName(SettingsField.OpenAIApi), Output);
        Assert.Equal("OpenAI API key", SettingsMenu.FieldName(SettingsField.OpenAIApiKey));
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheClaudeApiSwitch_OnTheClaudeTab_AsksForAReconnect()
    {
        // The Anthropic API's rows were /tools' from 2026-09-29 until 2026-10-03 (the user's call: /settings' own Claude tab);
        // a save of one is a reconnect, which the screen makes once the pane closes.
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Anthropic);
        Push(Keys.Enter, Keys.Up, Keys.Enter);     // Anthropic API, the tab's first row since 2026-12-12 (under Claude Code's five until then): the page opens on off, on picked
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));

        Assert.True(_settings.Current.AnthropicApi);
        PaneMessage.AssertOnRule(Output, "Anthropic API enabled: on", whole: false);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheOpenAITab_TheKeyIsMasked_TheCapRefusedOutOfRange_AndTheHeadersSave()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.OpenAI);
        Down(1);
        Push(Keys.Enter);                                            // the key: a masked slot
        _console.Input.PushText("sk-openai-secret");
        Push(Keys.Enter);
        Down(1);
        Push(Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);   // the cap
        _console.Input.PushText("500");
        Push(Keys.Enter);                                            // refused: under 1,024 and not 0
        Push(Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);
        _console.Input.PushText("8192");
        Push(Keys.Enter);
        Down(1);
        Push(Keys.Enter);                                            // the organization
        _console.Input.PushText(" org-1 ");
        Push(Keys.Enter);
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));

        var saved = _settings.Current;
        Assert.Equal("sk-openai-secret", SettingsSecrets.Reveal(saved.OpenAIApiKey));
        Assert.DoesNotContain("sk-openai-secret", Output);
        if (OperatingSystem.IsWindows())
        {
            Assert.StartsWith(Sql.WindowsCredentials.ProtectedPrefix, saved.OpenAIApiKey);
            Assert.Contains(SettingsMenu.ApiKeyEncryptedLabel, Output);
        }

        PaneMessage.AssertOnRule(Output, "✗ OpenAI API max tokens " + SettingsMenu.OpenAIApiMaxTokensRangeError + "; keeping 0.", whole: false);
        Assert.Equal(8192, saved.OpenAIApiMaxTokens);
        Assert.Equal("org-1", saved.OpenAIApiOrganization);
        pane.Dispose();
    }

    /// <summary>
    /// Frontier › OpenRouter (2026-12-11, the hosted-providers plan): the two rows under Connection with their whole names, the key masked and
    /// encrypted, a first key switching the provider on, Space flipping it off again with its notice, Gemini's entry untouched.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheOpenRouterTab_AFirstKeySwitchesItOn_AndSpaceFlipsIt()
    {
        _settings.Update(d => d.HostedApis = new() { ["gemini"] = new(true, "dpapi:gemini") });
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.OpenRouter);
        Down(1);
        Push(Keys.Enter);                                            // the key: a masked slot
        _console.Input.PushText("sk-or-secret");
        Push(Keys.Enter);
        Push(Keys.Up);
        Push(Keys.Char(' '));                                      // and off again
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));

        var saved = _settings.Current;
        var entry = HostedApis.Get(saved.HostedApis, "openrouter");
        Assert.Equal("sk-or-secret", SettingsSecrets.Reveal(entry.Key));
        Assert.False(entry.On);
        Assert.DoesNotContain("sk-or-secret", Output);
        Assert.Contains(Fakes.MenuLayout.Heading("Connection", 120) + "\n▸ API enabled                 off\n  API key                     (none)\n", Output);   // trimmed on the tab since 2026-12-12
        Assert.Contains("\n  API enabled                 on\n", Output);   // the first key switched it on
        PaneMessage.AssertOnRule(Output, "OpenRouter API enabled: off", whole: false);
        Assert.Equal(new HostedApiEntry(true, "dpapi:gemini"), HostedApis.Get(saved.HostedApis, "gemini"));
        if (OperatingSystem.IsWindows())
        {
            Assert.StartsWith(Sql.WindowsCredentials.ProtectedPrefix, entry.Key);
        }

        pane.Dispose();
    }
}

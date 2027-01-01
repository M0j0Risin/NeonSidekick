using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Skills;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public partial class SettingsMenuTests : IDisposable
{
    /// <summary>A second level's label inside <c>/settings</c> (<c>Settings › TTS voice</c>). Test-side since 2026-09-24: src builds the crumb its own way and never called the helper.</summary>
    internal static string Breadcrumb(string label) => SettingsMenu.Title + " › " + label;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly TestConsole _console = new TestConsole().Interactive();
    /// <summary>The console's output with the strips' badges taken off (<see cref="TabStrips.Unbadged"/>, 2026-10-07): the fixture's own rows move them.</summary>
    private string Output => MenuLayout.Rows(TabStrips.Unbadged(_console.Output));
    private readonly AppSettings _settings;
    private readonly StubHttpMessageHandler _http = new();
    private readonly Dictionary<SettingsField, string> _overrides = new();
    private readonly TranscriptRenderer _transcript;
    private readonly FakeSynthesizer _synth = new();
    private readonly SpeechSession _speech;
    private readonly SettingsMenu _menu;

    public SettingsMenuTests()
    {
        _console.Profile.Width = 120;   // 100 until 2026-10-03, when the Claude and OpenAI tabs took the strip past it
        _settings = new AppSettings(_dir);
        // Speech output is off by default; the toggle test walks it on -> off, so the fixture opts in — over the server
        // (the fake is HTTP-shaped; in-process is the default since 2026-09-16, and the picker tests set it when they want it).
        // The URL was the default until 2026-10-05 (empty since, the user's call), so the fixture names the one the scripts expect.
        _settings.Update(d => { d.TtsOutput = true; d.TtsSource = "http"; d.TtsHttpUrl = "http://localhost:8880/v1"; });
        // Eight settings went off by default on 2026-09-29 (the user's call): the scripts here were written with every tool group
        // offered, the shell under ask and the local scan, so the fixture puts them back; the fresh-profile tests start from new ones.
        _settings.Update(PreFlipDefaults.Apply);
        _transcript = new TranscriptRenderer(_console);
        _speech = new SpeechSession(_ => _synth, _ => new FakeAudioPlayback(), new ModelStore(Path.Combine(_dir, "models"), new HttpClient(new StubHttpMessageHandler())));
        var input = new InputLine(_console, new KeySource(_console.Input, TimeSpan.FromMilliseconds(1)));
        _menu = new SettingsMenu(_console, _settings, f => _overrides.GetValueOrDefault(f), input, _transcript, _speech, NoPane(_console), _ => FakeBrowserPath);
        _menu.ToolbarItemHere = _ => true;   // every toolbar item listed, on a Mac too (2026-10-22): the pinned rows hold
    }

    /// <summary>What the fixture's browser auto-detection "finds", so the empty <c>Browser path</c> row reads the same on every machine.</summary>
    private const string FakeBrowserPath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";

    /// <summary>A menu pane over a console without geometry: disabled, so every list is the Spectre prompt.</summary>
    private static MenuPane NoPane(IAnsiConsole console) =>
        new(new ScreenPane(console, null, new ManualTimeProvider()), new KeySource(console.Input, TimeSpan.FromMilliseconds(1)));

    public void Dispose()
    {
        _speech.Dispose();
        _settings.Dispose();
        _console.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void Push(params ConsoleKeyInfo[] keys)
    {
        foreach (var key in keys)
        {
            _console.Input.PushKey(key);
        }
    }

    private void Down(int times)
    {
        for (int i = 0; i < times; i++)
        {
            Push(Keys.Down);
        }
    }

    /// <summary>From the Chat tab the pane opens on (General until 2026-10-10), Right as many times as the tab's index — so a re-ordered strip (2026-09-18) moves no test.</summary>
    private void GoTo(SettingsTab tab)
    {
        for (int i = 0; i < (int)tab; i++)
        {
            Push(Keys.Right);
        }
    }

    /// <summary><see cref="GoTo(SettingsTab)"/>, then down to <paramref name="field"/>'s row (2026-12-29, when the TTS and STT tabs became Voice).</summary>
    private void GoTo(SettingsTab tab, SettingsField field)
    {
        GoTo(tab);
        Down(SettingsMenu.TabFields[(int)tab].ToList().IndexOf(field));
    }

    /// <summary>From one tab to a later one, Right as many times as their indexes differ (2026-10-04: LLM second, so TTS is no longer its neighbour).</summary>
    private void GoFrom(SettingsTab from, SettingsTab to)
    {
        for (int i = (int)from; i < (int)to; i++)
        {
            Push(Keys.Right);
        }
    }

    private void Backspace(int times)
    {
        for (int i = 0; i < times; i++)
        {
            Push(Keys.Backspace);
        }
    }

    private LlmSession Session() => new(
        new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
        new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
        (_, _) => new FakeChatClient());

    // ── /settings ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Escape_LeavesEverythingUnchanged_AndReturnsFalse()
    {
        var before = _settings.Current;
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(before.LlmUrl, _settings.Current.LlmUrl);
        Assert.Contains(SettingsMenu.Title, Output);
        Assert.Contains("Server", Output);
    }

    [Fact]
    public async Task Toggle_SpeechOutput_PersistsAndIsNotAnLlmChange()
    {
        Assert.True(_settings.Current.TtsOutput);
        Down(8);                     // SpeechOutput (TTS output) is the 9th row, first of the TTS block
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.TtsOutput);
        Assert.Contains("  · TTS output: off", Output);
    }

    /// <summary>Memory mode (2026-10-04, the user's ask; the Memory toggle until then): a picker over the three modes, read-write under the cursor, no reconnect.</summary>
    [Fact]
    public async Task MemoryMode_PersistsAndNeedsNoReconnect()
    {
        _settings.Update(d => d.MemoryMode = MemoryMode.ReadWrite);   // the walk counts from read-write (read-only the default since 2026-11-20)
        Down(1);                     // Memory mode is the second row, under Profile
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the picker: the saved mode under the cursor, read-only picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("read-only", _settings.Current.MemoryMode);
        Assert.Contains("  · Memory mode: read-only", Output);
        Assert.Contains(MemoryMode.Describe("off"), Output);   // the picker's rows, each with its hint
    }

    /// <summary>Reply footer (2026-11-01, feature idea #4): off by default, a toggle under Interface › Show thumbnails (under Transcript thinking until 2026-12-05; Replies, since 2026-12-04; User line style until then), saved by a flip.</summary>
    [Fact]
    public async Task Toggle_ReplyFooter_IsOffByDefault_AndPersists()
    {
        Assert.False(_settings.Current.ReplyFooter);
        var (menu, pane) = PaneMenu();
        var chat = SettingsMenu.TabFields[(int)SettingsTab.Interface].ToList();
        Assert.Equal(chat.IndexOf(SettingsField.LlmShowThinking) + 1, chat.IndexOf(SettingsField.TranscriptCommandOutput));   // 2026-12-06, the user's ask
        Assert.Equal(chat.IndexOf(SettingsField.TranscriptCommandOutput) + 1, chat.IndexOf(SettingsField.TranscriptThumbnails));   // 2026-12-05; command output between since 2026-12-06
        Assert.Equal(chat.IndexOf(SettingsField.TranscriptThumbnails) + 1, chat.IndexOf(SettingsField.ReplyFooter));
        Down(chat.IndexOf(SettingsField.ReplyFooter));
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.True(_settings.Current.ReplyFooter);
        Assert.True(SettingsMenu.IsToggle(SettingsField.ReplyFooter));
        Assert.Equal("a dim line under each reply: time, tokens, speed, tool calls, model", SettingsMenu.ToggleDescribe(SettingsField.ReplyFooter, true));
        Assert.Equal("no line under replies", SettingsMenu.ToggleDescribe(SettingsField.ReplyFooter, false));
    }

    /// <summary>Web footer (2026-11-21, the user's ask): the 📚 line opt-in, off by default, a toggle right under Reply footer, saved by a flip.</summary>
    [Fact]
    public async Task Toggle_WebFooter_IsOffByDefault_AndPersists()
    {
        Assert.False(_settings.Current.WebFooter);
        var (menu, pane) = PaneMenu();
        var chat = SettingsMenu.TabFields[(int)SettingsTab.Interface].ToList();
        Assert.Equal(chat.IndexOf(SettingsField.ReplyFooter) + 1, chat.IndexOf(SettingsField.WebFooter));
        Assert.Equal("Web footer", SettingsMenu.FieldName(SettingsField.WebFooter));
        Down(chat.IndexOf(SettingsField.WebFooter));
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.True(_settings.Current.WebFooter);
        Assert.True(SettingsMenu.IsToggle(SettingsField.WebFooter));
        Assert.Equal("a dim 📚 line under a reply: the pages, files and searches it used", SettingsMenu.ToggleDescribe(SettingsField.WebFooter, true));
        Assert.Equal("no sources line under replies", SettingsMenu.ToggleDescribe(SettingsField.WebFooter, false));
    }

    /// <summary>
    /// Gradient rules (2026-11-01): the flip is saved and put in force at once (plan review D44), with no settings change to hand back, so a
    /// pane closed under a reply needs no later pass for the rules to redraw.
    /// </summary>
    [Fact]
    public async Task Toggle_GradientRules_PersistsAndIsInForceAtOnce()
    {
        using var scope = new Fakes.ThemeScope();
        Assert.True(_settings.Current.GradientRules);
        Assert.NotNull(Theme.RuleStops);
        var (menu, pane) = PaneMenu();
        Down(SettingsMenu.TabFields[(int)SettingsTab.Interface].ToList().IndexOf(SettingsField.GradientRules));
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));
        pane.Dispose();

        Assert.False(_settings.Current.GradientRules);
        Assert.Null(Theme.RuleStops);
        Assert.True(SettingsMenu.IsToggle(SettingsField.GradientRules));
        Assert.Equal("keep the rules flat", SettingsMenu.ToggleDescribe(SettingsField.GradientRules, false));
    }

    [Fact]
    public async Task EditModel_ByText_SavesAndReturnsTrue()
    {
        Down(3);
        Push(Keys.Enter);                       // Model › Model ID
        _console.Input.PushText("qwen3");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("qwen3", _settings.Current.LlmModel);
        Assert.Contains("  · 🖥️ Model ID: qwen3", Output);
    }

    [Fact]
    public async Task LlmServers_AddRow_SavesTheUrlInTheListsForm_AndTheKeyEncrypted()
    {
        // 2026-12-09 (Item #6): the LLM servers row in the key row's place; + Add a server… takes a URL with a port (no search), adds it at once and
        // opens its page, where the API key row's typed key is held until leaving, Save keeping it encrypted.
        _settings.Update(d => d.LlmServers = null);   // none saved (the fixture saves the stub's since 2026-12-11)
        Down(4);
        Push(Keys.Enter);                       // Saved servers
        Push(Keys.Enter);                       // + Add a server…
        _console.Input.PushText("192.168.1.101:1234");
        Push(Keys.Enter);                       // added; its page opens on URL
        Push(Keys.Down, Keys.Down, Keys.Enter); // API key
        _console.Input.PushText("sk-typed");
        Push(Keys.Enter, Keys.Escape);          // leave: Keep editing / Save / Discard
        Push(Keys.Down, Keys.Enter);            // Save
        Push(Keys.Escape, Keys.Escape);

        // A server added that isn't the one in use reconnects nothing (2026-12-10, review #18).
        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        var entry = Assert.Single(_settings.Current.LlmServers!);
        Assert.Equal("http://192.168.1.101:1234/v1", entry.Url);
        Assert.Equal("sk-typed", SettingsSecrets.Reveal(entry.ApiKey));
        if (OperatingSystem.IsWindows())
        {
            Assert.True(NeonSidekick.Sql.WindowsCredentials.IsProtected(entry.ApiKey!));
        }

        Assert.Equal(LlmEndpoint.DefaultApiKey, _settings.Current.LlmApiKey);
    }

    [Fact]
    public async Task LlmServers_Remove_AsksFirst_ThenTakesTheEntryAndItsKey()
    {
        _settings.Update(d => d.LlmServers = [new SelfHostedServer("http://10.0.0.5:8000/v1", "vLLM box", "sk-old")]);
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.SelfHosted);
        Push(Keys.Enter);                       // Saved servers, the tab's first row (under the scan setting until 2026-12-11)
        Push(Keys.Down, Keys.Delete);           // the server: Del asks
        Push(Keys.Char('y'), Keys.Enter);
        Push(Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));   // not the server in use: no reconnect (review #18)
        pane.Dispose();
        Assert.Empty(_settings.Current.LlmServers!);
        Assert.Contains(LlmServerText.RemovedNotice("vLLM box"), Output);
    }

    /// <summary>
    /// Removing the server in use clears Model › Server and Model › Model ID with it, so the next connect scans (2026-12-10, review #24, the user's call), and the
    /// question says so; the pane reconnects.
    /// </summary>
    [Fact]
    public async Task LlmServers_RemovingTheServerInUse_ClearsLlmUrlAndModel()
    {
        _settings.Update(d =>
        {
            d.LlmServers = [new SelfHostedServer("http://10.0.0.5:8000/v1", "vLLM box", "sk-old")];
            d.LlmUrl = "http://10.0.0.5:8000/v1";
            d.LlmModel = "qwen";
        });
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.SelfHosted);
        Push(Keys.Enter);                       // Saved servers, the tab's first row
        Push(Keys.Down, Keys.Delete);           // the server in use: Del asks, the second line saying what goes with it
        Push(Keys.Char('y'), Keys.Enter);
        Push(Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));
        pane.Dispose();
        Assert.Empty(_settings.Current.LlmServers!);
        Assert.Equal(("", ""), (_settings.Current.LlmUrl, _settings.Current.LlmModel));
    }

    /// <summary>The server in use whose URL is edited moves Model › Server with it, its model kept (2026-12-10, review #16).</summary>
    [Fact]
    public async Task LlmServers_EditingTheInUseServersUrl_MovesLlmUrl()
    {
        _settings.Update(d =>
        {
            d.LlmServers = [new SelfHostedServer("http://10.0.0.5:8000/v1", "vLLM box")];
            d.LlmUrl = "http://10.0.0.5:8000/v1";
            d.LlmModel = "qwen";
        });
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.SelfHosted);
        Push(Keys.Enter);                       // Saved servers, the tab's first row
        Push(Keys.Down, Keys.Enter);            // the server's page, on URL
        Push(Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);
        _console.Input.PushText("http://10.0.0.6:8000/v1");
        Push(Keys.Enter, Keys.Escape);          // leave: Keep editing / Save / Discard
        Push(Keys.Down, Keys.Enter);            // Save
        Push(Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));
        pane.Dispose();
        Assert.Equal("http://10.0.0.6:8000/v1", Assert.Single(_settings.Current.LlmServers!).Url);
        Assert.Equal(("http://10.0.0.6:8000/v1", "qwen"), (_settings.Current.LlmUrl, _settings.Current.LlmModel));
    }

    /// <summary>A URL moved to another host leaves the saved key behind (2026-12-11, review #23): the key is never sent to the new host.</summary>
    [Fact]
    public async Task LlmServers_AUrlMovedToAnotherHost_DropsTheKey()
    {
        _settings.Update(d => d.LlmServers = [new SelfHostedServer("http://10.0.0.5:8000/v1", "vLLM box", "dpapi:AQAA")]);
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.SelfHosted);
        Push(Keys.Enter);                       // Saved servers, the tab's first row
        Push(Keys.Down, Keys.Enter);            // the server's page, on URL
        Push(Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);
        _console.Input.PushText("http://10.0.0.6:8000/v1");
        Push(Keys.Enter, Keys.Escape);          // leave: Keep editing / Save / Discard
        Push(Keys.Down, Keys.Enter);            // Save
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        var entry = Assert.Single(_settings.Current.LlmServers!);
        Assert.Equal(("http://10.0.0.6:8000/v1", null), (entry.Url, entry.ApiKey));
    }

    /// <summary>
    /// A save finds its entry by URL (2026-12-11, review #24): a key another writer saved while the page was open is kept, and the entry isn't
    /// added a second time.
    /// </summary>
    [Fact]
    public async Task LlmServers_ASaveAfterAnotherWriter_KeepsItsKey_AndOneEntry()
    {
        _settings.Update(d => d.LlmServers = [new SelfHostedServer("http://10.0.0.5:8000/v1")]);
        var (menu, pane) = PaneMenu();
        bool written = false;
        menu.LlmServerProbe = (url, _, _) =>
        {
            if (!written)
            {
                written = true;
                _settings.Update(d => d.LlmServers = [new SelfHostedServer("http://10.0.0.5:8000/v1", null, "dpapi:OTHER")]);   // another copy's save
            }

            return Task.FromResult(new ProbeResult(url.Port == 8000, url.Port == 8000 ? ["qwen"] : Array.Empty<string>(), ""));
        };
        GoTo(SettingsTab.SelfHosted);
        Push(Keys.Enter);                       // Saved servers, the tab's first row
        Push(Keys.Down, Keys.Enter);            // the server's page, on URL
        Push(Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);
        _console.Input.PushText("10.0.0.5");     // no port: looked up, the same server found
        Push(Keys.Enter, Keys.Down, Keys.Enter); // the Name row
        _console.Input.PushText("box");
        Push(Keys.Enter, Keys.Escape);
        Push(Keys.Down, Keys.Enter);            // Save
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        var entry = Assert.Single(_settings.Current.LlmServers!);
        Assert.Equal(("http://10.0.0.5:8000/v1", "box", "dpapi:OTHER"), (entry.Url, entry.Name, entry.ApiKey));
    }

    [Fact]
    public void ApiKeyRows_ArePinned()
    {
        Assert.Equal("none", SettingsMenu.FieldValue(SettingsField.LlmServers, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("2: gaming PC, 10.0.0.5:8000", SettingsMenu.FieldValue(SettingsField.LlmServers,
            new AppSettingsData { LlmServers = [new("http://192.168.1.101:1234/v1", "gaming PC", "dpapi:AQAA"), new("http://10.0.0.5:8000/v1")] }, _settings.ProfileDirectory));
        Assert.Equal("The server's key was saved unencrypted: no DPAPI.", SettingsMenu.LlmApiKeyPlainWarning("no DPAPI"));
        Assert.Equal("API key", SettingsMenu.FieldName(SettingsField.HomeAssistantToken));   // "token" until 2026-09-28 (the user's call)
        Assert.Equal("HomeAssistant › API key saved unencrypted: no DPAPI.", SettingsMenu.HomeAssistantTokenPlainWarning("no DPAPI"));
    }

    [Fact]
    public async Task EditUrl_EmptyIsAllowed_AndMeansProbe()
    {
        _settings.Update(d => d.LlmUrl = "http://old:1");
        Down(2);
        Push(Keys.Enter);                       // Model › Server, third row (Profile, then Memory)
        for (int i = 0; i < 12; i++)
        {
            Push(Keys.Backspace);
        }

        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("", _settings.Current.LlmUrl);
        Assert.Contains("(not set; your saved servers)", Output);
    }

    [Fact]
    public async Task EditText_Escape_KeepsTheOldValue()
    {
        Down(3);
        Push(Keys.Enter);                       // Model › Model ID
        _console.Input.PushText("typo");
        Push(Keys.Escape);                      // one ESC keeps the saved value, typed text or not
        Push(Keys.Escape);                      // leave the menu

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("", _settings.Current.LlmModel);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task BadTimeout_IsRejected_AndTheOldValueKept()
    {
        Down(6);
        Push(Keys.Enter);                       // LLM request timeout (row 7), shows "3600"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("abc");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(3600, _settings.Current.LlmRequestTimeoutSeconds);
        Assert.Contains(SettingsMenu.LlmRequestTimeoutRangeError, Output);
        Assert.Contains("keeping 3600", Output);
    }

    [Fact]
    public async Task RequestTimeout_OverAnHour_IsRejected()
    {
        _console.Profile.Width = 240;
        Down(6);
        Push(Keys.Enter);                       // LLM request timeout (row 7), shows "3600"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("3601");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(3600, _settings.Current.LlmRequestTimeoutSeconds);
        Assert.Contains("Request timeout must be more than 0 and at most 3600 seconds; keeping 3600.", Output);
    }

    [Fact]
    public async Task GoodTimeout_IsSaved_InvariantCulture()
    {
        Down(7);
        Push(Keys.Enter);                       // LLM turn timeout (row 8) "21600"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("120.5");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(120.5, _settings.Current.LlmTurnTimeoutSeconds);
    }

    [Theory]
    [InlineData("3601", 3601, SettingsChanges.Llm)]      // over the request ceiling, under the turn's
    [InlineData("21601", 21600, SettingsChanges.None)]
    public async Task TurnTimeout_HasItsOwnCeiling(string typed, double expected, SettingsChanges changes)
    {
        _console.Profile.Width = 240;
        Down(7);
        Push(Keys.Enter);                       // LLM turn timeout (row 8) "21600"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText(typed);
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(changes, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(expected, _settings.Current.LlmTurnTimeoutSeconds);
        if (changes == SettingsChanges.None)
        {
            Assert.Contains("Turn timeout must be more than 0 and at most 21600 seconds; keeping 21600.", Output);
        }
    }

    [Fact]
    public async Task ContextLength_IsRow25_Typed_AnLlmChange_ZeroForTheServersFigure()
    {
        Down(24);
        Push(Keys.Enter);                       // Model › Context length (the last row) shows "0"
        Push(Keys.Backspace);
        _console.Input.PushText("32768");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(32_768, _settings.Current.LlmContextLength);
        Assert.Contains("  · 🖥️ Context length: 32,768 tokens", Output);
    }

    /// <summary>The picture budget (2026-10-03): two typed rows, 20 pictures and 24 MB by default, 0 = no cap, out of range refused; no reconnect.</summary>
    [Fact]
    public async Task ThePictureBudgetRows_AreTyped_ZeroIsNoCap_OutOfRangeRefused()
    {
        _console.Profile.Width = 240;
        Assert.Equal("Max images", SettingsMenu.FieldName(SettingsField.LlmPictureKeep));
        Assert.Equal("Max images size", SettingsMenu.FieldName(SettingsField.LlmPictureMegabytes));
        Assert.Equal("20 pictures", SettingsMenu.FieldValue(SettingsField.LlmPictureKeep, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("24 MB", SettingsMenu.FieldValue(SettingsField.LlmPictureMegabytes, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("no cap", SettingsMenu.FieldValue(SettingsField.LlmPictureKeep, new AppSettingsData { LlmPictureKeep = 0 }, _settings.ProfileDirectory));
        Assert.Equal("no cap", SettingsMenu.FieldValue(SettingsField.LlmPictureMegabytes, new AppSettingsData { LlmPictureMegabytes = 0 }, _settings.ProfileDirectory));
        Assert.Equal("20", SettingsMenu.EditableValue(SettingsField.LlmPictureKeep, new AppSettingsData()));
        Assert.Equal("must be 0 to 500 pictures (0 = no cap)", SettingsMenu.LlmPictureKeepRangeError);
        Assert.Equal("must be 0 to 1000 MB (0 = no cap)", SettingsMenu.LlmPictureMegabytesRangeError);
        Assert.False(SettingsMenu.IsToggle(SettingsField.LlmPictureKeep) || SettingsMenu.IsLlmField(SettingsField.LlmPictureKeep) || SettingsMenu.IsLlmField(SettingsField.LlmPictureMegabytes));

        Down((int)SettingsField.LlmPictureKeep);
        Push(Keys.Enter, Keys.Backspace, Keys.Backspace);       // "20" gone
        _console.Input.PushText("501");
        Push(Keys.Enter);                                       // refused
        Push(Keys.Enter, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("8");
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Backspace, Keys.Backspace);   // Model › Max images (MB): "24" gone
        _console.Input.PushText("0");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(8, _settings.Current.LlmPictureKeep);
        Assert.Equal(0, _settings.Current.LlmPictureMegabytes);
        Assert.Contains("Max images " + SettingsMenu.LlmPictureKeepRangeError + "; keeping 20.", Output);
    }

    /// <summary>The clean passes (2026-10-17): a typed row under the gap passes, 2 by default, 1 to 5, out of range refused; no reconnect.</summary>
    [Fact]
    public async Task ThePlanGapCleanPassesRow_IsTyped_OneToFive_OutOfRangeRefused()
    {
        _console.Profile.Width = 240;
        Assert.Equal("Clean streak", SettingsMenu.FieldName(SettingsField.PlanGapCleanPasses));   // "Plan gap clean passes" until 2026-12-05 (the user's ask)
        Assert.Equal("1 pass", SettingsMenu.FieldValue(SettingsField.PlanGapCleanPasses, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("2 passes", SettingsMenu.FieldValue(SettingsField.PlanGapCleanPasses, new AppSettingsData { PlanGapCleanPasses = 2 }, _settings.ProfileDirectory));
        Assert.Equal("1", SettingsMenu.EditableValue(SettingsField.PlanGapCleanPasses, new AppSettingsData()));
        Assert.Equal("must be 1 to 5 passes", SettingsMenu.PlanGapCleanPassesRangeError);
        Assert.False(SettingsMenu.IsToggle(SettingsField.PlanGapCleanPasses) || SettingsMenu.IsLlmField(SettingsField.PlanGapCleanPasses));

        Down((int)SettingsField.PlanGapCleanPasses);
        Push(Keys.Enter, Keys.Backspace);       // "1" gone
        _console.Input.PushText("0");
        Push(Keys.Enter);                       // refused
        Push(Keys.Enter, Keys.Backspace);
        _console.Input.PushText("3");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(3, _settings.Current.PlanGapCleanPasses);
        Assert.Contains("Clean streak " + SettingsMenu.PlanGapCleanPassesRangeError + "; keeping 1.", Output);
    }

    /// <summary>Whether a gap pass may ask (2026-10-18): a toggle right under the clean passes in the Gap review run (Plan mode until 2026-11-23), on by default; its on/off picker turns it off, no reconnect.</summary>
    [Fact]
    public async Task ThePlanGapAskUserRow_IsAToggle_UnderTheCleanPasses_ThePickerTurnsItOff()
    {
        Assert.Equal("Ask user", SettingsMenu.FieldName(SettingsField.PlanGapAskUser));   // "Plan gap ask user" until 2026-12-05
        Assert.True(SettingsMenu.IsToggle(SettingsField.PlanGapAskUser));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.PlanGapAskUser));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.PlanGapAskUser, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.PlanGapAskUser, new AppSettingsData { PlanGapAskUser = false }, _settings.ProfileDirectory));
        var automation = SettingsMenu.TabFields[(int)SettingsTab.Plans].ToList();   // Servers › Common until 2026-10-21
        Assert.Equal(automation.IndexOf(SettingsField.PlanGapCleanPasses) + 1, automation.IndexOf(SettingsField.PlanGapAskUser));   // Confirm focus by change between from 2026-11-18 to 2026-11-23
        var plan = SettingsMenu.TabSections[SettingsTab.Plans].Single(s => s.Title == "Gap review");
        Assert.Equal(SettingsField.PlanGapPasses, plan.First);

        Down((int)SettingsField.PlanGapAskUser);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker: on under the cursor, off picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.False(_settings.Current.PlanGapAskUser);
        Assert.Contains(SettingsMenu.ToggleDescribe(SettingsField.PlanGapAskUser, false), Output);
    }

    /// <summary>
    /// Confirm focus by change (2026-11-18, Phase 3 item 3, the user's call: one row for gap reviews and code audits, off by default): a toggle under
    /// a heading of its own since 2026-11-23 (the user's ask; under the clean passes in Plan mode until then), right after the Code audit rows and before
    /// the Ralph loop's on Plans since 2026-12-05 (the user's order; last on Automation until then); its on/off picker turns it on, no reconnect.
    /// </summary>
    [Fact]
    public async Task TheConfirmFocusByChangeRow_IsAToggle_InASectionOfItsOwn_AfterCodeAudit_OffByDefault_ThePickerTurnsItOn()
    {
        Assert.Equal("Confirm focus by change", SettingsMenu.FieldName(SettingsField.ConfirmFocusByChange));
        Assert.True(SettingsMenu.IsToggle(SettingsField.ConfirmFocusByChange));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.ConfirmFocusByChange));
        Assert.False(new AppSettingsData().ConfirmFocusByChange);
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ConfirmFocusByChange, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ConfirmFocusByChange, new AppSettingsData { ConfirmFocusByChange = true }, _settings.ProfileDirectory));
        var automation = SettingsMenu.TabFields[(int)SettingsTab.Plans].ToList();
        Assert.Equal(automation.IndexOf(SettingsField.CodeAuditStopTone) + 1, automation.IndexOf(SettingsField.ConfirmFocusByChange));
        Assert.Equal(automation.IndexOf(SettingsField.ConfirmFocusByChange) + 1, automation.IndexOf(SettingsField.RalphLoopReviewer));   // the Ralph loop last since 2026-12-05
        Assert.Equal(SettingsField.RalphLoopStopTone, automation[^1]);
        Assert.Equal("Gap reviews and code audits", SettingsMenu.TabSections[SettingsTab.Plans].Last(s => automation.IndexOf(s.First) <= automation.IndexOf(SettingsField.ConfirmFocusByChange)).Title);

        Down((int)SettingsField.ConfirmFocusByChange);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker: off under the cursor, on picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.True(_settings.Current.ConfirmFocusByChange);
        Assert.Contains(SettingsMenu.ToggleDescribe(SettingsField.ConfirmFocusByChange, true), Output);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("32k")]
    [InlineData("4096.5")]
    public async Task BadContextLength_IsRejected_AndTheOldValueKept(string typed)
    {
        _console.Profile.Width = 240;           // the whole error on one row
        _settings.Update(d => d.LlmContextLength = 8_192);
        Down(24);
        Push(Keys.Enter);                       // shows "8192"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText(typed);
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(8_192, _settings.Current.LlmContextLength);
        Assert.Contains(SettingsMenu.ContextLengthRangeError, Output);
        Assert.Contains("keeping 8192", Output);
    }

    [Fact]
    public async Task MaxToolIterations_IsRow32_Typed_NoReconnect_AndZeroIsRefused()
    {
        _console.Profile.Width = 240;
        Down(31);
        Push(Keys.Enter);                       // Model › Max tool iterations shows "10000"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("0");
        Push(Keys.Enter);                       // refused, the row stays open with "10000"
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("20");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(20, _settings.Current.LlmMaxToolIterations);
        Assert.Contains(SettingsMenu.MaxToolIterationsRangeError, Output);
        Assert.Contains("keeping 10000", Output);
        Assert.Contains("  · 🖥️ Max tool iterations: 20 round trips", Output);
    }

    [Fact]
    public async Task PushToTalkKey_IsRow23_APicker_AndAVoiceChange()
    {
        Down(21);
        Push(Keys.Enter);                                                   // Push-to-talk key "F4" (row 22): the picker opens on F4
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // F8 (F9 and F10 are chords since 2026-10-05)
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("F8", _settings.Current.SttPushToTalkKey);
        Assert.Contains(Breadcrumb("STT push-to-talk key"), Output);
        Assert.Contains("  · STT push-to-talk key: F8", Output);
        Assert.Contains("F4  the default", Output);
        Assert.DoesNotContain("F11", Output);   // only the listed keys are offered
    }

    [Fact]
    public async Task PushToTalkKey_OpensOnTheSavedKey_AndPicksTheOneBelow()
    {
        _settings.Update(d => d.SttPushToTalkKey = "Insert");
        Down(21);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // Insert → Home

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("Home", _settings.Current.SttPushToTalkKey);
    }

    [Fact]
    public async Task PushToTalkKey_EscapeKeepsTheSavedKey()
    {
        _settings.Update(d => d.SttPushToTalkKey = "Insert");
        Down(21);
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("Insert", _settings.Current.SttPushToTalkKey);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public void PushToTalkKeys_ArePinned()
    {
        Assert.Equal(
            new[]
            {
                ConsoleKey.F1, ConsoleKey.F2, ConsoleKey.F3, ConsoleKey.F4, ConsoleKey.F5, ConsoleKey.F6, ConsoleKey.F7, ConsoleKey.F8,
                ConsoleKey.Insert, ConsoleKey.Home, ConsoleKey.End, ConsoleKey.PageUp, ConsoleKey.PageDown,
            },
            SettingsMenu.PushToTalkKeys);
        Assert.Equal("Insert", SettingsMenu.PushToTalkLabel(ConsoleKey.Insert));
        Assert.StartsWith("F4", SettingsMenu.PushToTalkLabel(ConsoleKey.F4));
        Assert.Contains("the default", SettingsMenu.PushToTalkLabel(ConsoleKey.F4));
    }

    [Fact]
    public async Task WakePhrase_IsRow18_NormalisedValidated_AndAVoiceChange()
    {
        _console.Profile.Width = 240;
        Down(17);
        Push(Keys.Enter);                       // Wake phrase "hey neon"
        for (int i = 0; i < 8; i++)
        {
            Push(Keys.Backspace);
        }

        _console.Input.PushText("  Hey   JARVIS ");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // the cursor stays on the row: "hey jarvis"
        for (int i = 0; i < 10; i++)
        {
            Push(Keys.Backspace);
        }

        _console.Input.PushText("neon 2");      // a digit: rejected
        Push(Keys.Enter);
        Push(Keys.Enter);
        for (int i = 0; i < 10; i++)
        {
            Push(Keys.Backspace);
        }

        _console.Input.PushText("one two three four");   // too many words: rejected
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("hey jarvis", _settings.Current.SttWakePhrase);
        Assert.Contains("  · STT wake phrase: hey jarvis", Output);
        Assert.Equal(2, Output.Split(SettingsMenu.WakePhraseError).Length - 1);
        Assert.Contains("keeping hey jarvis", Output);
    }

    [Fact]
    public async Task WakeWordToggle_IsRow17_AndAVoiceChange()
    {
        Down(16);
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked          // Wake word: off -> on

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));
        Assert.True(_settings.Current.SttWake);
    }

    [Fact]
    public async Task InterruptToggle_IsRow19_AndAVoiceChange()
    {
        _settings.Update(d => d.SttWake = true);   // the interrupt needs the wake word
        Down(18);
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked          // Interrupt: off -> on

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));
        Assert.True(_settings.Current.SttInterrupt);
        Assert.Contains("  · STT interrupt: on", Output);
    }

    [Fact]
    public async Task InterruptToggle_WithTheWakeWordOff_IsRefused()
    {
        Down(18);
        Push(Keys.Enter, Keys.Escape);          // Interrupt: off -> refused

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.False(_settings.Current.SttInterrupt);
        Assert.Contains("  · " + ChatScreen.InterruptNeedsWakeNotice, Output);
        Assert.DoesNotContain("STT interrupt: on", Output);
    }

    [Fact]
    public async Task WakeWordToggle_Off_TakesTheInterruptDown_AndSaysSo()
    {
        _settings.Update(d => { d.SttWake = true; d.SttInterrupt = true; });
        Down(16);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked          // Wake word: on -> off

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));
        Assert.False(_settings.Current.SttWake);
        Assert.False(_settings.Current.SttInterrupt);
        Assert.Contains("  · STT wake: off", Output);
        Assert.Contains("  · " + ChatScreen.InterruptOffWithWakeNotice, Output);
    }

    [Theory]
    [InlineData("neon", true)]
    [InlineData("  Hey   Neon ", true)]
    [InlineData("hey there neon", true)]
    [InlineData("one two three four", false)]
    [InlineData("neon 2", false)]
    [InlineData("neon!", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void IsWakePhraseCandidate_AcceptsOneToThreeWordsOfLetters(string? phrase, bool accepted)
    {
        Assert.Equal(accepted, SettingsMenu.IsWakePhraseCandidate(phrase));
    }

    [Theory]
    [InlineData(ConsoleKey.F1, true)]
    [InlineData(ConsoleKey.F4, true)]
    [InlineData(ConsoleKey.F8, true)]
    [InlineData(ConsoleKey.F9, false)]       // /camera snap's chord since 2026-10-05
    [InlineData(ConsoleKey.F10, false)]      // /screen's
    [InlineData(ConsoleKey.Insert, true)]
    [InlineData(ConsoleKey.Home, true)]
    [InlineData(ConsoleKey.End, true)]
    [InlineData(ConsoleKey.PageUp, true)]
    [InlineData(ConsoleKey.PageDown, true)]
    [InlineData(ConsoleKey.F11, false)]      // the terminal's fullscreen key
    [InlineData(ConsoleKey.F12, false)]
    [InlineData(ConsoleKey.Pause, false)]
    [InlineData(ConsoleKey.Delete, false)]   // the line's own editing key
    [InlineData(ConsoleKey.A, false)]
    [InlineData(ConsoleKey.D7, false)]
    [InlineData(ConsoleKey.NumPad3, false)]
    [InlineData(ConsoleKey.OemPeriod, false)]
    [InlineData(ConsoleKey.Spacebar, false)]
    [InlineData(ConsoleKey.Enter, false)]
    [InlineData(ConsoleKey.Escape, false)]
    [InlineData(ConsoleKey.Backspace, false)]
    [InlineData(ConsoleKey.Tab, false)]
    public void IsPushToTalkCandidate_IsTheListedKeys(ConsoleKey key, bool accepted)
    {
        Assert.Equal(accepted, SettingsMenu.IsPushToTalkCandidate(key));
    }

    [Fact]
    public async Task WhisperModel_IsRow24_APicker_AndAVoiceChange()
    {
        Down(22);
        Push(Keys.Enter);                       // Whisper model "ggml-base.en.bin" (row 23): the picker opens on it
        Push(Keys.Down, Keys.Enter, Keys.Escape);   // ggml-small.en.bin

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("ggml-small.en.bin", _settings.Current.SttWhisperModel);
        Assert.Contains(Breadcrumb("STT Whisper model"), Output);
        Assert.Contains("  · STT Whisper model: ggml-small.en.bin", Output);
        Assert.Contains("ggml-base.en.bin   the default, 148 MB", Output);
        Assert.Contains("ggml-small.en.bin  most accurate, 488 MB", Output);
        Assert.DoesNotContain(ModelStore.WhisperModelError, Output);
    }

    [Fact]
    public async Task WhisperModel_OpensOnTheSavedName_UpPicksTheOneAbove()
    {
        _settings.Update(d => d.SttWhisperModel = "GGML-SMALL.EN.BIN");   // any case
        Down(22);
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // small → base

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("ggml-base.en.bin", _settings.Current.SttWhisperModel);
    }

    [Fact]
    public async Task WhisperModel_EscapeKeepsTheSavedName()
    {
        _settings.Update(d => d.SttWhisperModel = "ggml-small.en.bin");
        Down(22);
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("ggml-small.en.bin", _settings.Current.SttWhisperModel);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task WhisperModel_SavedPath_OpensOnTheFirstRow()
    {
        _settings.Update(d => d.SttWhisperModel = @"C:\models\ggml-x.bin");   // only the variable or a hand-edited file can hold a path
        Down(22);
        Push(Keys.Enter, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("ggml-tiny.en.bin", _settings.Current.SttWhisperModel);
    }

    [Fact]
    public async Task WhisperModel_RetiredShortName_OpensOnTheFirstRow()
    {
        _settings.Update(d => d.SttWhisperModel = "base.en");   // a profile saved before 2026-09-16: not mapped, the picker starts at the top
        Down(22);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("ggml-base.en.bin", _settings.Current.SttWhisperModel);
    }

    [Fact]
    public void WhisperModelLabel_IsPinned()
    {
        Assert.Equal("ggml-base.en.bin   " + Theme.DimMarkup("the default, 148 MB"), SettingsMenu.WhisperModelLabel("ggml-base.en.bin", 147_964_211));
        Assert.Equal("ggml-tiny.en.bin   " + Theme.DimMarkup("fastest, 78 MB"), SettingsMenu.WhisperModelLabel("ggml-tiny.en.bin", 77_691_713));
        Assert.Equal("ggml-small.en.bin  " + Theme.DimMarkup("most accurate, 488 MB"), SettingsMenu.WhisperModelLabel("ggml-small.en.bin", 487_601_967));
    }

    [Fact]
    public async Task VoskModel_IsRow50_APicker_AndAVoiceChange()
    {
        Down(49);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                       // Vosk model (row 53, the last): the picker opens on the default
        Push(Keys.Down, Keys.Enter, Keys.Escape);   // the lgraph model

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("vosk-model-en-us-0.22-lgraph", _settings.Current.SttVoskModel);
        Assert.Contains(Breadcrumb("STT Vosk model"), Output);
        Assert.Contains("  · STT Vosk model: vosk-model-en-us-0.22-lgraph", Output);
        Assert.Contains("vosk-model-small-en-us-0.15   the default, 41 MB", Output);
        Assert.Contains("vosk-model-en-us-0.22-lgraph  most accurate, 131 MB", Output);
        Assert.Contains("vosk-model-small-en-in-0.4    Indian English, 38 MB", Output);
        Assert.DoesNotContain(ModelStore.VoskModelError, Output);
    }

    [Fact]
    public async Task VoskModel_OpensOnTheSavedName_UpPicksTheOneAbove()
    {
        _settings.Update(d => d.SttVoskModel = "VOSK-MODEL-EN-US-0.22-LGRAPH");   // any case
        Down(49);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // lgraph → the default

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("vosk-model-small-en-us-0.15", _settings.Current.SttVoskModel);
    }

    [Fact]
    public async Task VoskModel_EscapeKeepsTheSavedName()
    {
        _settings.Update(d => d.SttVoskModel = "vosk-model-small-en-in-0.4");
        Down(49);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("vosk-model-small-en-in-0.4", _settings.Current.SttVoskModel);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task VoskModel_HandEditedName_OpensOnTheFirstRow()
    {
        _settings.Update(d => d.SttVoskModel = "vosk-model-en-us-0.22");   // a static-graph model, never offered: only a hand edit can hold it
        Down(49);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("vosk-model-small-en-us-0.15", _settings.Current.SttVoskModel);
    }

    [Fact]
    public void VoskModelLabel_IsPinned()
    {
        Assert.Equal("vosk-model-small-en-us-0.15   " + Theme.DimMarkup("the default, 41 MB"), SettingsMenu.VoskModelLabel("vosk-model-small-en-us-0.15", 41_205_931));
        Assert.Equal("vosk-model-en-us-0.22-lgraph  " + Theme.DimMarkup("most accurate, 131 MB"), SettingsMenu.VoskModelLabel("vosk-model-en-us-0.22-lgraph", 130_557_655));
        Assert.Equal("vosk-model-small-en-in-0.4    " + Theme.DimMarkup("Indian English, 38 MB"), SettingsMenu.VoskModelLabel("vosk-model-small-en-in-0.4", 37_573_330));
    }

    [Fact]
    public async Task TtsSpeed_IsSaved_AndRangeChecked()
    {
        Down(14);
        Push(Keys.Enter);                       // TTS speed "1.2" (row 14, after TTS voice mix (%))
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("1.5");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // the cursor stays on the row just edited: "1.5"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("9");
        Push(Keys.Enter, Keys.Escape);

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Equal(1.5, _settings.Current.TtsSpeed);
        Assert.Contains("  · TTS speed: 1.5", Output);
        Assert.Contains(SettingsMenu.TtsSpeedRangeError, Output);
        Assert.Contains("keeping 1.5", Output);
    }

    /// <summary>
    /// What /usage asks before a Space flip (2026-11-29, the review of 48472034's #52): the overriding flag or variable while it holds, else
    /// null; the embedded switch turned on is the one the override forces, so it holds nothing back.
    /// </summary>
    [Fact]
    public void OverriddenNow_NamesTheOverride_WhileItHolds()
    {
        Assert.Null(_menu.OverriddenNow(SettingsField.FileTools));
        _overrides[SettingsField.FileTools] = "--no-files";
        Assert.Equal("--no-files", _menu.OverriddenNow(SettingsField.FileTools));

        _overrides[SettingsField.EmbeddedLlmServer] = "--url";
        _settings.Update(d => d.EmbeddedLlmServer = true);
        Assert.Null(_menu.OverriddenNow(SettingsField.EmbeddedLlmServer));
    }

    [Fact]
    public async Task OverriddenField_IsLabelled_AndSavingWarns()
    {
        _overrides[SettingsField.LlmModel] = EnvironmentOverrides.LlmModelVariable;
        Down(3);
        Push(Keys.Enter);
        _console.Input.PushText("m");
        Push(Keys.Enter, Keys.Escape);

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Contains("(overridden by NEONSIDEKICK_LLM_MODEL)", Output);
        Assert.Contains("  ! " + SettingsMenu.OverrideNotice(EnvironmentOverrides.LlmModelVariable), Output);
    }

    [Fact]
    public async Task NonInteractiveConsole_PrintsTheGuard_NotAnException()
    {
        using var plain = new TestConsole();
        plain.Profile.Width = 200;
        var transcript = new TranscriptRenderer(plain);
        var menu = new SettingsMenu(plain, _settings, _ => null, new InputLine(plain, new KeySource(plain.Input)), transcript, _speech, NoPane(plain));

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));
        Assert.False(await menu.PickModelAsync(Session(), "", CancellationToken.None));
        Assert.Contains(SettingsMenu.MenusNeedTerminalError, plain.Output);
    }

    [WindowsFact]
    public void Labels_ArePinned()
    {
        // The eight switches that went off by default on 2026-09-29 as they were: the rows below were pinned with them on.
        var data = PreFlipDefaults.Data();
        data.LlmApiKey = "sk-secret";
        data.LlmUrl = "";
        // The label column is the longest name plus two spaces, computed ("STT interrupt echo guard" once touched "100 %" when it was a hand-kept number).
        int longest = Enum.GetValues<SettingsField>().Max(f => SettingsMenu.FieldName(f).Length);
        Assert.Equal(32, longest);   // "Docker container post-stop delay" since 2026-12-20 (the units are in the values); "Docker container post-stop delay (s)" since 2026-11-23 (the user's ask: Container…); "Reflection edit installed skills", 33 (2026-10-13, with "Botchat ComfyUI limited workflows" until it became "Botchat limited workflows" on 2026-10-27; when the external-skills row lost its Use); before then "External skills (.agents\\skills)" (again since later on 2026-10-10, when "Claude Code slash command permissions", 37, became "Anthropic › /claude command › Permissions", the user's call; that one from 2026-10-10, when the advisor tool's rows went; "Claude Code advisor tool calls per turn", 39, from 2026-10-09; "Claude CLI …", 38, from 2026-10-04; the skills one from 2026-09-16; "Ask › Max choices per question", 28, before)
        Assert.Equal(34, SettingsMenu.LabelWidth);
        Assert.Equal(longest + 2, SettingsMenu.LabelWidth);
        Assert.Equal("Request timeout", SettingsMenu.FieldName(SettingsField.LlmRequestTimeoutSeconds));
        Assert.Equal("Turn timeout", SettingsMenu.FieldName(SettingsField.LlmTurnTimeoutSeconds));
        Assert.Equal("Server                            [#EFE6FF](not set; your saved servers)[/]", SettingsMenu.FieldLabel(SettingsField.LlmUrl, data, _settings.ProfileDirectory, null));
        Assert.Equal("Saved servers                     [#EFE6FF]1: 127.0.0.1:1234[/][#9A8BB8]  (overridden by X)[/]", SettingsMenu.FieldLabel(SettingsField.LlmServers, data, _settings.ProfileDirectory, "X"));
        Assert.Equal("Request timeout                   [#EFE6FF]3,600 seconds[/]", SettingsMenu.FieldLabel(SettingsField.LlmRequestTimeoutSeconds, data, _settings.ProfileDirectory, null));
        Assert.Equal("(none)", SettingsMenu.Mask(""));
        Assert.Equal("••••", SettingsMenu.Mask("abcd"));
        Assert.Equal("3,600 seconds", SettingsMenu.FieldValue(SettingsField.LlmRequestTimeoutSeconds, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.TtsOutput, data, _settings.ProfileDirectory));   // off by default
        Assert.Equal("1.2", SettingsMenu.FieldValue(SettingsField.TtsSpeed, data, _settings.ProfileDirectory));   // 1.0 until 2026-09-18
        Assert.Equal("1.25", SettingsMenu.Speed(1.25));
        Assert.True(SettingsMenu.IsLlmField(SettingsField.LlmServers));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.TtsVoice));
        Assert.True(SettingsMenu.IsTtsField(SettingsField.TtsSpeed));
        Assert.True(SettingsMenu.IsTtsField(SettingsField.TtsOutput));
        Assert.False(SettingsMenu.IsTtsField(SettingsField.SttInput));
        Assert.True(SettingsMenu.IsVoiceField(SettingsField.SttInput));
        Assert.True(SettingsMenu.IsVoiceField(SettingsField.SttPushToTalkKey));
        Assert.True(SettingsMenu.IsVoiceField(SettingsField.SttWhisperModel));
        Assert.True(SettingsMenu.IsVoiceField(SettingsField.SttVoskModel));
        Assert.False(SettingsMenu.IsToggle(SettingsField.SttVoskModel));
        Assert.Equal("STT Vosk model", SettingsMenu.FieldName(SettingsField.SttVoskModel));
        Assert.Equal("vosk-model-small-en-us-0.15", SettingsMenu.FieldValue(SettingsField.SttVoskModel, data, _settings.ProfileDirectory));
        Assert.True(SettingsMenu.IsVoiceField(SettingsField.SttWakePhrase));
        Assert.True(SettingsMenu.IsVoiceField(SettingsField.SttWake));
        Assert.Equal("ggml-base.en.bin", SettingsMenu.FieldValue(SettingsField.SttWhisperModel, data, _settings.ProfileDirectory));
        // The menu order, top to bottom: the row order is the enum order and every Down(n) above counts on it.
        Assert.Equal(
            new[]
            {
                SettingsField.Profile, SettingsField.MemoryMode, SettingsField.LlmUrl, SettingsField.LlmModel, SettingsField.LlmServers, SettingsField.LlmReasoning, SettingsField.LlmRequestTimeoutSeconds,
                SettingsField.LlmTurnTimeoutSeconds, SettingsField.TtsOutput, SettingsField.TtsHttpUrl, SettingsField.TtsVoicePreset, SettingsField.TtsVoice, SettingsField.TtsVoice2,
                SettingsField.TtsVoiceMix, SettingsField.TtsSpeed,
                SettingsField.SttInput, SettingsField.SttWake, SettingsField.SttWakePhrase,
                SettingsField.SttInterrupt, SettingsField.SttInterruptEchoGuard, SettingsField.SttInterruptConfirmMs, SettingsField.SttPushToTalkKey, SettingsField.SttWhisperModel,
                SettingsField.WorkingDirectory, SettingsField.LlmContextLength,   // CopyUserPrompt and ShowImageThumbnails retired (2026-12-05)
                SettingsField.LlmCompactType, SettingsField.LlmCompactKeepRecent, SettingsField.LlmAutoCompactPercent, SettingsField.LlmMaxTurns, SettingsField.LlmToolCompactType, SettingsField.LlmOfferTools, SettingsField.LlmMaxToolIterations, SettingsField.TranscriptThumbnails,   // ImageThumbnailSize until 2026-12-05
                SettingsField.FileTreeMaxLength, SettingsField.FileTreeShowSizes, SettingsField.LlmUseFunVerbs,   // LlmScanMode after it until 2026-12-11
                SettingsField.WebTools, SettingsField.WebBrowserMode, SettingsField.WebBrowserPath, SettingsField.WebBrowserNetworkMode, SettingsField.WebSearxngUrl, SettingsField.WebSearchMaxResults,
                SettingsField.TtsVoicePreview, SettingsField.FileTools, SettingsField.WebSearchMethod,
                SettingsField.AskUser, SettingsField.AskMaxQuestions, SettingsField.AskMaxChoices, SettingsField.TtsSource, SettingsField.SttVoskModel, SettingsField.FileMentionFolderMode,
                SettingsField.AgentSkills, SettingsField.ExternalSkills, SettingsField.SkillCompactMode, SettingsField.TranscriptMarkdown, SettingsField.PastePreviewLines,
                SettingsField.SkillHashMention,
                SettingsField.ReflectionAutoLearn, SettingsField.ReflectionReasoning, SettingsField.ReflectionWindow, SettingsField.ReflectionMinToolCalls, SettingsField.ReflectionMaxRequests,
                SettingsField.HideExitAutocomplete, SettingsField.CommandTypoIntercept, SettingsField.WelcomeSplash, SettingsField.ShowHeader, SettingsField.ShowWorkingDirectory,
                SettingsField.QueueMode, SettingsField.QueueCancelMode,
                SettingsField.SessionLogging, SettingsField.SessionRetentionDays, SettingsField.SessionNamingMode, SettingsField.SessionShowName, SettingsField.PrivateAtStart, SettingsField.PrivatePictures, SettingsField.PrivateDeletes, SettingsField.PrivateLearning, SettingsField.SessionTool, SettingsField.SessionSearchMaxResults,
                SettingsField.ToolsDollarMention, SettingsField.ReflectionCooldownMinutes, SettingsField.ReflectionIncludesSessions, SettingsField.ReflectionCooldownMode,
                SettingsField.DraftEditor, SettingsField.FileViewImageMaxPerCall,
                SettingsField.McpServers, SettingsField.McpConnectTimeoutSeconds, SettingsField.GitLibTools, SettingsField.GitLibDiffMaxLines, SettingsField.GitLibLogMaxCommits,
                SettingsField.ShellCommandPolicy, SettingsField.ShellCommandAllowed, SettingsField.ShellDefault, SettingsField.ShellTimeoutSeconds, SettingsField.ShellForegroundCapSeconds, SettingsField.ShellOutputMaxChars,
                SettingsField.ShellCodeLanguages, SettingsField.ShellCodeTimeoutSeconds,
                SettingsField.LlmCompactShowSummary, SettingsField.GitLibEmail, SettingsField.GitLibName, SettingsField.FileBrowserMode, SettingsField.ToolbarItems, SettingsField.ShellPolice,
                SettingsField.ToolCollapseCount, SettingsField.CodeCollapseCount,
                SettingsField.ObsidianTools, SettingsField.ObsidianVault, SettingsField.ObsidianAllowDelete,
                SettingsField.SqlTools, SettingsField.SqlMode, SettingsField.SqlStatementsAllowed, SettingsField.SqlQueryMaxRows, SettingsField.SqlQueryTimeoutSeconds, SettingsField.SqlConnectionsOffered, SettingsField.Theme,
                SettingsField.ComfyTools, SettingsField.ComfyUrl, SettingsField.ComfyTimeoutSeconds, SettingsField.ComfyWorkflowsOffered, SettingsField.ComfyTest, SettingsField.ImageEditor, SettingsField.ComfyMaxPicturesPerCall, SettingsField.ComfyReinforceNegatives, SettingsField.ComfyShowPrompts, SettingsField.ComfyPictureStrip,
                SettingsField.ReflectionYieldsToTurns,
                SettingsField.BotChatImageMode, SettingsField.BotChatImageAsync,   // BotChatImages and BotChatTxt2ImgWorkflow until later on 2026-10-04
                SettingsField.BotChatLlmMode,
                SettingsField.LlmMidTurnUsage,
                SettingsField.KeepMessageHistory,
                SettingsField.BotChatNonTtsDelaySeconds,
                SettingsField.ShellPreferNative,
                SettingsField.LlmShowThinking,
                SettingsField.ClaudeCodeExecutable, SettingsField.ClaudeCodePermissions, SettingsField.ClaudeCodeModel, SettingsField.ClaudeCodeEffort,
                SettingsField.AnthropicApi, SettingsField.AnthropicApiKey, SettingsField.AnthropicApiMaxTokens, SettingsField.AnthropicApiPromptCaching,
                SettingsField.BotChatVision,
                SettingsField.ThemedExternalWindows,
                SettingsField.ReflectionEditsSupportingFiles,
                SettingsField.BotChatImg2ImgMode,   // BotChatImg2ImgWorkflow before it until later on 2026-10-04
                SettingsField.BotChatLimitedSkills,   // BotChatPreloadedSkills and BotChatSkillMode until 2026-10-04
                SettingsField.LlmPreserveThinking, SettingsField.SessionSaveThinking, SettingsField.LlmSampling,   // LlmSamplingFromHuggingFace after it until 2026-12-11
                SettingsField.HomeAssistantTools, SettingsField.HomeAssistantUrl, SettingsField.HomeAssistantToken, SettingsField.HomeAssistantTest, SettingsField.HomeAssistantActionPolicy, SettingsField.HomeAssistantAssistAgent, SettingsField.HomeAssistantTimeoutSeconds,
                SettingsField.PrintTools, SettingsField.PrintActionPolicy, SettingsField.PrintDefaultPrinter, SettingsField.PrintFontSize,
                SettingsField.EmbeddedModels, SettingsField.EmbeddedBackend, SettingsField.EmbeddedContextSize, SettingsField.EmbeddedGpuLayers, SettingsField.EmbeddedVision,
                SettingsField.EmbeddedLlmServer, SettingsField.EmbeddedDrafter,   // 2026-09-29, the Embedded tab's switch and MTP
                SettingsField.ShowPerformanceBar,   // later on 2026-09-29, the performance bar
                SettingsField.ShowHomeBar,   // 2026-10-12, the home bar
                SettingsField.BarOrder,   // 2026-10-12, Toolbar order: the bars' order
                SettingsField.StatusBarItems,   // later on 2026-10-12, the hint bar's sections (the Status bar's since 2026-10-14)
            SettingsField.HintsBar,   // 2026-10-14
                SettingsField.EmbeddedVramBudget,   // later still on 2026-09-29, the VRAM budget (and the model lists' filter type, gone 2026-10-02)
                SettingsField.EmbeddedHfDownloadType,   // 2026-09-30, single or parallel Hugging Face downloads
                SettingsField.BotChatMultiEmbedded, SettingsField.BotChatMultiEmbeddedKill,   // and the botchat's embedded bots
                SettingsField.ClaudeCodeServer,   // 2026-09-30, the Claude Code server
                SettingsField.OracleTools, SettingsField.OracleMode, SettingsField.OracleStatementsAllowed,   // 2026-09-30, the Oracle tab's ten
                SettingsField.OracleConnectionsOffered,
                SettingsField.OracleQueryMaxRows,
                SettingsField.OracleQueryTimeoutSeconds,
                SettingsField.MySqlTools, SettingsField.MySqlMode, SettingsField.MySqlStatementsAllowed,   // later on 2026-09-30, the MySQL tab's ten
                SettingsField.MySqlConnectionsOffered,
                SettingsField.MySqlQueryMaxRows,
                SettingsField.MySqlQueryTimeoutSeconds,
                SettingsField.UncTools,
                SettingsField.UncWrites,
                SettingsField.UncSharesOffered,
                SettingsField.EmbeddedVramOnly,
                SettingsField.MenuMaxHeight,
                SettingsField.ProjectFile,   // 2026-10-01, the /skills Project tab's toggle as an Options row
                SettingsField.FileSearchMaxResults, SettingsField.WebDownloadMaxMegabytes, SettingsField.QueryResultMaxChars,   // later on 2026-10-01, three tool caps made settings
                SettingsField.DockerTools, SettingsField.DockerWrites, SettingsField.DockerEnginePipe,   // 2026-10-02, the Docker tab
                SettingsField.DockerServers, SettingsField.DockerServerContainers, SettingsField.DockerServerStopTimeoutSeconds, SettingsField.DockerServerPostStopDelaySeconds,
                SettingsField.DockerServerReadyTimeoutSeconds, SettingsField.DockerServerStopOnExit,   // later on 2026-10-02, /settings' Docker tab
                SettingsField.SttDestination,   // later still on 2026-10-02, the STT tab's second row
                SettingsField.CameraTools, SettingsField.CameraShutter, SettingsField.CameraPreview, SettingsField.CameraDevice, SettingsField.CameraResolution,   // the camera, 2026-10-02: /tools' Camera tab
                SettingsField.CameraKeepInSessions, SettingsField.CameraWatchSeconds, SettingsField.CameraWatchThreshold, SettingsField.CameraWatchUnprompted, SettingsField.CameraWatchMinGapSeconds,
                SettingsField.BotChatCamera,   // the Botchat tab's last row
                SettingsField.ThemedBackground,   // 2026-10-03, the General tab under Theme
                SettingsField.ShowFileDiffs, SettingsField.DiffMaxLines,   // later on 2026-10-03, /tools' Options tab: the diff under a file edit
                SettingsField.ShellPoliceForbiddenStrings,   // later still on 2026-10-03, /tools' Shell tab under the police: the strings it refuses
                SettingsField.PdfEngine,   // later still on 2026-10-03, /tools' Print tab's last row: what makes a PDF
                SettingsField.LlmPictureKeep, SettingsField.LlmPictureMegabytes,   // later still on 2026-10-03, the Model tab after the compact rows: the picture budget
                SettingsField.OpenAIApi, SettingsField.OpenAIApiKey, SettingsField.OpenAIApiMaxTokens, SettingsField.OpenAIApiOrganization, SettingsField.OpenAIApiProject,   // later still on 2026-10-03, /settings' OpenAI tab
                SettingsField.BotChatLimitedTools, SettingsField.BotChatMemory, SettingsField.BotChatMemoryMode, SettingsField.ScreenTools, SettingsField.ScreenAsk, SettingsField.ScreenPreview, SettingsField.ScreenKeepInSessions, SettingsField.SqliteTools, SettingsField.SqliteMode, SettingsField.SqliteStatementsAllowed, SettingsField.SqliteDatabasesOffered, SettingsField.SqliteSandboxFiles, SettingsField.SqliteQueryMaxRows, SettingsField.SqliteQueryTimeoutSeconds, SettingsField.PostgresTools, SettingsField.PostgresMode, SettingsField.PostgresStatementsAllowed, SettingsField.PostgresConnectionsOffered, SettingsField.PostgresQueryMaxRows, SettingsField.PostgresQueryTimeoutSeconds,   // 2026-10-04, the Botchat tab
                SettingsField.BotChatLimitedComfyWorkflows,   // later on 2026-10-04, the Botchat ComfyUI rows (its BotChatComfy switch retired 2026-10-27, as BotChatSkills was above)
                SettingsField.DiffCollapseCount,   // later still on 2026-10-04, /tools' Options tab under Options › Edit diff max lines: the diff's fold
                SettingsField.ImageEditQuality, SettingsField.ImageEditMetadata, SettingsField.ImageEditOutputFolder,   // later still on 2026-10-04, /tools' Files tab: image_edit's defaults
                SettingsField.ImageEditMode,   // later still on 2026-10-04: the picture menu's and image_edit's
                SettingsField.UserLineStyle,   // later still: how the sent line is drawn (the UI review)
                SettingsField.YouTubeTools, SettingsField.YouTubeApiKey, SettingsField.YouTubeSearchMaxResults, SettingsField.YouTubeAutoplay, SettingsField.YouTubeVoice,   // 2026-10-05, /tools' YouTube tab
                SettingsField.YouTubeSearchOrder, SettingsField.YouTubeSafeSearch, SettingsField.YouTubeRegion, SettingsField.YouTubeLanguage,   // 2026-10-08, the search filters' saved defaults
                SettingsField.ImageTools,   // 2026-10-10, /tools › Files › Image: the picture tools' own switch
                SettingsField.Advisors, SettingsField.AdvisorList, SettingsField.AdvisorContext, SettingsField.AdvisorCallsPerTurn,   // 2026-10-10, /settings › Agents › Advisors
                SettingsField.AdvisorMaxToolIterations, SettingsField.AdvisorThreadPairs, SettingsField.AdvisorEmbedded, SettingsField.AdvisorConfirm,
                SettingsField.DockerServerMatchWords,   // later on 2026-10-10, the Docker tab under the containers: which are LLM servers
                SettingsField.ModelAvatar,   // later still on 2026-10-10, General under Profile: the profile's emoji
                SettingsField.BotChatRecentContext,   // later still on 2026-10-10, the Botchat tab's last row: the main chat's last messages
                SettingsField.EmojiPicker,   // 2026-10-11, Chat's Input run, before MIDI input since 2026-12-05: the draft row's ☺
                SettingsField.ShoppingTools,   // 2026-10-11, /tools › Home › Shopping (Core's until later that day): the shopping list's tools
                SettingsField.ShoppingStores,  // 2026-10-11, the stores' manager under it
                SettingsField.ShoppingList,    // 2026-10-11, the list's checklist, above the stores' row
                SettingsField.UserAvatar,      // 2026-10-12, Chat's Who and where under Model avatar: the user's emoji
                SettingsField.ReflectionConfirmMode,   // later on 2026-10-12, /skills › Reflection, What it may change's first row
                // BotChatImageMentionMode (2026-10-13, the Botchat tab under the img2img mode) went on 2026-11-20 (the user's call)
                SettingsField.WebBrowserBotcheckWindow,   // later on 2026-10-13, /tools › Core › Web under the browser path
                SettingsField.WebBrowserHomePage,   // later still on 2026-10-13, under the botcheck window: the Browser window's home
                SettingsField.BrowserPrivacy,       // later still on 2026-10-13, under the home page: keep-history or clear-history
                SettingsField.GlobalSkills,         // later still on 2026-10-13, /skills › Options under Agent skills: a profile without the global skills
                SettingsField.WebOpenLinksIn,       // later still on 2026-10-13, /tools › Core › Web under the privacy: where open_url's links go
                SettingsField.PlanGapPasses,        // later still on 2026-10-13, Servers › Common under the tool iterations: the gap-closing loop's pass limit
                SettingsField.WebUi,                // 2026-10-14, Client › WebUI: the switch, the port and the reach
                SettingsField.WebUiPort,
                SettingsField.WebUiReach,
                SettingsField.WebUiCommands,           // later on 2026-10-14, under the reach: commands from the page
                SettingsField.WebUiConnectionDetails,  // later on 2026-10-14: the % and * notes in the page's dropdown
                SettingsField.EventLogTools, SettingsField.EventLogComputersOffered,   // 2026-10-15: the event logs
                SettingsField.EventLogMaxEvents, SettingsField.EventLogScanLimit,
                SettingsField.WebUiHomeControls,       // 2026-10-15, the Tabs run under the chat controls since 2026-10-16: the Home tab acts
                SettingsField.WebUiProfileTheme,       // 2026-10-15: the pages wear the profile's theme (the Tabs run's first since 2026-10-16)
                SettingsField.WebUiChatControls,       // later on 2026-10-15: the Chat tab only while on (the Tabs run, under the theme)
                SettingsField.WebUiShoppingControls,   // later on 2026-10-15: the Shopping tab only while on
                SettingsField.TimerTools,              // later on 2026-10-15: the timer tools' switch (/tools › Core › Timers)
                SettingsField.FileDeletesToRecycleBin, // later on 2026-10-15: deletes to the Recycle bin (/tools › Files › File, second)
                SettingsField.WebUiSignInMode,    // later on 2026-10-15: how /webui browser signs the default browser in (/tools › Core › Web; /settings › Client › WebUI as WebUI › Sign-in mode since 2026-11-20)
                // later still on 2026-10-15, the admin-tools plan: the four admin families together (Admin › Network, Services, Tasks, Directory; Network on Core until 2026-10-16)
                SettingsField.NetworkTools, SettingsField.NetworkToolsReach, SettingsField.NetworkMaxHostsPerTurn, SettingsField.NetworkMaxPortsPerTurn, SettingsField.NetworkAllowedHosts, SettingsField.NetworkDeniedHosts,
                SettingsField.ServiceTools, SettingsField.ServiceWrites, SettingsField.ServiceComputersOffered,
                SettingsField.TaskTools, SettingsField.TaskWrites, SettingsField.TaskComputersOffered,
                SettingsField.DirectoryTools, SettingsField.DirectoryDomainsOffered,
                SettingsField.YouTubeOpenLinksIn,   // 2026-10-16, /tools › Apps › YouTube first under Playing: where a video goes
                SettingsField.WebUiYouTubeControls, // 2026-10-16, Client › WebUI under the shopping controls: the Video tab only while on
                SettingsField.ReflectionMode,       // later on 2026-10-16, /skills › Reflection, What it may change's first row: create-update or update-only
                SettingsField.WebUiBotCheckControl, // 2026-10-17, Client › WebUI's Guardrails under the connection details: a page drives a bot check's window
                SettingsField.PlanGapCleanPasses,   // later on 2026-10-17, Servers › Common's Plan mode under the gap passes: the clean passes in a row a review ends on
                SettingsField.PlanGapAskUser,       // 2026-10-18, Servers › Common's Plan mode under the clean passes: whether a gap pass may wait on the user
                SettingsField.TimerTone,            // 2026-10-18, /tools › Core › Timers under the timer tools: the tone a timer rings with
                SettingsField.ClockTools,           // 2026-10-18, /tools › Core › Clock: the clock tools' switch
                SettingsField.HelpTools,            // 2026-10-18, /tools › Core › Help: neon_help's switch
                // 2026-10-18, Servers › Common's Code audit run after Plan mode: /code audit's six rows
                SettingsField.CodeAuditPasses, SettingsField.CodeAuditCleanPasses, SettingsField.CodeAuditAskUser, SettingsField.CodeAuditFocus, SettingsField.CodeAuditWebResearch, SettingsField.CodeAuditPassToolCalls,
                // later on 2026-10-18, Servers › Common's Ralph loop run between Plan mode and Code audit: the loop's seven rows
                SettingsField.RalphLoopReviewer, SettingsField.RalphLoopCheckpoint, SettingsField.RalphLoopPasses, SettingsField.RalphLoopPassesPerStep, SettingsField.RalphLoopCheckTimeoutSeconds, SettingsField.RalphLoopTokenBudget, SettingsField.RalphLoopStopTone,
                // 2026-10-21, the stop tones of Plan mode (its last row) and Code audit (its last row), opt in as the Ralph loop's became
                SettingsField.PlanGapStopTone, SettingsField.CodeAuditStopTone,
                // 2026-10-23, the monitors plan: the Monitors menu's switch on /tools › Home
                SettingsField.MonitorTools,
                // 2026-10-25, the DuckDB plan: its tab on /tools › Databases after SQLite
                SettingsField.DuckDbTools, SettingsField.DuckDbMode, SettingsField.DuckDbStatementsAllowed, SettingsField.DuckDbDatabasesOffered, SettingsField.DuckDbSandboxFiles,
                SettingsField.DuckDbQueryMaxRows, SettingsField.DuckDbQueryTimeoutSeconds,
                SettingsField.FileCheckpoints, SettingsField.FileCheckpointKeepDays, SettingsField.FileCheckpointMaxMegabytes, SettingsField.FileCheckpointLargestFileMegabytes,   // 2026-10-28, the checkpoints plan
                SettingsField.WebUiHttpsAddress,   // 2026-10-31, /webui's HTTPS tab
                SettingsField.GradientRules,   // 2026-11-01, the gradient rules
                SettingsField.ReplyFooter,   // 2026-11-01, the reply footer (feature idea #4)
                SettingsField.CheckForUpdatesAtStart,   // 2026-11-04, self-update
                SettingsField.WebMetasearchEngines, SettingsField.WebMetasearchSafeSearch,   // 2026-11-06, the metasearch
                SettingsField.WebMetasearchBraveApiKey,   // 2026-11-07, the metasearch's Brave API key
                SettingsField.LlmOneLocalModel, SettingsField.DockerServerOneAtATime,   // 2026-11-10, what a load stops
                SettingsField.MidiInput,   // 2026-11-12, the MIDI plan
                SettingsField.VideoTools, SettingsField.VideoFilesPlayIn,   // 2026-11-12, the video-files plan
                SettingsField.WebUiVoice,   // 2026-11-13, the webui-voice plan
                SettingsField.EmbeddedIdleUnloadMinutes,   // 2026-11-16, plan lucid-roaming-lantern #44
                SettingsField.CodeAuditLowKeepsStreak,   // 2026-11-17, phase 3 of the gap and audit improvements
                SettingsField.ConfirmFocusByChange,   // 2026-11-18, Phase 3 item 3 of the gap and audit improvements
                SettingsField.WebFooter,   // 2026-11-21, the 📚 line made a setting
                SettingsField.McpKeepInSessions,   // 2026-11-21, MCP pictures not kept by default
                SettingsField.ProjectSkills,   // 2026-11-23, a repo's own skills once trusted
                SettingsField.AskRepeatGuard,   // 2026-11-24, the ask_user plan's repeat guard
                SettingsField.GlobalCommands,   // 2026-11-29, /commands' Options tab
                SettingsField.TimerCommandPriority,   // 2026-11-29, a timer's prompt and the queue
                SettingsField.TimerLoopPriority,   // 2026-11-29, a timer's prompt during a run
                SettingsField.MonitorProfileSetup,   // 2026-11-30, the saved monitor setup applied when the profile loads
                SettingsField.SkillEditor,   // 2026-11-30, skill_editor's switch on /tools › Core › Skills
                SettingsField.ShellIsolation,   // the opt-in isolation and its two rows
                SettingsField.ShellIsolationNetwork,
                SettingsField.ShellIsolationHosts,   // 2026-12-24, what the hosts network opens
                SettingsField.ShellIsolationReadFolders,
                SettingsField.EmbeddedKvCache,
                SettingsField.EmbeddedWarmup,
                SettingsField.ShellPoliceJurisdiction,   // the police's jurisdiction checklist (2026-12-04)
                SettingsField.EmbeddedCpuLayers,   // shown only: the running model's layers in system memory (2026-12-04)
                SettingsField.ClearButton,   // the draft row's ✕ (2026-12-05)
                SettingsField.InputGhost,   // the empty row's ghost text (2026-12-14)
                SettingsField.BotChatMaxTurns,   // a botchat's default limit (later on 2026-12-05)
                SettingsField.HuggingFaceTools,   // /tools › Apps › HuggingFace (2026-12-05)
                SettingsField.HuggingFaceApiKey,
                SettingsField.TranscriptCommandOutput,   // a running command's output in the transcript (2026-12-06)
                SettingsField.LlmSamplingCards,   // a known model's card sampling by /reasoning (2026-12-07)
                SettingsField.SessionTabTitle,   // the terminal tab's title (2026-12-07)
                SettingsField.PlanSizeLimit,   // Agents › Plans' first row (2026-12-08)
                SettingsField.GeminiApi, SettingsField.GeminiApiKey, SettingsField.OpenRouterApi, SettingsField.OpenRouterApiKey,   // Frontier › Gemini and › OpenRouter (2026-12-11)
                SettingsField.ReflectionProfile,   // /skills › Reflection › Where it runs (2026-12-11)
                SettingsField.CommandEditor,   // /tools › Core › Skills, under Skill editor (2026-12-13)
                SettingsField.CodeEditor,   // /tools › Files › File, under Draft editor (2026-12-13)
                SettingsField.FileAtMention,   // /settings › Client › Mentions, its first row (2026-12-28)
                SettingsField.DatabasePercentMention, SettingsField.UncCaretMention, SettingsField.ComfyStarMention,   // one % switch, and ^ and * traded (2026-12-29)
            },
            Enum.GetValues<SettingsField>());
        // The compact rows: on the Model tab after the context length but no reconnect; the type a picker, the two others typed.
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmCompactType));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmCompactKeepRecent));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmAutoCompactPercent));
        // The mid-turn usage picker (2026-09-25): under the context length, no reconnect; estimate by default again since 2026-11-30 (last-known from
        // later on 2026-09-25 until then), so the pre-flip data here reads last-known.
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmMidTurnUsage));
        Assert.False(SettingsMenu.IsToggle(SettingsField.LlmMidTurnUsage));
        Assert.Equal("Mid-turn usage", SettingsMenu.FieldName(SettingsField.LlmMidTurnUsage));
        Assert.Equal("last-known", SettingsMenu.FieldValue(SettingsField.LlmMidTurnUsage, data, _settings.ProfileDirectory));
        Assert.Equal("estimate", SettingsMenu.FieldValue(SettingsField.LlmMidTurnUsage, new AppSettingsData { LlmMidTurnUsage = "estimate" }, _settings.ProfileDirectory));
        // Interface › Message history (2026-09-25): a General toggle, on by default, no reconnect; under Queue cancel mode since 2026-10-01 (the typo intercept's until then).
        Assert.True(SettingsMenu.IsToggle(SettingsField.KeepMessageHistory));
        Assert.Equal("Message history", SettingsMenu.FieldName(SettingsField.KeepMessageHistory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.KeepMessageHistory, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.KeepMessageHistory, new AppSettingsData { KeepMessageHistory = false }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.KeepMessageHistory));
        Assert.Equal("message history enabled", SettingsMenu.ToggleDescribe(SettingsField.KeepMessageHistory, true));
        Assert.Equal("message history disabled", SettingsMenu.ToggleDescribe(SettingsField.KeepMessageHistory, false));
        Assert.Equal(SettingsField.KeepMessageHistory, SettingsMenu.TabFields[(int)SettingsTab.Interface][SettingsMenu.TabFields[(int)SettingsTab.Interface].ToList().IndexOf(SettingsField.UserAvatar) + 1]);   // Input's first row, right after Theme's run ends (2026-12-05)
        // The show-summary toggle (2026-09-21): right under keep recent, no reconnect, off by default.
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmCompactShowSummary));
        Assert.True(SettingsMenu.IsToggle(SettingsField.LlmCompactShowSummary));
        Assert.Equal("Compact show summary", SettingsMenu.FieldName(SettingsField.LlmCompactShowSummary));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.LlmCompactShowSummary, data, _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.LlmCompactShowSummary, new AppSettingsData { LlmCompactShowSummary = true }, _settings.ProfileDirectory));
        Assert.Equal("the summary or the pruned results, then how many messages were kept", SettingsMenu.ToggleDescribe(SettingsField.LlmCompactShowSummary, true));
        Assert.Equal("just the one compact notice", SettingsMenu.ToggleDescribe(SettingsField.LlmCompactShowSummary, false));
        // The Common tab (2026-10-10, the user's call: the Model tab less the six rows only an OpenAI-compatible HTTP server reads) in the Model tab's five runs (2026-10-01, the user's call):
        // the connection, how it answers, tools and limits, the context, the pictures and fun verbs; the tools toggle still ABOVE the tool-compact picker (the user's order, 2026-09-15).
        Assert.Equal(new[] { SettingsField.LlmOneLocalModel, SettingsField.LlmUrl, SettingsField.LlmModel, SettingsField.LlmReasoning, SettingsField.LlmOfferTools, SettingsField.LlmMaxToolIterations, SettingsField.LlmRequestTimeoutSeconds, SettingsField.LlmTurnTimeoutSeconds, SettingsField.LlmContextLength, SettingsField.LlmMidTurnUsage, SettingsField.LlmMaxTurns, SettingsField.LlmPreserveThinking, SettingsField.LlmAutoCompactPercent, SettingsField.LlmCompactType, SettingsField.LlmToolCompactType, SettingsField.LlmCompactKeepRecent, SettingsField.LlmCompactShowSummary, SettingsField.LlmPictureKeep, SettingsField.LlmPictureMegabytes, SettingsField.LlmUseFunVerbs }, SettingsMenu.TabFields[(int)SettingsTab.Llm]);
        // The Plans tab (Automation from 2026-10-21, the user's ask, until 2026-12-05): plan mode's gap review, the Ralph loop and code audits, the three runs as
        // they stood on Common; Confirm focus by change under its own heading since 2026-11-23 (the user's ask); Gap review, Code audit, Gap reviews and audits,
        // Ralph loop since 2026-12-05 (the user's order).
        Assert.Equal(new[] { SettingsField.PlanSizeLimit, SettingsField.PlanGapPasses, SettingsField.PlanGapCleanPasses, SettingsField.PlanGapAskUser, SettingsField.PlanGapStopTone, SettingsField.CodeAuditPasses, SettingsField.CodeAuditCleanPasses, SettingsField.CodeAuditLowKeepsStreak, SettingsField.CodeAuditAskUser, SettingsField.CodeAuditFocus, SettingsField.CodeAuditWebResearch, SettingsField.CodeAuditPassToolCalls, SettingsField.CodeAuditStopTone, SettingsField.ConfirmFocusByChange, SettingsField.RalphLoopReviewer, SettingsField.RalphLoopCheckpoint, SettingsField.RalphLoopPasses, SettingsField.RalphLoopPassesPerStep, SettingsField.RalphLoopCheckTimeoutSeconds, SettingsField.RalphLoopTokenBudget, SettingsField.RalphLoopStopTone }, SettingsMenu.TabFields[(int)SettingsTab.Plans]);
        // Endpoints holds the saved servers alone and Sampling (Common until 2026-12-30) what every local server reads, in the order they had (2026-12-18, the user's ask).
        Assert.Equal([SettingsField.LlmServers], SettingsMenu.TabFields[(int)SettingsTab.SelfHosted]);
        Assert.Equal(new[] { SettingsField.LlmSampling, SettingsField.LlmSamplingCards }, SettingsMenu.TabFields[(int)SettingsTab.LocalSampling]);   // the cards last (2026-12-07); Preserve thinking first until it moved to Model (2026-12-30), the thinking estimate under it until it was retired that day
        // The tool-compact row (2026-09-15): a picker under Model › Offer tools, no reconnect, read at each turn.
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmToolCompactType));
        Assert.False(SettingsMenu.IsToggle(SettingsField.LlmToolCompactType));
        Assert.Equal("Compact mid-turn", SettingsMenu.FieldName(SettingsField.LlmToolCompactType));
        Assert.Equal("compact", SettingsMenu.FieldValue(SettingsField.LlmToolCompactType, data, _settings.ProfileDirectory));
        Assert.Equal("compact [#9A8BB8]prune, summarize, then cut the newest results to fit[/]", SettingsMenu.ToolCompactTypeLabel("compact"));
        Assert.Equal("stop", SettingsMenu.FieldValue(SettingsField.LlmToolCompactType, new AppSettingsData { LlmToolCompactType = "stop" }, _settings.ProfileDirectory));
        Assert.Equal("prune   [#9A8BB8]stub older results and long arguments, cut the newest to fit[/]", SettingsMenu.ToolCompactTypeLabel("prune"));
        Assert.Equal("stop    [#9A8BB8]end the turn with a notice; /compact or /clear first[/]", SettingsMenu.ToolCompactTypeLabel("stop"));
        Assert.Equal("off     [#9A8BB8]no check; the server's own limit answers[/]", SettingsMenu.ToolCompactTypeLabel("off"));
        // The turn-loop rows: on the Model tab, no reconnect — the tools a toggle whose flip clears the conversation, the cap typed.
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmOfferTools));
        Assert.True(SettingsMenu.IsToggle(SettingsField.LlmOfferTools));
        Assert.Equal("Offer tools", SettingsMenu.FieldName(SettingsField.LlmOfferTools));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.LlmOfferTools, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.LlmOfferTools, new AppSettingsData { LlmOfferTools = false }, _settings.ProfileDirectory));
        Assert.Equal(16, (int)SettingsChanges.Conversation);
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmMaxToolIterations));
        Assert.False(SettingsMenu.IsToggle(SettingsField.LlmMaxToolIterations));
        Assert.Equal("Max tool iterations", SettingsMenu.FieldName(SettingsField.LlmMaxToolIterations));
        Assert.Equal("10,000 round trips", SettingsMenu.FieldValue(SettingsField.LlmMaxToolIterations, data, _settings.ProfileDirectory));
        Assert.Equal("1 round trip", SettingsMenu.FieldValue(SettingsField.LlmMaxToolIterations, new AppSettingsData { LlmMaxToolIterations = 1 }, _settings.ProfileDirectory));
        Assert.Equal("10000", SettingsMenu.EditableValue(SettingsField.LlmMaxToolIterations, data));
        Assert.Equal("must be 1 to 10000 round trips", SettingsMenu.MaxToolIterationsRangeError);
        Assert.Equal("must be more than 0 and at most 3600 seconds", SettingsMenu.LlmRequestTimeoutRangeError);
        Assert.Equal("must be more than 0 and at most 21600 seconds", SettingsMenu.LlmTurnTimeoutRangeError);
        Assert.Equal("21,600 seconds", SettingsMenu.FieldValue(SettingsField.LlmTurnTimeoutSeconds, data, _settings.ProfileDirectory));
        Assert.Equal("Compact end-turn", SettingsMenu.FieldName(SettingsField.LlmCompactType));
        Assert.Equal("Compact keep recent", SettingsMenu.FieldName(SettingsField.LlmCompactKeepRecent));
        Assert.Equal("Auto compact", SettingsMenu.FieldName(SettingsField.LlmAutoCompactPercent));
        Assert.Equal("summary", SettingsMenu.FieldValue(SettingsField.LlmCompactType, data, _settings.ProfileDirectory));
        Assert.Equal("2 turns", SettingsMenu.FieldValue(SettingsField.LlmCompactKeepRecent, data, _settings.ProfileDirectory));
        Assert.Equal("1 turn", SettingsMenu.FieldValue(SettingsField.LlmCompactKeepRecent, new AppSettingsData { LlmCompactKeepRecent = 1 }, _settings.ProfileDirectory));
        Assert.Equal("90 %", SettingsMenu.FieldValue(SettingsField.LlmAutoCompactPercent, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.LlmAutoCompactPercent, new AppSettingsData { LlmAutoCompactPercent = 0 }, _settings.ProfileDirectory));
        Assert.Equal("2", SettingsMenu.EditableValue(SettingsField.LlmCompactKeepRecent, data));
        Assert.Equal("90", SettingsMenu.EditableValue(SettingsField.LlmAutoCompactPercent, data));
        Assert.Equal("must be 0 to 24 turns", SettingsMenu.LlmCompactKeepRecentRangeError);
        Assert.Equal("Turns kept", SettingsMenu.FieldName(SettingsField.LlmMaxTurns));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmMaxTurns));
        Assert.Equal("auto", SettingsMenu.FieldValue(SettingsField.LlmMaxTurns, data, _settings.ProfileDirectory));
        Assert.Equal("50 turns", SettingsMenu.FieldValue(SettingsField.LlmMaxTurns, new AppSettingsData { LlmMaxTurns = 50 }, _settings.ProfileDirectory));
        Assert.Equal("auto", SettingsMenu.EditableValue(SettingsField.LlmMaxTurns, data));
        Assert.Equal("50", SettingsMenu.EditableValue(SettingsField.LlmMaxTurns, new AppSettingsData { LlmMaxTurns = 50 }));
        Assert.Equal("must be auto (0) or 1 to 500 turns", SettingsMenu.LlmMaxTurnsRangeError);
        Assert.Equal("summary [#9A8BB8]summarize the older turns into one message, keep the recent ones[/]", SettingsMenu.CompactTypeLabel("summary"));
        Assert.Equal("prune   [#9A8BB8]stub the bulky tool results and call arguments in the older turns, keep every turn[/]", SettingsMenu.CompactTypeLabel("prune"));
        // The context length: an LLM row (a reconnect), typed, 0 for the server's own figure.
        Assert.True(SettingsMenu.IsLlmField(SettingsField.LlmContextLength));
        Assert.False(SettingsMenu.IsToggle(SettingsField.LlmContextLength));
        Assert.Equal("Context length", SettingsMenu.FieldName(SettingsField.LlmContextLength));
        Assert.Equal("(from the server)", SettingsMenu.FieldValue(SettingsField.LlmContextLength, data, _settings.ProfileDirectory));
        Assert.Equal("0", SettingsMenu.EditableValue(SettingsField.LlmContextLength, data));
        Assert.Equal("32,768 tokens", SettingsMenu.FieldValue(SettingsField.LlmContextLength, new AppSettingsData { LlmContextLength = 32_768 }, _settings.ProfileDirectory));
        Assert.Equal("32768", SettingsMenu.EditableValue(SettingsField.LlmContextLength, new AppSettingsData { LlmContextLength = 32_768 }));
        Assert.Equal(SettingsField.LlmContextLength, SettingsMenu.TabFields[(int)SettingsTab.Llm][SettingsMenu.TabFields[(int)SettingsTab.Llm].ToList().IndexOf(SettingsField.LlmTurnTimeoutSeconds) + 1]);   // the context run's first row, under the turn timeout again since 2026-10-21 (the plan, Ralph and audit rows on Automation); under the code audit's last row before (its stop tone since 2026-10-21; its pass tool calls from 2026-10-18; the plan gap ask user before, earlier that day), the plan gap clean passes before it (2026-10-17), the plan gap passes before it (the tools run's last since 2026-10-14, the user's ask), the turn timeout before it since 2026-10-01 (the user's call); [^16] before: the reasoning estimate since 2026-09-29; the mid-turn usage picker, the four compact rows, the turn cap, the tools, the tool-compact picker, the cap, the fun verbs, show thinking, preserve thinking, sampling and sampling from Hugging Face follow it
        // The pane's tabs (five since 2026-09-19: Ask, Files and Web are /tools' tabs, Skills is /skills' Options tab): General, Sessions, LLM in their own order, TTS / STT the enum order of their session's fields; every field on exactly one tab of the three panes.
        Assert.Equal(["Interface", "Model", "Sessions", "WebUI", "Voice", "Layout", "Mentions", "Embedded", "Endpoints", "Docker", "Sampling", "Anthropic", "OpenAI", "Gemini", "OpenRouter", "Advisors", "Plans", "Botchat"], SettingsMenu.TabTitles);   // Gemini and OpenRouter since 2026-12-11;   // Botchat last, a root tab, since 2026-12-07 (the user's ask); LLM second and Embedded before Self-hosted since 2026-12-06 (the user's asks: Client, Local, Frontier, Agents); Web UI before Botchat and Toolbars a root tab last since 2026-11-29 (the user's asks); Toolbars after Web UI since 2026-11-21; Automation between Advisors and Voice since 2026-10-21 (the user's ask); Advisors before Voice later still on 2026-10-10 (the user's order); Chat (General until then), Sessions and Botchat first, under Client, since later on 2026-10-10 (the user's call); Common and Http for LLM since 2026-10-10 (the user's call); LLM second since 2026-10-04 (the user's order); Claude and OpenAI after Docker since 2026-10-03 (the user's place); the user's order since later on 2026-09-29 (Embedded second, Sessions after STT); Embedded LLM since 2026-09-29; Claude (API) before Botchat since later on 2026-09-27; Claude last since 2026-09-27; Botchat last from 2026-09-25;   // Sessions right after General (2026-09-18); Web last until 2026-09-19, Skills third until later that day
        // The Options tab of /skills (2026-09-19; the Skills tab of /settings from 2026-09-16 until then): the skills switch, the external-folder switch and the compact-mode picker, then (2026-09-17) the #-mention switch, the delete switch, then the auto-learn switch and the reflection rows; none a reconnect.
        Assert.Equal([SettingsField.GlobalSkills, SettingsField.ExternalSkills, SettingsField.ProjectSkills, SettingsField.ProjectFile, SettingsField.SkillCompactMode], SettingsMenu.SkillsTabFields[0]);   // Agent skills and Reflection › Auto-run to /tools › Core › Skills on 2026-11-30; the Options tab (Project skills after External skills since 2026-11-23); the reflection rows on their own tab since later on 2026-09-19
        Assert.Equal([SettingsField.ReflectionAutoLearn, SettingsField.ReflectionMinToolCalls, SettingsField.ReflectionCooldownMinutes, SettingsField.ReflectionCooldownMode, SettingsField.ReflectionYieldsToTurns, SettingsField.ReflectionWindow, SettingsField.ReflectionIncludesSessions, SettingsField.ReflectionProfile, SettingsField.ReflectionReasoning, SettingsField.ReflectionMaxRequests, SettingsField.ReflectionMode, SettingsField.ReflectionConfirmMode, SettingsField.ReflectionEditsSupportingFiles], SettingsMenu.SkillsTabFields[1]);   // Reflection › Profile under Where it runs since 2026-12-11   // regrouped 2026-11-28 (Item #13): when it runs, what it reads, effort, what it may change   // the confirm mode heads What it may change since 2026-10-12, Reflection › Writes above it since 2026-10-16   // the Reflection tab: the sessions switch under the window rows since 2026-10-10 (What it reads), the cooldown and its mode after
        // Reflection › Tool-call threshold (2026-09-17): the tab's last row and the enum's last member, typed 3–20; the error door stays one recovered error.
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionMinToolCalls));
        Assert.Equal("Tool-call threshold", SettingsMenu.FieldName(SettingsField.ReflectionMinToolCalls));   // "Reflection min tool calls" until 2026-11-28
        Assert.Equal("Writes", SettingsMenu.FieldName(SettingsField.ReflectionMode));   // "Reflection mode" until 2026-11-28
        Assert.Equal("4 tool calls", SettingsMenu.FieldValue(SettingsField.ReflectionMinToolCalls, data, _settings.ProfileDirectory));
        Assert.Equal("1 tool call", SettingsMenu.ToolCalls(1));
        Assert.Equal("4", SettingsMenu.EditableValue(SettingsField.ReflectionMinToolCalls, data));
        Assert.Equal("must be 3 to 20 tool calls", SettingsMenu.ReflectionMinToolCallsRangeError);
        // Reflection › Max requests (2026-09-17): the enum's last member, the tab's tenth row above the verbose switch, typed 1–20; the reflection's own cap.
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionMaxRequests));
        Assert.Equal("Max requests", SettingsMenu.FieldName(SettingsField.ReflectionMaxRequests));
        Assert.Equal("4 requests", SettingsMenu.FieldValue(SettingsField.ReflectionMaxRequests, data, _settings.ProfileDirectory));
        Assert.Equal("1 request", SettingsMenu.Requests(1));
        Assert.Equal("4", SettingsMenu.EditableValue(SettingsField.ReflectionMaxRequests, data));
        Assert.Equal("must be 1 to 20 requests", SettingsMenu.ReflectionMaxRequestsRangeError);
        // Reflection cooldown (minutes) and Reflection includes sessions (2026-09-19): the enum's last members, the tab's rows after the
        // request cap and last; the cooldown typed 0 (off) to 1440, the sessions switch a toggle, neither a reconnect.
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionCooldownMinutes));
        Assert.True(SettingsMenu.IsToggle(SettingsField.ReflectionIncludesSessions));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ReflectionCooldownMinutes));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ReflectionIncludesSessions));
        Assert.Equal("Cooldown", SettingsMenu.FieldName(SettingsField.ReflectionCooldownMinutes));
        Assert.Equal("Include sessions", SettingsMenu.FieldName(SettingsField.ReflectionIncludesSessions));
        Assert.Equal("5 minutes", SettingsMenu.FieldValue(SettingsField.ReflectionCooldownMinutes, data, _settings.ProfileDirectory));   // 30 for an hour on 2026-09-19
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ReflectionCooldownMinutes, new AppSettingsData { ReflectionCooldownMinutes = 0 }, _settings.ProfileDirectory));
        Assert.Equal("1 minute", SettingsMenu.Minutes(1));
        Assert.Equal("5", SettingsMenu.EditableValue(SettingsField.ReflectionCooldownMinutes, data));
        // Reflection › Cooldown mode (2026-09-19, the user's call): a picker, the row after the minutes, last-written-skill by default.
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionCooldownMode));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ReflectionCooldownMode));
        Assert.Equal("Cooldown mode", SettingsMenu.FieldName(SettingsField.ReflectionCooldownMode));
        Assert.Equal("last-written-skill", SettingsMenu.FieldValue(SettingsField.ReflectionCooldownMode, data, _settings.ProfileDirectory));
        Assert.Equal("all-skills          [#9A8BB8]after any skill is written, every automatic reflection waits out the cooldown[/]", SettingsMenu.ReflectionCooldownModeLabel("all-skills"));
        Assert.Equal("last-written-skill  [#9A8BB8]only a turn that loaded the skill just written waits; another lesson reflects at once[/]", SettingsMenu.ReflectionCooldownModeLabel("last-written-skill"));
        Assert.Equal("must be 0 (off) or 1 to 1440 minutes", SettingsMenu.ReflectionCooldownMinutesRangeError);
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ReflectionIncludesSessions, data, _settings.ProfileDirectory));
        Assert.Equal("a reflection can read past sessions for insights", SettingsMenu.ToggleDescribe(SettingsField.ReflectionIncludesSessions, true));
        Assert.Equal("a reflection reads the conversation on screen alone", SettingsMenu.ToggleDescribe(SettingsField.ReflectionIncludesSessions, false));
        // Reflection yields to turns (2026-09-24): the tab's last row, a toggle, on by default, never refused mid-turn.
        Assert.True(SettingsMenu.IsToggle(SettingsField.ReflectionYieldsToTurns));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ReflectionYieldsToTurns));
        Assert.Equal("Yield to turns", SettingsMenu.FieldName(SettingsField.ReflectionYieldsToTurns));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ReflectionYieldsToTurns, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ReflectionYieldsToTurns, new AppSettingsData { ReflectionYieldsToTurns = false }, _settings.ProfileDirectory));
        Assert.Equal("a turn pauses a running reflection which may resume after the turn", SettingsMenu.ToggleDescribe(SettingsField.ReflectionYieldsToTurns, true));
        Assert.Equal("reflections run asynchronously (when the model allows)", SettingsMenu.ToggleDescribe(SettingsField.ReflectionYieldsToTurns, false));
        // Reflection › Edit supporting files (2026-09-27): the tab's last row, a toggle, off by default, never refused mid-turn.
        Assert.True(SettingsMenu.IsToggle(SettingsField.ReflectionEditsSupportingFiles));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ReflectionEditsSupportingFiles));
        Assert.Equal("Edit supporting files", SettingsMenu.FieldName(SettingsField.ReflectionEditsSupportingFiles));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ReflectionEditsSupportingFiles, data, _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ReflectionEditsSupportingFiles, new AppSettingsData { ReflectionEditsSupportingFiles = true }, _settings.ProfileDirectory));
        Assert.Equal("a reflection may write a skill's supporting files", SettingsMenu.ToggleDescribe(SettingsField.ReflectionEditsSupportingFiles, true));
        Assert.Equal("a reflection writes a skill's SKILL.md alone", SettingsMenu.ToggleDescribe(SettingsField.ReflectionEditsSupportingFiles, false));
        // Reflection › Window (2026-09-17): the tab's last row and the enum's last member, typed 1–5 like the compact keep-recent count.
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionWindow));
        Assert.Equal("Window", SettingsMenu.FieldName(SettingsField.ReflectionWindow));
        Assert.Equal("3 turns", SettingsMenu.FieldValue(SettingsField.ReflectionWindow, data, _settings.ProfileDirectory));
        Assert.Equal("1 turn", SettingsMenu.FieldValue(SettingsField.ReflectionWindow, new AppSettingsData { ReflectionWindow = 1 }, _settings.ProfileDirectory));
        Assert.Equal("3", SettingsMenu.EditableValue(SettingsField.ReflectionWindow, data));
        Assert.Equal("must be 1 to 5 turns", SettingsMenu.ReflectionWindowRangeError);
        // Reflection › Auto-run + Reflection › Reasoning (2026-09-17): the tab's last two rows and the enum's last two members — a switch and a picker, no reconnect.
        Assert.True(SettingsMenu.IsToggle(SettingsField.ReflectionAutoLearn));
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionReasoning));
        Assert.Equal("Auto-run", SettingsMenu.FieldName(SettingsField.ReflectionAutoLearn));   // "Reflection (auto-learn)" until 2026-11-28
        Assert.Equal("Reasoning", SettingsMenu.FieldName(SettingsField.ReflectionReasoning));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ReflectionAutoLearn, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ReflectionAutoLearn, new AppSettingsData { ReflectionAutoLearn = false }, _settings.ProfileDirectory));
        Assert.Equal("profile", SettingsMenu.FieldValue(SettingsField.ReflectionReasoning, data, _settings.ProfileDirectory));   // the default since 2026-11-30
        Assert.Equal("high", SettingsMenu.FieldValue(SettingsField.ReflectionReasoning, new AppSettingsData { ReflectionReasoning = "high" }, _settings.ProfileDirectory));
        Assert.Equal("profile [#9A8BB8]the profile's LLM reasoning level, or Profile's when one is set[/]", SettingsMenu.ReflectionReasoningLabel("profile"));
        Assert.Equal("xhigh   [#9A8BB8]maximum thinking, slowest[/]", SettingsMenu.ReflectionReasoningLabel("xhigh"));
        Assert.Equal("automatic reflection enabled", SettingsMenu.ToggleDescribe(SettingsField.ReflectionAutoLearn, true));
        Assert.Equal("automatic reflection disabled", SettingsMenu.ToggleDescribe(SettingsField.ReflectionAutoLearn, false));
        Assert.Equal(1, (int)SettingsTab.Llm);   // Client's second since 2026-12-06 (the user's change of mind); after the Client group's seven from 2026-12-05 (TTS, STT and Layout; LLM, Common until then); its four again since 2026-11-29 (Toolbars a root tab, last); its five from 2026-11-21 (Toolbars); its four since 2026-10-14 (Web UI); its three since later on 2026-10-10; second since 2026-10-04 (the user's order); sixth from 2026-10-03 (Claude and OpenAI before it); fourth since 2026-10-02 (Docker before it); third since 2026-09-19 (Skills sat between from 2026-09-18 until then; the Options tab of /skills now)
        Assert.True(SettingsMenu.IsToggle(SettingsField.AgentSkills) && SettingsMenu.IsToggle(SettingsField.ExternalSkills));
        Assert.True(SettingsMenu.IsToggle(SettingsField.SkillHashMention));
        Assert.Equal("# skills", SettingsMenu.FieldName(SettingsField.SkillHashMention));
        Assert.False(SettingsMenu.IsToggle(SettingsField.SkillCompactMode));
        Assert.All(SettingsMenu.SkillsTabFields.SelectMany(t => t), f => Assert.False(SettingsMenu.IsLlmField(f) || SettingsMenu.IsTtsField(f) || SettingsMenu.IsVoiceField(f) || SettingsMenu.RefusedMidTurn(f)));
        Assert.Equal("Agent skills", SettingsMenu.FieldName(SettingsField.AgentSkills));
        Assert.Equal("External skills (.agents\\skills)", SettingsMenu.FieldName(SettingsField.ExternalSkills));
        Assert.Equal(SettingsMenu.ExternalSkillsName, SettingsMenu.FieldName(SettingsField.ExternalSkills));
        Assert.True(SettingsMenu.IsToggle(SettingsField.ProjectFile));   // 2026-10-01: the Project tab's toggle, an Options row now
        Assert.Equal("Project file", SettingsMenu.FieldName(SettingsField.ProjectFile));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ProjectFile, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ProjectFile, new AppSettingsData { ProjectFile = false }, _settings.ProfileDirectory));
        Assert.Equal("Skill compact mode", SettingsMenu.FieldName(SettingsField.SkillCompactMode));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.AgentSkills, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.AgentSkills, new AppSettingsData { AgentSkills = false }, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ExternalSkills, data, _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ExternalSkills, new AppSettingsData { ExternalSkills = true }, _settings.ProfileDirectory));
        Assert.Equal("protected", SettingsMenu.FieldValue(SettingsField.SkillCompactMode, data, _settings.ProfileDirectory));
        Assert.Equal("unprotected", SettingsMenu.FieldValue(SettingsField.SkillCompactMode, new AppSettingsData { SkillCompactMode = "unprotected" }, _settings.ProfileDirectory));
        Assert.Equal("protected   [#9A8BB8]loaded skills are kept through a prune, during a reply too[/]", SettingsMenu.SkillCompactModeLabel("protected"));
        Assert.Equal("unprotected [#9A8BB8]loaded skills prune like any tool result[/]", SettingsMenu.SkillCompactModeLabel("unprotected"));
        Assert.Equal(18, SettingsMenu.TabFields.Count);   // TTS and STT one since 2026-12-29; Common under Local since 2026-12-18; Gemini and OpenRouter since 2026-12-11; Toolbars since 2026-11-21; Plans (Automation until 2026-12-05) since 2026-10-21; Web UI since 2026-10-14; the Model tab two (Common and Http) and Advisors since 2026-10-10; Claude and OpenAI since 2026-10-03; Docker since 2026-10-02; the Claude (API) tab went to /tools' Claude tab on 2026-09-29; Embedded LLM since 2026-09-29; Claude (API) since later on 2026-09-27; Claude on 2026-09-27 until later that day (to /tools); Botchat since 2026-09-25; 9 until 2026-09-19, when Ask, Files and Web moved to /tools (ToolsTabFields) and, later that day, Skills to /skills (SkillsTabFields)
        Assert.Equal(35, SettingsMenu.ToolsTabFields.Count);   // Options gone 2026-12-28; HuggingFace 2026-12-05; Skills 2026-11-30; Sessions 2026-11-21; Video 2026-11-12; DuckDB 2026-10-25; Monitors 2026-10-23; Clock and Help 2026-10-18; Network, Services, Tasks and Directory later still on 2026-10-15; Timers later on 2026-10-15; EventLog 2026-10-15; Shopping 2026-10-11; ClaudeCode gone later on 2026-10-10; Image 2026-10-10; YouTube 2026-10-05; Screen, SQLite and Postgres 2026-10-04; Camera and Docker 2026-10-02; UNC later still on 2026-09-30; MySQL and Oracle since 2026-09-30; Print since later on 2026-09-28; Home Assistant since 2026-09-28; Claude since 2026-09-27; Images since 2026-09-24; SQL since 2026-09-23; Obsidian since 2026-09-22 and Options last later that day (first since later on 2026-09-19); Git between Files and Web since 2026-09-20; Shell between Git and Web since 2026-09-21
        Assert.Equal(2, SettingsMenu.SkillsTabFields.Count);   // Options and Reflection, since later on 2026-09-19 (one list of 11, then 14, before)
        Assert.Equal(18, SettingsMenu.SkillsTabFields.Sum(t => t.Count));   // # skills went to /settings › Client › Mentions on 2026-12-28; Reflection › Profile came on 2026-12-11; 18 when Reflection edit installed skills went on 2026-12-06 with /skills add; 19 from 2026-12-02, when Reflection › Auto-run came back; 18 from 2026-11-30, when it and Agent skills went to /tools › Core › Skills; 20 until then; 19 until Project skills came on 2026-11-23; 18 until Reflection › Writes came on 2026-10-16; 17 until Global skills came on 2026-10-13; 16 until Reflection › Confirm mode came on 2026-10-12; 15 until Reflection downloaded skills (then Reflection installed skills) came on 2026-10-02; 14 until Project file came off the Project tab on 2026-10-01; 13 until Reflection › Edit supporting files came on 2026-09-27; 12 until Reflection › Yield to turns came on 2026-09-24; 13 until Allow skill delete went on 2026-09-23; 14 until Reflection verbose went later still on 2026-09-19
        Assert.Equal(new[] { SettingsField.Profile, SettingsField.WorkingDirectory, SettingsField.MemoryMode, SettingsField.Theme, SettingsField.ThemedBackground, SettingsField.ThemedExternalWindows, SettingsField.GradientRules, SettingsField.WelcomeSplash, SettingsField.ModelAvatar, SettingsField.UserAvatar, SettingsField.KeepMessageHistory, SettingsField.CommandTypoIntercept, SettingsField.HideExitAutocomplete, SettingsField.InputGhost, SettingsField.ClearButton, SettingsField.EmojiPicker, SettingsField.MidiInput, SettingsField.QueueMode, SettingsField.QueueCancelMode, SettingsField.UserLineStyle, SettingsField.PastePreviewLines, SettingsField.TranscriptMarkdown, SettingsField.LlmShowThinking, SettingsField.TranscriptCommandOutput, SettingsField.TranscriptThumbnails, SettingsField.ReplyFooter, SettingsField.WebFooter, SettingsField.ToolCollapseCount, SettingsField.CodeCollapseCount, SettingsField.ShowFileDiffs, SettingsField.DiffMaxLines, SettingsField.DiffCollapseCount, SettingsField.CheckForUpdatesAtStart }, SettingsMenu.TabFields[(int)SettingsTab.Interface]);   // a message's way, Input, Queue, Transcript: the queue's two after MIDI input and Clear button before Emoji picker, later on 2026-12-05; Clear button under Emoji picker, /copy user prompt retired, Interface › Show thumbnails under Interface › Show thinking (the two thumbnail rows' heir) and the Layout rows to the Layout tab, 2026-12-05; Web footer under Reply footer and the Tool bars run the Toolbars tab, 2026-11-21; Reply footer under User line style, later on 2026-11-01; Gradient rules under Themed external windows, 2026-11-01; the four bars a run of their own after Menus max height, Tool bars, later on 2026-10-12; Toolbar order under Show home bar and Show home bar under Show performance bar, 2026-10-12; Themed external windows under Themed background (the last row before), later on 2026-10-03; Themed background under Theme, 2026-10-03; five runs since 2026-10-01 (the user's call): who and where, the input line, the transcript, the screen, the outside apps; before that: Menus max height under Theme, 2026-10-01; Image editor under Draft editor, later on 2026-09-24; Interface › Message history under the typo intercept, 2026-09-25; Theme under Show toolbar and Themed image viewer last, later on 2026-09-27; Show performance bar under Show toolbar, 2026-09-29
        // Show performance bar (2026-09-29): a picker of five looks, off by default, no reconnect; the four in led by default since 2026-10-02 (the user's ask).
        Assert.False(SettingsMenu.IsToggle(SettingsField.ShowPerformanceBar));
        Assert.Equal("Performance bar", SettingsMenu.FieldName(SettingsField.ShowPerformanceBar));   // "Show performance bar" until 2026-10-12, the user's name
        Assert.Equal("CPU, RAM, GPU, " + Perf.PerfText.VramLabel + ", CTX, TOKS, TTFT · led", SettingsMenu.FieldValue(SettingsField.ShowPerformanceBar, data, _settings.ProfileDirectory));   // TOKS and TTFT since 2026-12-13 (neon's defaults)
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ShowPerformanceBar, new AppSettingsData { PerformanceBarItems = [] }, _settings.ProfileDirectory));
        // A checklist since 2026-09-30: the checked meters and the look.
        Assert.Equal("CPU, NET↑ · gauge", SettingsMenu.FieldValue(SettingsField.ShowPerformanceBar, new AppSettingsData { PerformanceBarItems = ["netup", "cpu"], PerformanceBarLook = "gauge" }, _settings.ProfileDirectory));
        // Draft editor (2026-09-19): typed, the General tab's last row, blank = the shell's default for .txt, no reconnect (read at each /draft).
        Assert.False(SettingsMenu.IsToggle(SettingsField.DraftEditor));
        Assert.Equal("Draft editor", SettingsMenu.FieldName(SettingsField.DraftEditor));
        Assert.Equal(SettingsMenu.DefaultDraftEditorLabel, SettingsMenu.FieldValue(SettingsField.DraftEditor, data, _settings.ProfileDirectory));
        Assert.Equal("code --wait", SettingsMenu.FieldValue(SettingsField.DraftEditor, new AppSettingsData { DraftEditor = "code --wait" }, _settings.ProfileDirectory));
        Assert.Equal("", SettingsMenu.EditableValue(SettingsField.DraftEditor, data));
        Assert.Equal("code --wait", SettingsMenu.EditableValue(SettingsField.DraftEditor, new AppSettingsData { DraftEditor = "code --wait" }));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.DraftEditor) || SettingsMenu.IsLlmField(SettingsField.DraftEditor) || SettingsMenu.IsTtsField(SettingsField.DraftEditor) || SettingsMenu.IsVoiceField(SettingsField.DraftEditor));
        // The message queue (2026-09-18): two pickers since 2026-10-09 (Queue messages was a toggle until then), the General tab's rows right under Working directory (the user's place), no reconnect.
        Assert.False(SettingsMenu.IsToggle(SettingsField.QueueMode));
        Assert.False(SettingsMenu.IsToggle(SettingsField.QueueCancelMode));
        Assert.Equal("Queue mode", SettingsMenu.FieldName(SettingsField.QueueMode));
        Assert.Equal("Queue cancel mode", SettingsMenu.FieldName(SettingsField.QueueCancelMode));
        Assert.Equal("automatic", SettingsMenu.FieldValue(SettingsField.QueueMode, data, _settings.ProfileDirectory));
        Assert.Equal("manual", SettingsMenu.FieldValue(SettingsField.QueueMode, new AppSettingsData { QueueMode = "manual" }, _settings.ProfileDirectory));
        Assert.Equal("hold", SettingsMenu.FieldValue(SettingsField.QueueCancelMode, data, _settings.ProfileDirectory));
        Assert.Equal("drain", SettingsMenu.FieldValue(SettingsField.QueueCancelMode, new AppSettingsData { QueueCancelMode = "drain" }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.QueueMode) || SettingsMenu.RefusedMidTurn(SettingsField.QueueCancelMode));
        Assert.Equal("automatic [#9A8BB8]messages sent during a reply are queued and sent when it ends[/]", SettingsMenu.QueueModeLabel("automatic"));
        Assert.Equal("manual    [#9A8BB8]messages are always queued and sent one at a time with ➤ send on /queue[/]", SettingsMenu.QueueModeLabel("manual"));
        Assert.Equal("off       [#9A8BB8]no queue: a line sent during a reply goes when it ends, unlisted[/]", SettingsMenu.QueueModeLabel("off"));
        Assert.Equal("hold  [#9A8BB8]a canceled reply holds the queue; your next message runs first, then it resumes[/]", SettingsMenu.QueueCancelModeLabel("hold"));
        Assert.Equal("drain [#9A8BB8]a canceled reply sends the next queued message at once[/]", SettingsMenu.QueueCancelModeLabel("drain"));
        Assert.Equal("empty [#9A8BB8]a canceled reply drops every queued message[/]", SettingsMenu.QueueCancelModeLabel("empty"));
        // Show header (2026-10-01, the user's ask): a toggle under Welcome splash, on by default, no reconnect (read at each banner draw).
        Assert.True(SettingsMenu.IsToggle(SettingsField.ShowHeader));
        Assert.Equal("Show header", SettingsMenu.FieldName(SettingsField.ShowHeader));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ShowHeader, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ShowHeader, new AppSettingsData { ShowHeader = false }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ShowHeader) || SettingsMenu.IsLlmField(SettingsField.ShowHeader) || SettingsMenu.IsTtsField(SettingsField.ShowHeader) || SettingsMenu.IsVoiceField(SettingsField.ShowHeader));
        // Show working directory (2026-09-18): a toggle, the General tab's last row, no reconnect (read at each banner draw).
        Assert.True(SettingsMenu.IsToggle(SettingsField.ShowWorkingDirectory));
        Assert.Equal("Working directory in header", SettingsMenu.FieldName(SettingsField.ShowWorkingDirectory));   // "Show working directory" until 2026-09-21
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ShowWorkingDirectory, data, _settings.ProfileDirectory));   // off by default since 2026-09-21
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ShowWorkingDirectory, new AppSettingsData { ShowWorkingDirectory = true }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ShowWorkingDirectory) || SettingsMenu.IsLlmField(SettingsField.ShowWorkingDirectory) || SettingsMenu.IsTtsField(SettingsField.ShowWorkingDirectory) || SettingsMenu.IsVoiceField(SettingsField.ShowWorkingDirectory));
        // Themed external windows (Themed image viewer, the General tab's last row, from later on 2026-09-27 until 2026-10-03): a toggle under Themed background, on by default, no reconnect.
        Assert.True(SettingsMenu.IsToggle(SettingsField.ThemedExternalWindows));
        Assert.Equal("Themed external windows", SettingsMenu.FieldName(SettingsField.ThemedExternalWindows));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ThemedExternalWindows, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ThemedExternalWindows, new AppSettingsData { ThemedExternalWindows = false }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ThemedExternalWindows) || SettingsMenu.IsLlmField(SettingsField.ThemedExternalWindows) || SettingsMenu.IsTtsField(SettingsField.ThemedExternalWindows) || SettingsMenu.IsVoiceField(SettingsField.ThemedExternalWindows));
        // Themed background (2026-10-03): a toggle under Theme, on by default, no reconnect (the pane reads it per frame).
        Assert.True(SettingsMenu.IsToggle(SettingsField.ThemedBackground));
        Assert.Equal("Themed background", SettingsMenu.FieldName(SettingsField.ThemedBackground));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ThemedBackground, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ThemedBackground, new AppSettingsData { ThemedBackground = false }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ThemedBackground) || SettingsMenu.IsLlmField(SettingsField.ThemedBackground) || SettingsMenu.IsTtsField(SettingsField.ThemedBackground) || SettingsMenu.IsVoiceField(SettingsField.ThemedBackground));
        // Show file diffs and Options › Edit diff max lines (later on 2026-10-03): a toggle on by default, then the typed cap, 0 the header alone.
        Assert.True(SettingsMenu.IsToggle(SettingsField.ShowFileDiffs));
        Assert.False(SettingsMenu.IsToggle(SettingsField.DiffMaxLines));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ShowFileDiffs, data, _settings.ProfileDirectory));
        Assert.Equal("10 lines", SettingsMenu.FieldValue(SettingsField.DiffMaxLines, data, _settings.ProfileDirectory));
        Assert.Equal("header only", SettingsMenu.FieldValue(SettingsField.DiffMaxLines, new AppSettingsData { DiffMaxLines = 0 }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ShowFileDiffs) || SettingsMenu.IsLlmField(SettingsField.DiffMaxLines));
        // Diff collapse count (2026-10-04): typed, 10 by default, 0 off.
        Assert.False(SettingsMenu.IsToggle(SettingsField.DiffCollapseCount));
        Assert.Equal("10 lines", SettingsMenu.FieldValue(SettingsField.DiffCollapseCount, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.DiffCollapseCount, new AppSettingsData { DiffCollapseCount = 0 }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.DiffCollapseCount) || SettingsMenu.IsLlmField(SettingsField.DiffCollapseCount));
        // Show toolbar (2026-09-21): the General row after it, a toggle, no reconnect (the pane reads it at each draw).
        Assert.False(SettingsMenu.IsToggle(SettingsField.ToolbarItems));   // a checklist since 2026-09-29, the user's ask
        Assert.Equal("Tool bar", SettingsMenu.FieldName(SettingsField.ToolbarItems));   // "Show toolbar" until 2026-10-12, then "Toolbar" for a few hours: the user's names
        Assert.Equal("Status bar", SettingsMenu.FieldName(SettingsField.StatusBarItems));   // "Hint bar" from later on 2026-10-12 until 2026-10-14, the user's names
        // Hints bar (2026-10-14): a picker, auto by default, no reconnect (the pane reads it at every tick).
        Assert.Equal("Hints bar", SettingsMenu.FieldName(SettingsField.HintsBar));
        Assert.False(SettingsMenu.IsToggle(SettingsField.HintsBar));
        Assert.Equal(HintsBarMode.Auto, SettingsMenu.FieldValue(SettingsField.HintsBar, data, _settings.ProfileDirectory));
        Assert.Equal(HintsBarMode.Off, SettingsMenu.FieldValue(SettingsField.HintsBar, new AppSettingsData { HintsBar = " OFF " }, _settings.ProfileDirectory));
        Assert.Equal(HintsBarMode.Auto, SettingsMenu.FieldValue(SettingsField.HintsBar, new AppSettingsData { HintsBar = "nonsense" }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.HintsBar) || SettingsMenu.IsLlmField(SettingsField.HintsBar));
        Assert.Equal("20 of 52", SettingsMenu.FieldValue(SettingsField.ToolbarItems, data, _settings.ProfileDirectory));   // 20 of 54 since 🧱 the isolation network (2026-12-09); of 52 until 📥 (2026-12-08); of 51 since the KV cache (2026-12-05);   // the defaults (19 of 50 until 🐚 went, 2026-12-01; of 49 until 💖, 2026-11-29; 17 until 2026-11-23, the neon profile's since; 14 until 🪄, 📊 and 🙋 became defaults, of 49 until 🎭 went, 2026-11-07; of 48 until 🪄, 2026-11-01; 📱 since 2026-10-17; 📣 since 2026-10-14; ⏳ since 2026-10-13, of 40 with it; 🌄 since 2026-10-10): 5 of 13 from later on 2026-09-29, 3 from 2026-10-02; of 30 and 7 from 2026-10-03; 10 since 2026-10-05; of 39 with Model name, 2026-10-12
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ToolbarItems, new AppSettingsData { ToolbarItems = [] }, _settings.ProfileDirectory));
        Assert.Equal("3 of 52", SettingsMenu.FieldValue(SettingsField.ToolbarItems, new AppSettingsData { ToolbarItems = ["usage", "PATH", " tools ", "nonsense"] }, _settings.ProfileDirectory));   // of 52 until 📥 (2026-12-08); of 50 until 🐚 went (2026-12-01); of 49 until 💖 (2026-11-29); of 49 until 🎭 went (2026-11-07)
        Assert.Equal("all", SettingsMenu.FieldValue(SettingsField.ToolbarItems, new AppSettingsData { ToolbarItems = [.. ToolbarItems.Names] }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ToolbarItems) || SettingsMenu.IsLlmField(SettingsField.ToolbarItems) || SettingsMenu.IsTtsField(SettingsField.ToolbarItems) || SettingsMenu.IsVoiceField(SettingsField.ToolbarItems));
        // Welcome splash (2026-09-18): the General tab's row before Show working directory (the user's order), no reconnect; a picker since 2026-09-24.
        Assert.False(SettingsMenu.IsToggle(SettingsField.WelcomeSplash));
        Assert.Equal("Welcome splash", SettingsMenu.FieldName(SettingsField.WelcomeSplash));
        Assert.Equal("image", SettingsMenu.FieldValue(SettingsField.WelcomeSplash, data, _settings.ProfileDirectory));
        Assert.Equal("robot", SettingsMenu.FieldValue(SettingsField.WelcomeSplash, new AppSettingsData { WelcomeSplashMode = "robot" }, _settings.ProfileDirectory));
        // The padding and the dim hint; the hints' words are SplashModeTests' to pin.
        Assert.Equal("image [#9A8BB8]" + SplashMode.Describe("image") + "[/]", SettingsMenu.WelcomeSplashModeLabel("image"));
        Assert.Equal("robot [#9A8BB8]" + SplashMode.Describe("robot") + "[/]", SettingsMenu.WelcomeSplashModeLabel("robot"));
        Assert.Equal("off   [#9A8BB8]" + SplashMode.Describe("off") + "[/]", SettingsMenu.WelcomeSplashModeLabel("off"));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.WelcomeSplash) || SettingsMenu.IsLlmField(SettingsField.WelcomeSplash) || SettingsMenu.IsTtsField(SettingsField.WelcomeSplash) || SettingsMenu.IsVoiceField(SettingsField.WelcomeSplash));
        // Menus max height (2026-10-01, the user's ask and name): a picker of three heights, full-screen by default (three-quarters until later that day), no reconnect.
        Assert.False(SettingsMenu.IsToggle(SettingsField.MenuMaxHeight));
        Assert.Equal("Menus max height", SettingsMenu.FieldName(SettingsField.MenuMaxHeight));
        Assert.Equal("full", SettingsMenu.FieldValue(SettingsField.MenuMaxHeight, data, _settings.ProfileDirectory));
        Assert.Equal("half", SettingsMenu.FieldValue(SettingsField.MenuMaxHeight, new AppSettingsData { MenuMaxHeight = "half" }, _settings.ProfileDirectory));
        Assert.Equal("half           [#9A8BB8]a menu takes at most half the window[/]", SettingsMenu.MenuMaxHeightLabel("half"));
        Assert.Equal("three-quarters [#9A8BB8]a menu takes at most three quarters of the window[/]", SettingsMenu.MenuMaxHeightLabel("three-quarters"));
        Assert.Equal("full           [#9A8BB8]a menu grows to all but one row of the window[/]", SettingsMenu.MenuMaxHeightLabel("full"));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.MenuMaxHeight) || SettingsMenu.IsLlmField(SettingsField.MenuMaxHeight) || SettingsMenu.IsTtsField(SettingsField.MenuMaxHeight) || SettingsMenu.IsVoiceField(SettingsField.MenuMaxHeight));
        // The two line switches of 2026-09-18: the General tab's last rows and the last enum members, toggles, no reconnect.
        Assert.True(SettingsMenu.IsToggle(SettingsField.HideExitAutocomplete));
        Assert.True(SettingsMenu.IsToggle(SettingsField.CommandTypoIntercept));
        Assert.Equal("Show /exit in autocomplete", SettingsMenu.FieldName(SettingsField.HideExitAutocomplete));
        Assert.Equal("Command typo intercept", SettingsMenu.FieldName(SettingsField.CommandTypoIntercept));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.HideExitAutocomplete, data, _settings.ProfileDirectory));   // the row asks "show?" since 2026-10-13
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.HideExitAutocomplete, new AppSettingsData { HideExitAutocomplete = false }, _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.CommandTypoIntercept, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.CommandTypoIntercept, new AppSettingsData { CommandTypoIntercept = false }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.HideExitAutocomplete) || SettingsMenu.RefusedMidTurn(SettingsField.CommandTypoIntercept));
        // The draft row's emoji button (2026-10-11): a toggle, off by default since 2026-12-05 (the user's call; on from later on 2026-10-11), no reconnect, allowed mid-turn.
        Assert.True(SettingsMenu.IsToggle(SettingsField.EmojiPicker));
        Assert.Equal("Emoji picker", SettingsMenu.FieldName(SettingsField.EmojiPicker));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.EmojiPicker, data, _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.EmojiPicker, new AppSettingsData { EmojiPicker = true }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.EmojiPicker));
        // MIDI input (2026-11-12, the MIDI plan): under Emoji picker, off by default, flipped mid-reply too.
        Assert.True(SettingsMenu.IsToggle(SettingsField.MidiInput));
        Assert.Equal("MIDI input", SettingsMenu.FieldName(SettingsField.MidiInput));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.MidiInput, data, _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.MidiInput, new AppSettingsData { MidiInput = true }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.MidiInput));
        Assert.Equal("learned MIDI buttons do what they are bound to", SettingsMenu.ToggleDescribe(SettingsField.MidiInput, true));
        Assert.Equal("the MIDI devices are let go", SettingsMenu.ToggleDescribe(SettingsField.MidiInput, false));
        // Paste preview lines (2026-09-16): the General tab's last row until 2026-09-18, typed, 0 = off, no reconnect, allowed mid-turn.
        Assert.False(SettingsMenu.IsToggle(SettingsField.PastePreviewLines));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.PastePreviewLines));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.PastePreviewLines) || SettingsMenu.IsTtsField(SettingsField.PastePreviewLines) || SettingsMenu.IsVoiceField(SettingsField.PastePreviewLines));
        Assert.Equal("Paste preview lines", SettingsMenu.FieldName(SettingsField.PastePreviewLines));
        Assert.Equal("25 lines", SettingsMenu.FieldValue(SettingsField.PastePreviewLines, data, _settings.ProfileDirectory));
        Assert.Equal("1 line", SettingsMenu.FieldValue(SettingsField.PastePreviewLines, new AppSettingsData { PastePreviewLines = 1 }, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.PastePreviewLines, new AppSettingsData { PastePreviewLines = 0 }, _settings.ProfileDirectory));
        Assert.Equal("25", SettingsMenu.EditableValue(SettingsField.PastePreviewLines, data));
        Assert.Equal("must be 0 to 200 lines", SettingsMenu.PastePreviewLinesRangeError);
        // Interface › Show markdown (2026-09-16): the General tab's row above it, a toggle on by default, no reconnect, allowed mid-turn.
        Assert.True(SettingsMenu.IsToggle(SettingsField.TranscriptMarkdown));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.TranscriptMarkdown));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.TranscriptMarkdown) || SettingsMenu.IsTtsField(SettingsField.TranscriptMarkdown) || SettingsMenu.IsVoiceField(SettingsField.TranscriptMarkdown));
        Assert.Equal("Show markdown", SettingsMenu.FieldName(SettingsField.TranscriptMarkdown));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.TranscriptMarkdown, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.TranscriptMarkdown, new AppSettingsData { TranscriptMarkdown = false }, _settings.ProfileDirectory));
        // The @-mention folder mode (2026-09-16; @ folder pick on the Mentions tab since 2026-12-28): the Files tab's last row since 2026-09-17 (General's row under the thumbnail size before), a picker, no reconnect, allowed mid-turn.
        Assert.False(SettingsMenu.IsToggle(SettingsField.FileMentionFolderMode));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.FileMentionFolderMode));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.FileMentionFolderMode) || SettingsMenu.IsTtsField(SettingsField.FileMentionFolderMode) || SettingsMenu.IsVoiceField(SettingsField.FileMentionFolderMode));
        Assert.Equal("@ folder pick", SettingsMenu.FieldName(SettingsField.FileMentionFolderMode));
        Assert.Equal("remain", SettingsMenu.FieldValue(SettingsField.FileMentionFolderMode, data, _settings.ProfileDirectory));   // the default since 2026-09-19
        Assert.Equal("apply", SettingsMenu.FieldValue(SettingsField.FileMentionFolderMode, new AppSettingsData { FileMentionFolderMode = "apply" }, _settings.ProfileDirectory));
        Assert.Equal("apply  " + Theme.DimMarkup("insert @folder/ and close the list"), SettingsMenu.MentionFolderModeLabel("apply"));
        Assert.Equal("remain " + Theme.DimMarkup("insert @folder/ and keep listing inside it"), SettingsMenu.MentionFolderModeLabel("remain"));
        // The Files tab (2026-09-15; /tools' second since 2026-09-19): the file-tools switch first (the Safe edits switch under it from 2026-09-17 until 2026-10-01, when File safe edits went),
        // then the two /tree rows that were General's last two, then the @-mention folder mode (General's until 2026-09-17); none a reconnect, none refused mid-turn (read at each tool call).
        Assert.Equal(new[] { SettingsField.FileTools, SettingsField.FileDeletesToRecycleBin, SettingsField.FileCheckpoints, SettingsField.FileCheckpointKeepDays, SettingsField.FileCheckpointMaxMegabytes, SettingsField.FileCheckpointLargestFileMegabytes, SettingsField.FileBrowserMode, SettingsField.FileTreeMaxLength, SettingsField.FileTreeShowSizes, SettingsField.FileViewImageMaxPerCall, SettingsField.FileSearchMaxResults, SettingsField.DraftEditor, SettingsField.CodeEditor }, ToolsMenuTests.TabFields(ToolsText.FileMenuTitle));   // the five picture rows on the Image menu since 2026-10-10; the pasted pictures' folder last (2026-10-09); image_edit's three last (2026-10-04); the search cap (2026-10-01), the view_image cap before it (2026-09-19); the browser mode under the folder mode, 2026-09-21
        Assert.True(SettingsMenu.IsToggle(SettingsField.FileTools));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.FileTools));
        Assert.Equal("File tools", SettingsMenu.FieldName(SettingsField.FileTools));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.FileTools, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.FileTools, new AppSettingsData { FileTools = false }, _settings.ProfileDirectory));
        Assert.DoesNotContain(ToolsMenuTests.TabFields(ToolsText.FileMenuTitle), f => SettingsMenu.FieldName(f).Contains("safe edits", StringComparison.OrdinalIgnoreCase));   // gone 2026-10-01
        Assert.Equal(ToolsMenuTests.TabFields(ToolsText.FileMenuTitle).Max(f => SettingsMenu.FieldName(f).Length) + 2, SettingsMenu.LabelWidthOf(ToolsMenuTests.TabFields(ToolsText.FileMenuTitle)));
        // The web rows (2026-09-15): the Web tab (titled Browser until later that day; /tools' last from 2026-09-19, third since later on 2026-09-21), in this order, none a reconnect — one toggle, three pickers (the network mode in the LAN switch's slot since 2026-09-18; the search method above the URL it governs, its own section under Metasearch since 2026-11-07), two typed rows that may be empty, a typed count.
        Assert.Equal(new[] { SettingsField.WebTools, SettingsField.WebBrowserMode, SettingsField.WebBrowserPath, SettingsField.WebBrowserBotcheckWindow, SettingsField.WebBrowserHomePage, SettingsField.BrowserPrivacy, SettingsField.WebOpenLinksIn, SettingsField.WebBrowserNetworkMode, SettingsField.WebSearchMethod, SettingsField.WebSearchMaxResults, SettingsField.WebMetasearchEngines, SettingsField.WebMetasearchSafeSearch, SettingsField.WebMetasearchBraveApiKey, SettingsField.WebSearxngUrl, SettingsField.WebDownloadMaxMegabytes }, ToolsMenuTests.TabFields(ToolsText.WebTabTitle));   // the download cap last (2026-10-01)
        // The shell rows (2026-09-21): the Shell tab (between Git and Web that day, between Files and Ask since later on) — the policy (the group's switch, a picker), the allowed list, the default shell (a picker), then the three typed caps,
        // the languages and their timeout (the tool bridge's toggle and its tool-call cap below them from later that day until 2026-10-23); none a reconnect. The outside-paths police (2026-09-22) sits third, under the list it guards beside.
        // Shell › Prefer native tools (2026-09-26) sits under the police, the other guard in front of the gate; the forbidden strings (2026-10-03) between them, the police's own list.
        Assert.Equal(new[] { SettingsField.ShellCommandPolicy, SettingsField.ShellCommandAllowed, SettingsField.ShellPolice, SettingsField.ShellPoliceJurisdiction, SettingsField.ShellPoliceForbiddenStrings, SettingsField.ShellIsolation, SettingsField.ShellIsolationNetwork, SettingsField.ShellIsolationHosts, SettingsField.ShellIsolationReadFolders, SettingsField.ShellPreferNative, SettingsField.ShellDefault, SettingsField.ShellTimeoutSeconds, SettingsField.ShellForegroundCapSeconds, SettingsField.ShellOutputMaxChars, SettingsField.ShellCodeLanguages, SettingsField.ShellCodeTimeoutSeconds }, ToolsMenuTests.TabFields(ToolsText.ShellTabTitle));
        Assert.Equal("Police", SettingsMenu.FieldName(SettingsField.ShellPolice));
        Assert.False(SettingsMenu.IsToggle(SettingsField.ShellPolice));   // a picker since 2026-12-02: off, on, strict
        Assert.False(SettingsMenu.IsLlmField(SettingsField.ShellPolice));
        Assert.Equal("patrol", SettingsMenu.FieldValue(SettingsField.ShellPolice, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ShellPolice, new AppSettingsData { ShellPolice = false }, _settings.ProfileDirectory));
        Assert.Equal("checks each command's text before it runs", NeonSidekick.Shell.ShellText.DescribePolice(NeonSidekick.Shell.ShellText.PolicePatrol));
        Assert.Equal("shell police disabled", NeonSidekick.Shell.ShellText.DescribePolice(NeonSidekick.Shell.ShellText.PoliceOff));
        Assert.Equal("Code languages", SettingsMenu.FieldName(SettingsField.ShellCodeLanguages));
        Assert.Equal("Code default timeout", SettingsMenu.FieldName(SettingsField.ShellCodeTimeoutSeconds));
        Assert.Equal("powershell, python, node", SettingsMenu.FieldValue(SettingsField.ShellCodeLanguages, data, _settings.ProfileDirectory));
        Assert.Equal("python", SettingsMenu.FieldValue(SettingsField.ShellCodeLanguages, new AppSettingsData { ShellCodeLanguages = ["python", "ruby"] }, _settings.ProfileDirectory));
        Assert.Equal("300 seconds", SettingsMenu.FieldValue(SettingsField.ShellCodeTimeoutSeconds, data, _settings.ProfileDirectory));
        Assert.Equal("300", SettingsMenu.EditableValue(SettingsField.ShellCodeTimeoutSeconds, data));
        Assert.Equal("must be 1 to 3600 seconds", SettingsMenu.ShellCodeTimeoutSecondsRangeError);
        Assert.Equal("[[x]] python     [#9A8BB8]a .py through python.exe[/]", SettingsMenu.CodeLanguageLabel("python", enabled: true, installed: true));   // the marks escaped for markup
        Assert.Equal("[[ ]] node       [#9A8BB8]a .js through node.exe — not found[/]", SettingsMenu.CodeLanguageLabel("node", enabled: false, installed: false));
        Assert.Equal("Shell policy", SettingsMenu.FieldName(SettingsField.ShellCommandPolicy));
        Assert.Equal("Allowed commands", SettingsMenu.FieldName(SettingsField.ShellCommandAllowed));
        Assert.Equal("Default shell", SettingsMenu.FieldName(SettingsField.ShellDefault));
        Assert.Equal("Default timeout", SettingsMenu.FieldName(SettingsField.ShellTimeoutSeconds));
        Assert.Equal("Max timeout", SettingsMenu.FieldName(SettingsField.ShellForegroundCapSeconds));
        Assert.Equal("Output max chars", SettingsMenu.FieldName(SettingsField.ShellOutputMaxChars));
        Assert.Equal("Prefer native tools", SettingsMenu.FieldName(SettingsField.ShellPreferNative));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ShellPreferNative, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ShellPreferNative, new AppSettingsData { ShellPreferNative = false }, _settings.ProfileDirectory));
        Assert.Equal([SettingsField.ShellIsolation, SettingsField.ShellPreferNative], ToolsMenuTests.TabFields(ToolsText.ShellTabTitle).Where(SettingsMenu.IsToggle));   // the police a picker since 2026-12-02 (off, on, watch)
        Assert.Equal([SettingsField.ShellIsolation, SettingsField.ShellIsolationNetwork, SettingsField.ShellIsolationHosts, SettingsField.ShellIsolationReadFolders], ToolsMenuTests.TabFields(ToolsText.ShellTabTitle).Where(SettingsMenu.RefusedMidTurn));   // only the isolation rows (2026-11-30): a foreground isolated command isn't cut off under a reply
        Assert.Equal("ask", SettingsMenu.FieldValue(SettingsField.ShellCommandPolicy, data, _settings.ProfileDirectory));
        Assert.Equal("(none)", SettingsMenu.FieldValue(SettingsField.ShellCommandAllowed, data, _settings.ProfileDirectory));
        Assert.Equal("1 prefix", SettingsMenu.FieldValue(SettingsField.ShellCommandAllowed, new AppSettingsData { ShellCommandAllowed = ["git push"] }, _settings.ProfileDirectory));
        Assert.Equal("2 prefixes", SettingsMenu.FieldValue(SettingsField.ShellCommandAllowed, new AppSettingsData { ShellCommandAllowed = ["git push", "python"] }, _settings.ProfileDirectory));
        Assert.Equal("powershell", SettingsMenu.FieldValue(SettingsField.ShellDefault, data, _settings.ProfileDirectory));
        Assert.Equal("180 seconds", SettingsMenu.FieldValue(SettingsField.ShellTimeoutSeconds, data, _settings.ProfileDirectory));
        Assert.Equal("600 seconds", SettingsMenu.FieldValue(SettingsField.ShellForegroundCapSeconds, data, _settings.ProfileDirectory));
        Assert.Equal("30,000 chars", SettingsMenu.FieldValue(SettingsField.ShellOutputMaxChars, data, _settings.ProfileDirectory));
        Assert.Equal("180", SettingsMenu.EditableValue(SettingsField.ShellTimeoutSeconds, data));
        Assert.Equal("600", SettingsMenu.EditableValue(SettingsField.ShellForegroundCapSeconds, data));
        Assert.Equal("30000", SettingsMenu.EditableValue(SettingsField.ShellOutputMaxChars, data));
        Assert.Equal("must be 1 to 3600 seconds", SettingsMenu.ShellTimeoutSecondsRangeError);
        Assert.Equal("must be 10 to 3600 seconds", SettingsMenu.ShellForegroundCapSecondsRangeError);
        Assert.Equal("must be 2000 to 500000 chars", SettingsMenu.ShellOutputMaxCharsRangeError);
        Assert.Equal("🔒 ask  [#9A8BB8]you approve each command not on the allow list[/]", SettingsMenu.CommandPolicyLabel("ask"));   // the toolbar's glyph first (2026-12-02)
        Assert.Equal("🚀 yolo [#9A8BB8]commands run unasked; the shell police still checks[/]", SettingsMenu.CommandPolicyLabel("yolo"));
        Assert.Equal("🚫 off  [#9A8BB8]no shell or script tool is offered[/]", SettingsMenu.CommandPolicyLabel("off"));
        Assert.Equal("bash       [#9A8BB8]Git Bash, when bash.exe is found — not found[/]", SettingsMenu.ShellLabel("bash", installed: false));
        Assert.Equal("cmd        [#9A8BB8]cmd.exe: batch syntax[/]", SettingsMenu.ShellLabel("cmd", installed: true));
        Assert.Equal("Allowed commands: git push removed", SettingsMenu.PrefixRemovedNotice("git push"));
        // The allowed list's title row (2026-12-01, the user's ask: the policy buttons out, clear all in): clear all on c and Shift+Del;
        // the hints, the pane's with its key, the prompt's and the empty list's without.
        var clear = Assert.Single(SettingsMenu.AllowedCommandButtons);
        Assert.Equal((QueueMenu.ClearAllButton, (char?)'c', ConsoleKey.Delete, ConsoleModifiers.Shift), (clear.Title, clear.Key, clear.NamedKey, clear.NamedModifiers));
        Assert.Equal("Enter = add or remove · Alt + c clear all · Esc = back", SettingsMenu.AllowedCommandsPaneKeys);
        Assert.Equal("Enter = add or remove · Esc = back", SettingsMenu.AllowedCommandsKeys);
        Assert.Equal("Enter = add · Esc = back", SettingsMenu.AllowedCommandsEmptyKeys);
        Assert.Equal("Allowed commands: all 31 cleared", SettingsMenu.AllowedClearedNotice(31));
        Assert.Equal("Clear all 31 allowed commands (2 for this session)? Each will ask again.", SettingsMenu.ClearAllowedQuestion(31, 2));
        Assert.Equal("Clear all 31 allowed commands? Each will ask again.", SettingsMenu.ClearAllowedQuestion(31, 0));
        Assert.Equal("Allowed commands: git push is already in the list", SettingsMenu.AllowedDuplicateNotice(["git push"]));
        Assert.Equal("Allowed commands: \"$x = 1\" has no command that can be allowed", SettingsMenu.AllowedRefusedNotice("$x = 1"));
        // The git rows (2026-09-20): the Git tab (Git (native), the last, since later on 2026-09-21) — the switch, then the two caps alphabetically; typed, none a reconnect.
        Assert.Equal(new[] { SettingsField.GitLibTools, SettingsField.GitLibDiffMaxLines, SettingsField.GitLibLogMaxCommits, SettingsField.GitLibEmail, SettingsField.GitLibName }, ToolsMenuTests.TabFields(ToolsText.GitTabTitle));
        // The identity pair (2026-09-21): typed, empty allowed and shown as (not set), no validation.
        Assert.Equal("User email", SettingsMenu.FieldName(SettingsField.GitLibEmail));   // the GitLib labels, later on 2026-09-21
        Assert.Equal("User name", SettingsMenu.FieldName(SettingsField.GitLibName));
        Assert.Equal("(not set)", SettingsMenu.FieldValue(SettingsField.GitLibEmail, data, _settings.ProfileDirectory));
        Assert.Equal("(not set)", SettingsMenu.FieldValue(SettingsField.GitLibName, data, _settings.ProfileDirectory));
        Assert.Equal("me@example.invalid", SettingsMenu.FieldValue(SettingsField.GitLibEmail, new AppSettingsData { GitLibEmail = "me@example.invalid" }, _settings.ProfileDirectory));
        Assert.Equal("Some User", SettingsMenu.FieldValue(SettingsField.GitLibName, new AppSettingsData { GitLibName = "Some User" }, _settings.ProfileDirectory));
        Assert.Equal("", SettingsMenu.EditableValue(SettingsField.GitLibEmail, data));
        Assert.Equal("", SettingsMenu.EditableValue(SettingsField.GitLibName, data));
        Assert.False(SettingsMenu.IsToggle(SettingsField.GitLibEmail));
        Assert.False(SettingsMenu.IsToggle(SettingsField.GitLibName));
        Assert.Equal("GitLib tools", SettingsMenu.FieldName(SettingsField.GitLibTools));
        Assert.Equal("Diff max lines", SettingsMenu.FieldName(SettingsField.GitLibDiffMaxLines));
        Assert.Equal("Log max commits", SettingsMenu.FieldName(SettingsField.GitLibLogMaxCommits));
        Assert.True(SettingsMenu.IsToggle(SettingsField.GitLibTools));
        Assert.False(SettingsMenu.IsToggle(SettingsField.GitLibDiffMaxLines));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.GitLibTools, data, _settings.ProfileDirectory));   // off by default since later on 2026-09-21
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.GitLibTools, new AppSettingsData { GitLibTools = true }, _settings.ProfileDirectory));
        Assert.Equal("500 lines", SettingsMenu.FieldValue(SettingsField.GitLibDiffMaxLines, data, _settings.ProfileDirectory));
        Assert.Equal("20 commits", SettingsMenu.FieldValue(SettingsField.GitLibLogMaxCommits, data, _settings.ProfileDirectory));
        Assert.Equal("1 commit", SettingsMenu.FieldValue(SettingsField.GitLibLogMaxCommits, new AppSettingsData { GitLibLogMaxCommits = 1 }, _settings.ProfileDirectory));
        Assert.Equal("500", SettingsMenu.EditableValue(SettingsField.GitLibDiffMaxLines, data));
        Assert.Equal("20", SettingsMenu.EditableValue(SettingsField.GitLibLogMaxCommits, data));
        Assert.Equal("must be 20 to 5000 lines", SettingsMenu.GitLibDiffMaxLinesRangeError);
        Assert.Equal("must be 1 to 200 commits", SettingsMenu.GitLibLogMaxCommitsRangeError);
        Assert.Equal("gitlib tools enabled", SettingsMenu.ToggleDescribe(SettingsField.GitLibTools, true));
        Assert.Equal("gitlib tools disabled", SettingsMenu.ToggleDescribe(SettingsField.GitLibTools, false));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.GitLibTools));
        Assert.Equal("Search method", SettingsMenu.FieldName(SettingsField.WebSearchMethod));
        Assert.Equal("metasearch", SettingsMenu.FieldValue(SettingsField.WebSearchMethod, data, _settings.ProfileDirectory));
        Assert.Equal("searxng", SettingsMenu.FieldValue(SettingsField.WebSearchMethod, new AppSettingsData { WebSearchMethod = "searxng" }, _settings.ProfileDirectory));
        Assert.Equal("metasearch [#9A8BB8]built-in SearXNG port, no setup[/]", SettingsMenu.SearchMethodLabel("metasearch"));
        Assert.Equal("searxng    [#9A8BB8]external SearXNG instance at Web › SearXNG URL[/]", SettingsMenu.SearchMethodLabel("searxng"));
        foreach (var f in ToolsMenuTests.TabFields(ToolsText.GitTabTitle))
        {
            Assert.False(SettingsMenu.IsLlmField(f) || SettingsMenu.IsTtsField(f) || SettingsMenu.IsVoiceField(f));
        }

        Assert.True(SettingsMenu.IsToggle(SettingsField.WebTools));
        Assert.False(SettingsMenu.IsToggle(SettingsField.WebBrowserNetworkMode));
        Assert.False(SettingsMenu.IsToggle(SettingsField.WebBrowserMode) || SettingsMenu.IsToggle(SettingsField.WebBrowserPath) || SettingsMenu.IsToggle(SettingsField.WebSearxngUrl) || SettingsMenu.IsToggle(SettingsField.WebSearchMaxResults) || SettingsMenu.IsToggle(SettingsField.WebSearchMethod));
        Assert.Equal("Web tools", SettingsMenu.FieldName(SettingsField.WebTools));
        Assert.Equal("Browser mode", SettingsMenu.FieldName(SettingsField.WebBrowserMode));
        Assert.Equal("Browser path", SettingsMenu.FieldName(SettingsField.WebBrowserPath));
        Assert.Equal("Browser network mode", SettingsMenu.FieldName(SettingsField.WebBrowserNetworkMode));
        Assert.Equal("SearXNG URL", SettingsMenu.FieldName(SettingsField.WebSearxngUrl));
        Assert.Equal("Search max results", SettingsMenu.FieldName(SettingsField.WebSearchMaxResults));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.WebTools, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.WebTools, new AppSettingsData { WebTools = false }, _settings.ProfileDirectory));
        Assert.Equal("auto", SettingsMenu.FieldValue(SettingsField.WebBrowserMode, data, _settings.ProfileDirectory));
        Assert.Equal("browser", SettingsMenu.FieldValue(SettingsField.WebBrowserMode, new AppSettingsData { WebBrowserMode = "browser" }, _settings.ProfileDirectory));
        Assert.Equal("(auto: none found)", SettingsMenu.FieldValue(SettingsField.WebBrowserPath, data, _settings.ProfileDirectory));
        Assert.Equal("(auto: msedge.exe)", SettingsMenu.FieldValue(SettingsField.WebBrowserPath, data, _settings.ProfileDirectory, FakeBrowserPath));
        Assert.Equal(@"C:\tools\chrome.exe", SettingsMenu.FieldValue(SettingsField.WebBrowserPath, new AppSettingsData { WebBrowserPath = @"C:\tools\chrome.exe" }, _settings.ProfileDirectory, FakeBrowserPath));
        Assert.Equal("internet", SettingsMenu.FieldValue(SettingsField.WebBrowserNetworkMode, data, _settings.ProfileDirectory));
        Assert.Equal("both", SettingsMenu.FieldValue(SettingsField.WebBrowserNetworkMode, new AppSettingsData { WebBrowserNetworkMode = "both" }, _settings.ProfileDirectory));
        Assert.Equal("internet [#9A8BB8]public addresses alone; this machine and the local network refused[/]", SettingsMenu.NetworkModeLabel("internet"));
        Assert.Equal("lan      [#9A8BB8]this machine and the local network alone; the internet refused[/]", SettingsMenu.NetworkModeLabel("lan"));
        Assert.Equal("both     [#9A8BB8]every address[/]", SettingsMenu.NetworkModeLabel("both"));
        Assert.Equal("(not set)", SettingsMenu.FieldValue(SettingsField.WebSearxngUrl, data, _settings.ProfileDirectory));   // the engine is the method row's business (2026-09-15; "(built-in DuckDuckGo)" before)
        Assert.Equal("http://localhost:8080", SettingsMenu.FieldValue(SettingsField.WebSearxngUrl, new AppSettingsData { WebSearxngUrl = "http://localhost:8080" }, _settings.ProfileDirectory));
        Assert.Equal("20 results", SettingsMenu.FieldValue(SettingsField.WebSearchMaxResults, data, _settings.ProfileDirectory));
        Assert.Equal("1 result", SettingsMenu.FieldValue(SettingsField.WebSearchMaxResults, new AppSettingsData { WebSearchMaxResults = 1 }, _settings.ProfileDirectory));
        Assert.Equal("20", SettingsMenu.EditableValue(SettingsField.WebSearchMaxResults, data));
        Assert.Equal("", SettingsMenu.EditableValue(SettingsField.WebBrowserPath, data));
        Assert.Equal("", SettingsMenu.EditableValue(SettingsField.WebSearxngUrl, data));
        Assert.Equal("must be 1 to 20 results", SettingsMenu.WebSearchMaxResultsRangeError);
        Assert.Equal("auto    [#9A8BB8]the HTTP client, then a headless browser when a page is blocked or empty[/]", SettingsMenu.BrowserModeLabel("auto"));
        Assert.Equal("http    [#9A8BB8]the HTTP client alone, with browser-like headers[/]", SettingsMenu.BrowserModeLabel("http"));
        Assert.Equal("browser [#9A8BB8]a headless Edge, Chrome or Brave for every page; a PDF over HTTP[/]", SettingsMenu.BrowserModeLabel("browser"));
        Assert.Equal("Browser path: (auto: msedge.exe)", SettingsMenu.SavedNotice(SettingsField.WebBrowserPath, data, _settings.ProfileDirectory, FakeBrowserPath));
        // Interface › Show thumbnails (2026-12-05: Image thumbnail size, with the retired Show image thumbnails toggle's off): a Chat-tab picker, no reconnect.
        Assert.False(SettingsMenu.IsToggle(SettingsField.TranscriptThumbnails));
        Assert.Equal("Show thumbnails", SettingsMenu.FieldName(SettingsField.TranscriptThumbnails));
        Assert.Equal("small", SettingsMenu.FieldValue(SettingsField.TranscriptThumbnails, data, _settings.ProfileDirectory));
        Assert.Equal("large", SettingsMenu.FieldValue(SettingsField.TranscriptThumbnails, new AppSettingsData { TranscriptThumbnails = "large" }, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.TranscriptThumbnails, new AppSettingsData { TranscriptThumbnails = "off" }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.TranscriptThumbnails) || SettingsMenu.IsTtsField(SettingsField.TranscriptThumbnails) || SettingsMenu.IsVoiceField(SettingsField.TranscriptThumbnails));
        Assert.Equal("off      [#9A8BB8]no thumbnails[/]", SettingsMenu.TranscriptThumbnailsLabel("off"));
        Assert.Equal("tiny     [#9A8BB8]32 columns × 8 rows[/]", SettingsMenu.TranscriptThumbnailsLabel("tiny"));
        Assert.Equal("small    [#9A8BB8]48 columns × 12 rows[/]", SettingsMenu.TranscriptThumbnailsLabel("small"));
        Assert.Equal("medium   [#9A8BB8]64 columns × 16 rows[/]", SettingsMenu.TranscriptThumbnailsLabel("medium"));
        Assert.Equal("large    [#9A8BB8]80 columns × 20 rows[/]", SettingsMenu.TranscriptThumbnailsLabel("large"));
        Assert.Equal("xlarge   [#9A8BB8]96 columns × 24 rows[/]", SettingsMenu.TranscriptThumbnailsLabel("xlarge"));
        Assert.Equal("fullsize [#9A8BB8]fits the window[/]", SettingsMenu.TranscriptThumbnailsLabel("fullsize"));
        Assert.False(SettingsMenu.IsToggle(SettingsField.FileTreeMaxLength));
        Assert.True(SettingsMenu.IsToggle(SettingsField.FileTreeShowSizes));
        Assert.Equal("Tree max entries", SettingsMenu.FieldName(SettingsField.FileTreeMaxLength));
        Assert.Equal("Tree show sizes", SettingsMenu.FieldName(SettingsField.FileTreeShowSizes));
        Assert.Equal("500 entries", SettingsMenu.FieldValue(SettingsField.FileTreeMaxLength, data, _settings.ProfileDirectory));
        Assert.Equal("1 entry", SettingsMenu.FieldValue(SettingsField.FileTreeMaxLength, new AppSettingsData { FileTreeMaxLength = 1 }, _settings.ProfileDirectory));
        Assert.Equal("500", SettingsMenu.EditableValue(SettingsField.FileTreeMaxLength, data));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.FileTreeShowSizes, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.FileTreeShowSizes, new AppSettingsData { FileTreeShowSizes = false }, _settings.ProfileDirectory));
        Assert.Equal("must be 1 to 10000 entries", SettingsMenu.TreeMaxLengthRangeError);
        Assert.False(SettingsMenu.IsLlmField(SettingsField.FileTreeMaxLength) || SettingsMenu.IsTtsField(SettingsField.FileTreeMaxLength) || SettingsMenu.IsVoiceField(SettingsField.FileTreeMaxLength));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.FileTreeShowSizes) || SettingsMenu.IsTtsField(SettingsField.FileTreeShowSizes) || SettingsMenu.IsVoiceField(SettingsField.FileTreeShowSizes));
        // The view_image cap (2026-09-19, the user's ask): the Files tab's last row, typed, 1–100, 10 by default; no reconnect, allowed mid-turn (read at each call).
        Assert.False(SettingsMenu.IsToggle(SettingsField.FileViewImageMaxPerCall));
        Assert.Equal("Max view image", SettingsMenu.FieldName(SettingsField.FileViewImageMaxPerCall));
        Assert.Equal("10 pictures", SettingsMenu.FieldValue(SettingsField.FileViewImageMaxPerCall, data, _settings.ProfileDirectory));
        Assert.Equal("1 picture", SettingsMenu.FieldValue(SettingsField.FileViewImageMaxPerCall, new AppSettingsData { FileViewImageMaxPerCall = 1 }, _settings.ProfileDirectory));
        Assert.Equal("10", SettingsMenu.EditableValue(SettingsField.FileViewImageMaxPerCall, data));
        Assert.Equal("must be 1 to 100 pictures", SettingsMenu.ViewImageMaxPerCallRangeError);
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.FileViewImageMaxPerCall));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.FileViewImageMaxPerCall) || SettingsMenu.IsTtsField(SettingsField.FileViewImageMaxPerCall) || SettingsMenu.IsVoiceField(SettingsField.FileViewImageMaxPerCall));
        // Three tool caps made settings (2026-10-01, the user's ask): search_files' and unc_search's rows (200 until then), download_file's size (50 MB), the query tools' text (32,000);
        // each typed, none a reconnect, all allowed mid-turn (read at each call).
        foreach (var field in new[] { SettingsField.FileSearchMaxResults, SettingsField.WebDownloadMaxMegabytes, SettingsField.QueryResultMaxChars })
        {
            Assert.False(SettingsMenu.IsToggle(field));
            Assert.False(SettingsMenu.RefusedMidTurn(field));
            Assert.False(SettingsMenu.IsLlmField(field) || SettingsMenu.IsTtsField(field) || SettingsMenu.IsVoiceField(field));
        }

        Assert.Equal("Max search results", SettingsMenu.FieldName(SettingsField.FileSearchMaxResults));
        Assert.Equal("200 results", SettingsMenu.FieldValue(SettingsField.FileSearchMaxResults, data, _settings.ProfileDirectory));
        Assert.Equal("200", SettingsMenu.EditableValue(SettingsField.FileSearchMaxResults, data));
        Assert.Equal("must be 1 to 5000 results", SettingsMenu.FileSearchMaxResultsRangeError);
        Assert.Equal("Download max", SettingsMenu.FieldName(SettingsField.WebDownloadMaxMegabytes));
        Assert.Equal("50 MB", SettingsMenu.FieldValue(SettingsField.WebDownloadMaxMegabytes, data, _settings.ProfileDirectory));
        Assert.Equal("2,000 MB", SettingsMenu.FieldValue(SettingsField.WebDownloadMaxMegabytes, new AppSettingsData { WebDownloadMaxMegabytes = 2000 }, _settings.ProfileDirectory));
        Assert.Equal("50", SettingsMenu.EditableValue(SettingsField.WebDownloadMaxMegabytes, data));
        Assert.Equal("must be 1 to 102400 MB", SettingsMenu.WebDownloadMaxMegabytesRangeError);
        Assert.Equal("SQL query result max chars", SettingsMenu.FieldName(SettingsField.QueryResultMaxChars));
        Assert.Equal("32,000 chars", SettingsMenu.FieldValue(SettingsField.QueryResultMaxChars, data, _settings.ProfileDirectory));
        Assert.Equal("32000", SettingsMenu.EditableValue(SettingsField.QueryResultMaxChars, data));
        Assert.Equal("must be 1000 to 1000000 characters", SettingsMenu.QueryResultMaxCharsRangeError);
        Assert.Equal("must be 1 to 100000 rows", SettingsMenu.SqlQueryMaxRowsRangeError);   // 1000 until 2026-10-01
        // The profile name on the hint row: the last enum member (the flat list's last row), on the General tab under the new-profile mode, a toggle on by default, no reconnect.
        // The fun verbs: the Model tab's last row (alone there since 2026-10-01, the thinking and sampling rows under it before; General's until 2026-09-15, "Thinking use fun verbs" then), a toggle off by default, no reconnect; the member and the JSON key keep the old name.
        Assert.True(SettingsMenu.IsToggle(SettingsField.LlmUseFunVerbs));
        Assert.Equal("Fun verbs", SettingsMenu.FieldName(SettingsField.LlmUseFunVerbs));
        Assert.Equal(SettingsField.LlmUseFunVerbs, SettingsMenu.TabFields[(int)SettingsTab.Llm][^1]);
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.LlmUseFunVerbs, data, _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.LlmUseFunVerbs, new AppSettingsData { LlmUseFunVerbs = true }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmUseFunVerbs) || SettingsMenu.IsTtsField(SettingsField.LlmUseFunVerbs) || SettingsMenu.IsVoiceField(SettingsField.LlmUseFunVerbs));
        // Show thinking (2026-09-26): Interface › Show thinking under Interface › Show markdown on Interface › Replies since 2026-12-04 (the user's ask; the key LlmShowThinking kept);
        // under Model › Reasoning on Common from 2026-10-01 (the user's call; under the fun verbs before), a toggle on by default, no reconnect, the user's descriptions.
        Assert.True(SettingsMenu.IsToggle(SettingsField.LlmShowThinking));
        Assert.Equal("Show thinking", SettingsMenu.FieldName(SettingsField.LlmShowThinking));
        Assert.Equal(SettingsField.LlmShowThinking, SettingsMenu.TabFields[(int)SettingsTab.Interface][SettingsMenu.TabFields[(int)SettingsTab.Interface].ToList().IndexOf(SettingsField.TranscriptMarkdown) + 1]);
        Assert.DoesNotContain(SettingsField.LlmShowThinking, SettingsMenu.TabFields[(int)SettingsTab.Llm]);
        // Preserve thinking (2026-09-28): under show thinking (the Model tab's last row that day), a toggle off by default, no reconnect.
        Assert.True(SettingsMenu.IsToggle(SettingsField.LlmPreserveThinking));
        // Under Turns kept since 2026-12-30 (the user's idea), Local's Common tab until then; that tab, Sampling now, holds the sampling rows alone.
        var model = SettingsMenu.TabFields[(int)SettingsTab.Llm].ToList();
        Assert.Equal(model.IndexOf(SettingsField.LlmMaxTurns) + 1, model.IndexOf(SettingsField.LlmPreserveThinking));
        Assert.Equal(SettingsField.LlmSampling, SettingsMenu.TabFields[(int)SettingsTab.LocalSampling][0]);
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.LlmPreserveThinking, data, _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.LlmPreserveThinking, new AppSettingsData { LlmPreserveThinking = true }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmPreserveThinking));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.LlmShowThinking, data, _settings.ProfileDirectory));   // off by default since 2026-12-06
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.LlmShowThinking, new AppSettingsData { LlmShowThinking = true }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmShowThinking) || SettingsMenu.IsTtsField(SettingsField.LlmShowThinking) || SettingsMenu.IsVoiceField(SettingsField.LlmShowThinking));
        Assert.Equal("thinking shown in chat", SettingsMenu.ToggleDescribe(SettingsField.LlmShowThinking, true));
        Assert.Equal("thinking not shown in chat", SettingsMenu.ToggleDescribe(SettingsField.LlmShowThinking, false));
        Assert.Equal("every turn's thinking goes back to the server", SettingsMenu.ToggleDescribe(SettingsField.LlmPreserveThinking, true));
        Assert.Equal("only the current turn's thinking goes back to the server", SettingsMenu.ToggleDescribe(SettingsField.LlmPreserveThinking, false));
        // The Common tab opens on the URL, the Http tab on the saved servers (2026-12-11; on the scan setting from 2026-10-10 until it was retired, the scan above the URL, the Model tab's first row, until then); the reconnecting LLM fields keep their enum order among them.
        Assert.Equal(SettingsField.LlmOneLocalModel, SettingsMenu.TabFields[(int)SettingsTab.Llm][0]);   // One local model first since 2026-12-12 (the URL until then)
        Assert.Equal(SettingsField.LlmServers, SettingsMenu.TabFields[(int)SettingsTab.SelfHosted][0]);
        Assert.Equal([SettingsField.LlmServers], SettingsMenu.TabFields[(int)SettingsTab.SelfHosted].Where(SettingsMenu.IsLlmField));   // the Http tab's one reconnecting row
        // The reconnecting rows: the Model tab's seven (the Common tab's six with the Http tab's key after the model, in the enum's order, since 2026-10-10; in three runs since 2026-10-01, rows 2 to 8 before), then the Anthropic API's four (2026-09-27; /settings' Claude tab's four above its last since 2026-10-03, below its first since 2026-10-10, below /claude's four later that day), then the
        // Embedded tab's, then the Claude Code server's switch (2026-09-30: the Claude tab's last row; its first since 2026-10-10, its second, under the executable, later that day), then Embedded VRAM only (2026-10-01), then Docker servers enabled (2026-10-02), then the OpenAI tab's five (2026-10-03).
        Assert.Equal(Enum.GetValues<SettingsField>().Where(SettingsMenu.IsLlmField), SettingsMenu.TabFields[(int)SettingsTab.Llm].Where(SettingsMenu.IsLlmField).Take(2).Append(SettingsField.LlmServers).Concat(SettingsMenu.TabFields[(int)SettingsTab.Llm].Where(SettingsMenu.IsLlmField).Skip(2)).Concat(SettingsMenu.TabFields[(int)SettingsTab.Anthropic].Take(4)).Concat(SettingsMenu.TabFields[(int)SettingsTab.Embedded].Where(f => f is not (SettingsField.EmbeddedHfDownloadType or SettingsField.EmbeddedVramOnly or SettingsField.EmbeddedIdleUnloadMinutes or SettingsField.EmbeddedWarmup or SettingsField.EmbeddedKvCache or SettingsField.EmbeddedCpuLayers)).OrderBy(f => f)).Append(SettingsField.ClaudeCodeServer).Append(SettingsField.EmbeddedVramOnly).Append(SettingsField.DockerServers).Concat(SettingsMenu.TabFields[(int)SettingsTab.OpenAI]).Append(SettingsField.EmbeddedKvCache).Concat(SettingsMenu.TabFields[(int)SettingsTab.Gemini]).Concat(SettingsMenu.TabFields[(int)SettingsTab.OpenRouter]));   // Gemini's and OpenRouter's two each at the enum's end (2026-12-11)   // the KV cache last, a newcomer at the enum's end (2026-12-02)   // Docker servers enabled last (2026-10-02, the Docker tab's one reconnecting row); the Embedded Model tab's rows all reconnect (2026-09-29) but the filter type, display only (later that day), and the HF download type (2026-09-30)
        // The empty URL row says where a connect will look: the saved servers (2026-12-11; one word per scan setting until then).
        Assert.Equal("(not set; your saved servers)", SettingsMenu.BlankUrlLabel);
        Assert.Equal(SettingsMenu.BlankUrlLabel, SettingsMenu.FieldValue(SettingsField.LlmUrl, new AppSettingsData(), _settings.ProfileDirectory));   // a fresh profile
        Assert.Equal("endpoint (http://x/v1)", SettingsMenu.FieldValue(SettingsField.LlmUrl, new AppSettingsData { LlmUrl = "http://x/v1" }, _settings.ProfileDirectory));   // 2026-12-09, Item #6
        Assert.Equal("endpoint (http://x/v1)", SettingsMenu.FieldValue(SettingsField.LlmUrl, new AppSettingsData { LlmUrl = "http://X" }, _settings.ProfileDirectory));   // a URL typed before: its /v1, the host lowercased
        Assert.Equal("endpoint: gaming PC (http://x:1234/v1)", SettingsMenu.FieldValue(SettingsField.LlmUrl,
            new AppSettingsData { LlmUrl = "http://x:1234/v1", LlmServers = [new("http://x:1234/v1", "gaming PC")] }, _settings.ProfileDirectory));
        Assert.Equal(NeonSidekick.Claude.ClaudeCliEndpoint.BaseUrl.ToString(), SettingsMenu.FieldValue(SettingsField.LlmUrl,
            new AppSettingsData { LlmUrl = NeonSidekick.Claude.ClaudeCliEndpoint.BaseUrl.ToString() }, _settings.ProfileDirectory));   // Claude Code and the hosted APIs: raw, as before
        // The TTS tab (the user's order, 2026-09-16): the switch, the source, the server's URL, the voice preview (a toggle on by default, no reconnect: read at the next pick), then the voices, the mix and the speed.
        Assert.Equal(new[] { SettingsField.TtsOutput, SettingsField.TtsSource, SettingsField.TtsHttpUrl, SettingsField.TtsVoicePreview, SettingsField.TtsVoicePreset, SettingsField.TtsVoice, SettingsField.TtsVoice2, SettingsField.TtsVoiceMix, SettingsField.TtsSpeed }, SettingsMenu.TabFields[(int)SettingsTab.Voice].Take(9));   // the Voice tab's first nine since 2026-12-29
        Assert.Equal(Enum.GetValues<SettingsField>().Where(SettingsMenu.IsTtsField).Order(), SettingsMenu.TabFields[(int)SettingsTab.Voice].Where(SettingsMenu.IsTtsField).Order());
        // TTS source (2026-09-16): a picker over http / in-process, a reconnect like every other TTS row; the URL row reads "TTS URL" since.
        Assert.True(SettingsMenu.IsTtsField(SettingsField.TtsSource));
        Assert.True(SettingsMenu.RefusedMidTurn(SettingsField.TtsSource));
        Assert.False(SettingsMenu.IsToggle(SettingsField.TtsSource));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.TtsSource) || SettingsMenu.IsVoiceField(SettingsField.TtsSource));
        Assert.Equal("TTS source", SettingsMenu.FieldName(SettingsField.TtsSource));
        Assert.Equal("TTS URL", SettingsMenu.FieldName(SettingsField.TtsHttpUrl));
        // Empty by default since 2026-10-05 (the user's call, as ComfyUI › URL's): the row says so.
        Assert.Equal("", new AppSettingsData().TtsHttpUrl);
        Assert.Equal("(not set)", SettingsMenu.NoTtsUrlLabel);
        Assert.Equal(SettingsMenu.NoTtsUrlLabel, SettingsMenu.FieldValue(SettingsField.TtsHttpUrl, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("in-process", SettingsMenu.FieldValue(SettingsField.TtsSource, data, _settings.ProfileDirectory));   // the default since 2026-09-16 (http for the first hours)
        Assert.Equal("http", SettingsMenu.FieldValue(SettingsField.TtsSource, new AppSettingsData { TtsSource = "http" }, _settings.ProfileDirectory));
        Assert.Equal("http       [#9A8BB8]a Kokoro-FastAPI server at TTS URL[/]", SettingsMenu.TtsSourceLabel("http"));
        Assert.Equal("in-process [#9A8BB8]KokoroSharp in this process; kokoro.onnx (326 MB) downloads on first use[/]", SettingsMenu.TtsSourceLabel("in-process"));
        Assert.True(SettingsMenu.IsToggle(SettingsField.TtsVoicePreview));
        Assert.Equal("TTS voice preview", SettingsMenu.FieldName(SettingsField.TtsVoicePreview));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.TtsVoicePreview, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.TtsVoicePreview, new AppSettingsData { TtsVoicePreview = false }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.TtsVoicePreview) || SettingsMenu.IsTtsField(SettingsField.TtsVoicePreview) || SettingsMenu.IsVoiceField(SettingsField.TtsVoicePreview));
        var chunker = new SentenceChunker();
        Assert.Equal(PreviewSentences, new List<string>([.. chunker.Append(SettingsMenu.VoicePreviewText), chunker.Flush()]));
        // STT: the voice fields and the destination picker (2026-10-02) under the switch; in three runs since 2026-10-10 (the user's ask; the voice
        // fields in enum order until then): listening (the key and the Whisper model with it), the wake word (the Vosk model with it), the interruptions.
        Assert.Equal(
            [SettingsField.SttInput, SettingsField.SttDestination, SettingsField.SttPushToTalkKey, SettingsField.SttWhisperModel,
             SettingsField.SttWake, SettingsField.SttWakePhrase, SettingsField.SttVoskModel,
             SettingsField.SttInterrupt, SettingsField.SttInterruptEchoGuard, SettingsField.SttInterruptConfirmMs],
            SettingsMenu.TabFields[(int)SettingsTab.Voice].Skip(9));
        Assert.Equal(Enum.GetValues<SettingsField>().Where(SettingsMenu.IsVoiceField).Order(), SettingsMenu.TabFields[(int)SettingsTab.Voice].Where(SettingsMenu.IsVoiceField).Order());
        // STT destination (2026-10-02, the user's ask): a picker, chat by default, no reconnect and never refused mid-turn.
        Assert.False(SettingsMenu.IsVoiceField(SettingsField.SttDestination));
        Assert.False(SettingsMenu.IsToggle(SettingsField.SttDestination));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.SttDestination));
        Assert.Equal("STT destination", SettingsMenu.FieldName(SettingsField.SttDestination));
        Assert.Equal("chat", SettingsMenu.FieldValue(SettingsField.SttDestination, data, _settings.ProfileDirectory));
        Assert.Equal("draft", SettingsMenu.FieldValue(SettingsField.SttDestination, new AppSettingsData { SttDestination = "draft" }, _settings.ProfileDirectory));
        // The Ask tab (2026-09-15; /tools' first settings tab since 2026-09-19): the question tool's switch and its two caps, none a reconnect.
        Assert.Equal(["Interface", "Model", "Sessions", "WebUI", "Voice", "Layout", "Mentions", "Embedded", "Endpoints", "Docker", "Sampling", "Anthropic", "OpenAI", "Gemini", "OpenRouter", "Advisors", "Plans", "Botchat"], SettingsMenu.TabTitles);   // Gemini and OpenRouter since 2026-12-11;   // Botchat last, a root tab, since 2026-12-07 (the user's ask); LLM second and Embedded before Self-hosted since 2026-12-06 (the user's asks: Client, Local, Frontier, Agents); Web UI before Botchat and Toolbars a root tab last since 2026-11-29 (the user's asks); Toolbars after Web UI since 2026-11-21; Automation between Advisors and Voice since 2026-10-21 (the user's ask); Advisors before Voice later still on 2026-10-10 (the user's order); Chat (General until then), Sessions and Botchat first, under Client, since later on 2026-10-10 (the user's call); Common and Http for LLM since 2026-10-10 (the user's call); LLM second since 2026-10-04 (the user's order); Claude and OpenAI after Docker since 2026-10-03 (the user's place); the user's order since later on 2026-09-29 (Embedded second, Sessions after STT); Embedded LLM since 2026-09-29; Claude (API) before Botchat since later on 2026-09-27; Claude last since 2026-09-27; Botchat last from 2026-09-25;   // five since 2026-09-19
        // The Options tab of /skills (2026-09-19; the Skills tab of /settings from 2026-09-16 until then): the skills switch, the external-folder switch and the compact-mode picker, then (2026-09-17) the #-mention switch, the delete switch, then the auto-learn switch and the reflection rows; none a reconnect.
        Assert.Equal([SettingsField.GlobalSkills, SettingsField.ExternalSkills, SettingsField.ProjectSkills, SettingsField.ProjectFile, SettingsField.SkillCompactMode], SettingsMenu.SkillsTabFields[0]);   // Agent skills and Reflection › Auto-run to /tools › Core › Skills on 2026-11-30; the Options tab (Project skills after External skills since 2026-11-23); the reflection rows on their own tab since later on 2026-09-19
        Assert.Equal([SettingsField.ReflectionAutoLearn, SettingsField.ReflectionMinToolCalls, SettingsField.ReflectionCooldownMinutes, SettingsField.ReflectionCooldownMode, SettingsField.ReflectionYieldsToTurns, SettingsField.ReflectionWindow, SettingsField.ReflectionIncludesSessions, SettingsField.ReflectionProfile, SettingsField.ReflectionReasoning, SettingsField.ReflectionMaxRequests, SettingsField.ReflectionMode, SettingsField.ReflectionConfirmMode, SettingsField.ReflectionEditsSupportingFiles], SettingsMenu.SkillsTabFields[1]);   // Reflection › Profile under Where it runs since 2026-12-11   // regrouped 2026-11-28 (Item #13): when it runs, what it reads, effort, what it may change   // the confirm mode heads What it may change since 2026-10-12, Reflection › Writes above it since 2026-10-16   // the Reflection tab: the sessions switch under the window rows since 2026-10-10 (What it reads), the cooldown and its mode after
        // Reflection › Tool-call threshold (2026-09-17): the tab's last row and the enum's last member, typed 3–20; the error door stays one recovered error.
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionMinToolCalls));
        Assert.Equal("Tool-call threshold", SettingsMenu.FieldName(SettingsField.ReflectionMinToolCalls));   // "Reflection min tool calls" until 2026-11-28
        Assert.Equal("Writes", SettingsMenu.FieldName(SettingsField.ReflectionMode));   // "Reflection mode" until 2026-11-28
        Assert.Equal("4 tool calls", SettingsMenu.FieldValue(SettingsField.ReflectionMinToolCalls, data, _settings.ProfileDirectory));
        Assert.Equal("1 tool call", SettingsMenu.ToolCalls(1));
        Assert.Equal("4", SettingsMenu.EditableValue(SettingsField.ReflectionMinToolCalls, data));
        Assert.Equal("must be 3 to 20 tool calls", SettingsMenu.ReflectionMinToolCallsRangeError);
        // Reflection › Max requests (2026-09-17): the enum's last member, the tab's tenth row above the verbose switch, typed 1–20; the reflection's own cap.
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionMaxRequests));
        Assert.Equal("Max requests", SettingsMenu.FieldName(SettingsField.ReflectionMaxRequests));
        Assert.Equal("4 requests", SettingsMenu.FieldValue(SettingsField.ReflectionMaxRequests, data, _settings.ProfileDirectory));
        Assert.Equal("1 request", SettingsMenu.Requests(1));
        Assert.Equal("4", SettingsMenu.EditableValue(SettingsField.ReflectionMaxRequests, data));
        Assert.Equal("must be 1 to 20 requests", SettingsMenu.ReflectionMaxRequestsRangeError);
        // Reflection › Window (2026-09-17): the tab's last row and the enum's last member, typed 1–5 like the compact keep-recent count.
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionWindow));
        Assert.Equal("Window", SettingsMenu.FieldName(SettingsField.ReflectionWindow));
        Assert.Equal("3 turns", SettingsMenu.FieldValue(SettingsField.ReflectionWindow, data, _settings.ProfileDirectory));
        Assert.Equal("1 turn", SettingsMenu.FieldValue(SettingsField.ReflectionWindow, new AppSettingsData { ReflectionWindow = 1 }, _settings.ProfileDirectory));
        Assert.Equal("3", SettingsMenu.EditableValue(SettingsField.ReflectionWindow, data));
        Assert.Equal("must be 1 to 5 turns", SettingsMenu.ReflectionWindowRangeError);
        // Reflection › Auto-run + Reflection › Reasoning (2026-09-17): the tab's last two rows and the enum's last two members — a switch and a picker, no reconnect.
        Assert.True(SettingsMenu.IsToggle(SettingsField.ReflectionAutoLearn));
        Assert.False(SettingsMenu.IsToggle(SettingsField.ReflectionReasoning));
        Assert.Equal("Auto-run", SettingsMenu.FieldName(SettingsField.ReflectionAutoLearn));   // "Reflection (auto-learn)" until 2026-11-28
        Assert.Equal("Reasoning", SettingsMenu.FieldName(SettingsField.ReflectionReasoning));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ReflectionAutoLearn, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ReflectionAutoLearn, new AppSettingsData { ReflectionAutoLearn = false }, _settings.ProfileDirectory));
        Assert.Equal("profile", SettingsMenu.FieldValue(SettingsField.ReflectionReasoning, data, _settings.ProfileDirectory));   // the default since 2026-11-30
        Assert.Equal("high", SettingsMenu.FieldValue(SettingsField.ReflectionReasoning, new AppSettingsData { ReflectionReasoning = "high" }, _settings.ProfileDirectory));
        Assert.Equal("profile [#9A8BB8]the profile's LLM reasoning level, or Profile's when one is set[/]", SettingsMenu.ReflectionReasoningLabel("profile"));
        Assert.Equal("xhigh   [#9A8BB8]maximum thinking, slowest[/]", SettingsMenu.ReflectionReasoningLabel("xhigh"));
        Assert.Equal("automatic reflection enabled", SettingsMenu.ToggleDescribe(SettingsField.ReflectionAutoLearn, true));
        Assert.Equal("automatic reflection disabled", SettingsMenu.ToggleDescribe(SettingsField.ReflectionAutoLearn, false));
        Assert.Equal(1, (int)SettingsTab.Llm);   // Client's second since 2026-12-06 (the user's change of mind); after the Client group's seven from 2026-12-05 (TTS, STT and Layout; LLM, Common until then); its four again since 2026-11-29 (Toolbars a root tab, last); its five from 2026-11-21 (Toolbars); its four since 2026-10-14 (Web UI); its three since later on 2026-10-10; second since 2026-10-04 (the user's order); sixth from 2026-10-03 (Claude and OpenAI before it); fourth since 2026-10-02 (Docker before it); third since 2026-09-19 (Skills sat between from 2026-09-18 until then; the Options tab of /skills now)
        Assert.True(SettingsMenu.IsToggle(SettingsField.AgentSkills) && SettingsMenu.IsToggle(SettingsField.ExternalSkills));
        Assert.True(SettingsMenu.IsToggle(SettingsField.SkillHashMention));
        Assert.Equal("# skills", SettingsMenu.FieldName(SettingsField.SkillHashMention));
        Assert.False(SettingsMenu.IsToggle(SettingsField.SkillCompactMode));
        Assert.All(SettingsMenu.SkillsTabFields.SelectMany(t => t), f => Assert.False(SettingsMenu.IsLlmField(f) || SettingsMenu.IsTtsField(f) || SettingsMenu.IsVoiceField(f) || SettingsMenu.RefusedMidTurn(f)));
        Assert.Equal("Agent skills", SettingsMenu.FieldName(SettingsField.AgentSkills));
        Assert.Equal("External skills (.agents\\skills)", SettingsMenu.FieldName(SettingsField.ExternalSkills));
        Assert.Equal(SettingsMenu.ExternalSkillsName, SettingsMenu.FieldName(SettingsField.ExternalSkills));
        Assert.True(SettingsMenu.IsToggle(SettingsField.ProjectFile));   // 2026-10-01: the Project tab's toggle, an Options row now
        Assert.Equal("Project file", SettingsMenu.FieldName(SettingsField.ProjectFile));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ProjectFile, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ProjectFile, new AppSettingsData { ProjectFile = false }, _settings.ProfileDirectory));
        Assert.Equal("Skill compact mode", SettingsMenu.FieldName(SettingsField.SkillCompactMode));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.AgentSkills, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.AgentSkills, new AppSettingsData { AgentSkills = false }, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ExternalSkills, data, _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ExternalSkills, new AppSettingsData { ExternalSkills = true }, _settings.ProfileDirectory));
        Assert.Equal("protected", SettingsMenu.FieldValue(SettingsField.SkillCompactMode, data, _settings.ProfileDirectory));
        Assert.Equal("unprotected", SettingsMenu.FieldValue(SettingsField.SkillCompactMode, new AppSettingsData { SkillCompactMode = "unprotected" }, _settings.ProfileDirectory));
        Assert.Equal("protected   [#9A8BB8]loaded skills are kept through a prune, during a reply too[/]", SettingsMenu.SkillCompactModeLabel("protected"));
        Assert.Equal("unprotected [#9A8BB8]loaded skills prune like any tool result[/]", SettingsMenu.SkillCompactModeLabel("unprotected"));
        Assert.Equal([SettingsField.AskUser, SettingsField.AskRepeatGuard, SettingsField.AskMaxQuestions, SettingsField.AskMaxChoices], ToolsMenuTests.TabFields(ToolsText.AskTabTitle));   // the Ask tab: second after Options until later on 2026-09-21, between Shell and Git (native) since
        Assert.True(SettingsMenu.IsToggle(SettingsField.AskUser));
        Assert.False(SettingsMenu.IsToggle(SettingsField.AskMaxQuestions) || SettingsMenu.IsToggle(SettingsField.AskMaxChoices));
        Assert.All(ToolsMenuTests.TabFields(ToolsText.AskTabTitle), f => Assert.False(SettingsMenu.IsLlmField(f) || SettingsMenu.IsTtsField(f) || SettingsMenu.IsVoiceField(f) || SettingsMenu.RefusedMidTurn(f)));
        Assert.Equal("Ask user", SettingsMenu.FieldName(SettingsField.AskUser));
        Assert.Equal("Max questions", SettingsMenu.FieldName(SettingsField.AskMaxQuestions));
        Assert.Equal("Max choices per question", SettingsMenu.FieldName(SettingsField.AskMaxChoices));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.AskUser, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.AskUser, new AppSettingsData { AskUser = false }, _settings.ProfileDirectory));
        Assert.Equal("10 questions", SettingsMenu.FieldValue(SettingsField.AskMaxQuestions, data, _settings.ProfileDirectory));
        Assert.Equal("1 question", SettingsMenu.FieldValue(SettingsField.AskMaxQuestions, new AppSettingsData { AskMaxQuestions = 1 }, _settings.ProfileDirectory));
        Assert.Equal("10 choices", SettingsMenu.FieldValue(SettingsField.AskMaxChoices, data, _settings.ProfileDirectory));
        Assert.Equal("2 choices", SettingsMenu.FieldValue(SettingsField.AskMaxChoices, new AppSettingsData { AskMaxChoices = 2 }, _settings.ProfileDirectory));
        Assert.Equal("1 choice", SettingsMenu.Choices(1));
        Assert.Equal("10", SettingsMenu.EditableValue(SettingsField.AskMaxQuestions, data));
        Assert.Equal("10", SettingsMenu.EditableValue(SettingsField.AskMaxChoices, data));
        Assert.Equal("must be 1 to 10 questions", SettingsMenu.AskMaxQuestionsRangeError);
        Assert.Equal("must be 2 to 15 choices", SettingsMenu.AskMaxChoicesRangeError);
        Assert.Equal(Enum.GetValues<SettingsField>().Order(), SettingsMenu.TabFields.Concat(SettingsMenu.SkillsTabFields).Concat(SettingsMenu.ToolsTabFields).Concat(SettingsMenu.McpTabFields).Concat(SettingsMenu.CommandsTabFields).SelectMany(t => t).Order());   // the five panes together, every field once (/commands since 2026-11-29)
        Assert.Equal(28, SettingsMenu.TabLabelWidth(SettingsTab.Interface));   // "Show /exit in autocomplete", 26, since Working directory in header left for Layout (2026-12-05); "Working directory in header", 27 (2026-09-21; "Hide /exit autocomplete", 23, from 2026-09-18; "Show image thumbnails", 21, before)
        Assert.Equal(29, SettingsMenu.TabLabelWidth(SettingsTab.Layout));   // "Working directory in header" (2026-12-05, Chat's Layout rows; "Performance bar", 15, before)
        Assert.Equal(21, SettingsMenu.TabLabelWidth(SettingsTab.Mentions));   // "* ComfyUI workflows" (2026-12-28)
        Assert.Equal(22, SettingsMenu.TabLabelWidth(SettingsTab.Llm));       // "Compact show summary" since 2026-12-12 (the Model tab's rows lost "LLM "); "Model › Compact show summary" again since 2026-10-21 (the plan, Ralph and audit rows moved to Automation); "LLM code audit pass tool calls", 32 (2026-10-18); "LLM plan gap clean passes", 27 (2026-10-17; "Model › Compact show summary", 26, from 2026-10-10, the Http tab's rows gone; "LLM sampling from Hugging Face", 32, from 2026-09-28; "Model › Compact show summary", 24, from 2026-09-21; "Model › Request timeout (s)", 23, before)
        Assert.Equal(25, SettingsMenu.TabLabelWidth(SettingsTab.Plans));       // "Confirm focus by change" since 2026-12-12 (the rows lost their section's words); "Plans › Low keeps streak" (2026-11-17); "Plans › Pass tool calls" and "Plans › Max step passes" (2026-10-21, their rows without "LLM "); "LLM code audit pass tool calls", 32, off Common earlier that day
        Assert.Equal(13, SettingsMenu.TabLabelWidth(SettingsTab.LocalSampling));       // "Your values" and "Model cards" (2026-12-30); "Preserve thinking" and "Thinking estimate", 19, from 2026-12-18
        Assert.Equal(15, SettingsMenu.TabLabelWidth(SettingsTab.SelfHosted));       // "Saved servers" since 2026-12-18; "LLM reasoning estimate" from 2026-12-11 (the Hugging Face switch and the scan setting retired); "LLM sampling from Hugging Face", 32, from 2026-10-10
        Assert.Equal(26, SettingsMenu.TabLabelWidth(SettingsTab.Voice));       // "STT interrupt echo guard" (no unit in a name since 2026-12-20)
        Assert.Equal(28, SettingsMenu.TabLabelWidth(SettingsTab.BotChat));   // "Botchat stop extra servers" and "Botchat image mention mode" (2026-10-27, when "Botchat ComfyUI limited workflows", 35, became "Botchat limited workflows"; that one from later on 2026-10-04; "Botchat stop extra servers", 29, from later on 2026-09-29; "Botchat txt2img workflow" from 2026-09-27, "Botchat images enabled" before)
        Assert.Equal(26, SettingsMenu.LabelWidthOf(ToolsMenuTests.TabFields(ToolsText.WebTabTitle)));   // "Metasearch Brave API key" since 2026-12-12 (the rows lost "Web "); "Web › Metasearch Brave API key" (2026-11-07, the user's name); "Web › Browser botcheck window", 29 (2026-10-13); "Web › Browser network mode", 26, until then (the Web-prefixed labels, later still on 2026-09-19; "Web › Search max results", 24, before)
        Assert.Equal(SettingsMenu.FieldName(SettingsField.FileDeletesToRecycleBin).Length + 2, SettingsMenu.LabelWidthOf(ToolsMenuTests.TabFields(ToolsText.FileMenuTitle)));   // "Checkpoints per file (MB)" since 2026-10-28; "File deletes to Recycle bin" from later on 2026-10-15; "Max view image" (the File-prefixed labels, later still on 2026-09-19; "Stale line number guard", 25, that morning; "Always return line numbers", 28, from 2026-09-17 until it went; "Tree max length", 17, before)
        Assert.Equal(22, SettingsMenu.LabelWidthOf(ToolsMenuTests.TabFields(ToolsText.ShellTabTitle)));   // "Code default timeout" since 2026-12-24 (the read folders' row lost "read"); "Isolation read folders" since 2026-12-20; "Code default timeout (s)" since 2026-12-12 (the rows lost "Shell "); "Shell › Police forbidden" (2026-10-03; "Shell tool bridge max calls", 29, before) (the Shell tab, 2026-09-21; the row was "Shell code max tool calls", 27, until later that day)
        Assert.Equal(26, SettingsMenu.LabelWidthOf(ToolsMenuTests.TabFields(ToolsText.AskTabTitle)));   // "Max choices per question" since 2026-12-12; "Ask › Max choices per question"
        Assert.Equal(17, SettingsMenu.LabelWidthOf(ToolsMenuTests.TabFields(ToolsText.GitTabTitle)));   // "Log max commits" since 2026-12-12 (the rows lost "GitLib "); "Git › Log max commits" (2026-09-30; "Git native log max commits", 28, from later on 2026-09-21; "Git log max commits", 21, from 2026-09-20)
        Assert.Equal(34, SettingsMenu.LabelWidthOf(SettingsMenu.SkillsTabFields[0]));   // "External skills (.agents\\skills)"
        Assert.Equal(23, SettingsMenu.LabelWidthOf(SettingsMenu.SkillsTabFields[1]));   // "Edit supporting files" since 2026-12-12 (the prefix gone, the user's ask); "Reflection › Edit supporting files" alone since 2026-12-06 (the installed row gone); it and "Reflection edit installed skills" (2026-11-28); "Reflection edit installed skills", 35 (2026-10-12); "Reflection › Edit supporting files", 34 (2026-09-27; "Reflection › Cooldown (min)", 31, from later on 2026-09-19)
        Assert.Equal("TTS speed                 [#EFE6FF]1.2[/]", SettingsMenu.FieldLabel(SettingsField.TtsSpeed, data, _settings.ProfileDirectory, null, SettingsMenu.TabLabelWidth(SettingsTab.Voice)));   // 1.0 until 2026-09-18
        Assert.Equal(@"Profile                     [#EFE6FF]work[/][#9A8BB8] (D:\home\profiles\work)[/]", SettingsMenu.ProfileLabel("work", @"D:\home\profiles\work", SettingsMenu.TabLabelWidth(SettingsTab.Interface)));
        Assert.False(SettingsMenu.IsToggle(SettingsField.WorkingDirectory));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.WorkingDirectory));
        Assert.False(SettingsMenu.IsTtsField(SettingsField.WorkingDirectory));
        Assert.False(SettingsMenu.IsVoiceField(SettingsField.WorkingDirectory));
        Assert.Equal("Working directory (cwd)", SettingsMenu.FieldName(SettingsField.WorkingDirectory));   // "(cwd)" since 2026-09-21, the user's words
        Assert.Equal("(" + Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName) + ")", SettingsMenu.FieldValue(SettingsField.WorkingDirectory, data, _settings.ProfileDirectory));
        Assert.Equal("", SettingsMenu.EditableValue(SettingsField.WorkingDirectory, data));
        Assert.Equal(@"D:\x\[v]", SettingsMenu.FieldValue(SettingsField.WorkingDirectory, new AppSettingsData { WorkingDirectory = @"D:\x\[v]" }, _settings.ProfileDirectory));
        Assert.Equal("Working directory (cwd)           [#EFE6FF]D:\\x\\[[v]][/]", SettingsMenu.FieldLabel(SettingsField.WorkingDirectory, new AppSettingsData { WorkingDirectory = @"D:\x\[v]" }, _settings.ProfileDirectory, null));
        Assert.Equal(@"(D:\home\profiles\p\files)", SettingsMenu.DefaultWorkingDirectoryLabel(@"D:\home\profiles\p"));
        Assert.Equal("Could not create Q:\\nope (boom); keeping (profile folder).", SettingsMenu.WorkingDirectoryCreateError(@"Q:\nope", "boom", "(profile folder)"));
        Assert.False(SettingsMenu.IsToggle(SettingsField.MemoryMode));   // a picker since 2026-10-04
        Assert.False(SettingsMenu.IsLlmField(SettingsField.MemoryMode));
        Assert.False(SettingsMenu.IsTtsField(SettingsField.MemoryMode));
        Assert.False(SettingsMenu.IsVoiceField(SettingsField.MemoryMode));
        Assert.Equal("Memory mode", SettingsMenu.FieldName(SettingsField.MemoryMode));
        Assert.Equal("read-only", SettingsMenu.FieldValue(SettingsField.MemoryMode, data, _settings.ProfileDirectory));   // the default since 2026-11-20
        // Clear button (2026-12-05): a toggle on by default, no reconnect, beside Emoji picker.
        Assert.True(SettingsMenu.IsToggle(SettingsField.ClearButton));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.ClearButton) || SettingsMenu.IsTtsField(SettingsField.ClearButton) || SettingsMenu.IsVoiceField(SettingsField.ClearButton));
        Assert.Equal("Clear button", SettingsMenu.FieldName(SettingsField.ClearButton));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.ClearButton, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ClearButton, new AppSettingsData { ClearButton = false }, _settings.ProfileDirectory));
        // Input ghost (2026-12-14): a toggle on by default, no reconnect, right above Clear button.
        Assert.True(SettingsMenu.IsToggle(SettingsField.InputGhost));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.InputGhost) || SettingsMenu.IsTtsField(SettingsField.InputGhost) || SettingsMenu.IsVoiceField(SettingsField.InputGhost));
        Assert.Equal("Input ghost", SettingsMenu.FieldName(SettingsField.InputGhost));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.InputGhost, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.InputGhost, new AppSettingsData { InputGhost = false }, _settings.ProfileDirectory));
        Assert.True(SettingsMenu.IsToggle(SettingsField.SttInterrupt));
        Assert.True(SettingsMenu.IsVoiceField(SettingsField.SttInterrupt));
        Assert.False(SettingsMenu.IsTtsField(SettingsField.SttInterrupt));
        Assert.Equal("STT interrupt", SettingsMenu.FieldName(SettingsField.SttInterrupt));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.SttInterrupt, data, _settings.ProfileDirectory));
        Assert.True(SettingsMenu.IsVoiceField(SettingsField.SttInterruptEchoGuard));
        Assert.False(SettingsMenu.IsToggle(SettingsField.SttInterruptEchoGuard));
        Assert.False(SettingsMenu.IsTtsField(SettingsField.SttInterruptEchoGuard));
        Assert.Equal("STT interrupt echo guard", SettingsMenu.FieldName(SettingsField.SttInterruptEchoGuard));
        Assert.Equal("100 %", SettingsMenu.FieldValue(SettingsField.SttInterruptEchoGuard, data, _settings.ProfileDirectory));
        Assert.Equal("100", SettingsMenu.EditableValue(SettingsField.SttInterruptEchoGuard, data));
        Assert.Equal("100 %", SettingsMenu.Percent(100));
        Assert.True(SettingsMenu.IsVoiceField(SettingsField.SttInterruptConfirmMs));
        Assert.False(SettingsMenu.IsToggle(SettingsField.SttInterruptConfirmMs));
        Assert.Equal("STT interrupt hold", SettingsMenu.FieldName(SettingsField.SttInterruptConfirmMs));
        Assert.Equal("200 ms", SettingsMenu.FieldValue(SettingsField.SttInterruptConfirmMs, data, _settings.ProfileDirectory));
        Assert.Equal("200", SettingsMenu.EditableValue(SettingsField.SttInterruptConfirmMs, data));
        Assert.Equal("300 ms", SettingsMenu.Milliseconds(300));
        Assert.True(SettingsMenu.IsLlmField(SettingsField.LlmReasoning));
        Assert.False(SettingsMenu.IsToggle(SettingsField.LlmReasoning));
        Assert.Equal("Reasoning", SettingsMenu.FieldName(SettingsField.LlmReasoning));
        Assert.Equal("none", SettingsMenu.FieldValue(SettingsField.LlmReasoning, data, _settings.ProfileDirectory));
        Assert.Equal("xhigh   [#9A8BB8]maximum thinking, slowest[/]", SettingsMenu.ReasoningLabel("xhigh"));
        Assert.Equal("/reasoning takes none, low, medium, high or xhigh, or nothing to pick from a list.", SettingsMenu.ReasoningLevelError);
        Assert.True(SettingsMenu.IsTtsField(SettingsField.TtsVoice2));
        Assert.True(SettingsMenu.IsTtsField(SettingsField.TtsVoiceMix));
        Assert.False(SettingsMenu.IsToggle(SettingsField.TtsVoice2));
        Assert.False(SettingsMenu.IsToggle(SettingsField.TtsVoiceMix));
        Assert.Equal("TTS voice 2", SettingsMenu.FieldName(SettingsField.TtsVoice2));
        Assert.Equal("TTS voice mix", SettingsMenu.FieldName(SettingsField.TtsVoiceMix));
        Assert.Equal("am_eric", SettingsMenu.FieldValue(SettingsField.TtsVoice2, data, _settings.ProfileDirectory));   // the default since 2026-09-16
        Assert.Equal("am_eric", SettingsMenu.EditableValue(SettingsField.TtsVoice2, data));
        Assert.Equal("(none)", SettingsMenu.FieldValue(SettingsField.TtsVoice2, new AppSettingsData { TtsVoice2 = "" }, _settings.ProfileDirectory));
        Assert.Equal("", SettingsMenu.EditableValue(SettingsField.TtsVoice2, new AppSettingsData { TtsVoice2 = "" }));
        Assert.Equal("af_sky", SettingsMenu.FieldValue(SettingsField.TtsVoice2, new AppSettingsData { TtsVoice2 = "af_sky" }, _settings.ProfileDirectory));
        Assert.Equal("80 % / 20 %", SettingsMenu.FieldValue(SettingsField.TtsVoiceMix, data, _settings.ProfileDirectory));   // the default since 2026-09-16
        Assert.Equal("50 % / 50 %", SettingsMenu.FieldValue(SettingsField.TtsVoiceMix, new AppSettingsData { TtsVoiceMix = 50 }, _settings.ProfileDirectory));
        Assert.Equal("80", SettingsMenu.EditableValue(SettingsField.TtsVoiceMix, data));
        Assert.Equal("70 % / 30 %", SettingsMenu.Mix(70));
        Assert.Null(Record.Exception(() => new Markup(SettingsMenu.FieldLabel(SettingsField.LlmUrl, new AppSettingsData { LlmUrl = "http://x/[v1]" }, _settings.ProfileDirectory, null))));
    }

    /// <summary>
    /// The Unix twin of the OS-worded lines of <see cref="Labels_ArePinned"/> (2026-10-06, the macOS build): the code languages and
    /// shells as the macOS menu describes them, the auto browser by its Unix file name. The rest of that test is not OS-worded.
    /// </summary>
    [UnixFact]
    public void Labels_TheShellsLanguagesAndBrowser_AreTheMacs()
    {
        var data = new AppSettingsData();
        Assert.Equal("[[x]] python     [#9A8BB8]a .py through python3[/]", SettingsMenu.CodeLanguageLabel("python", enabled: true, installed: true));
        Assert.Equal("[[ ]] node       [#9A8BB8]a .js through node — not found[/]", SettingsMenu.CodeLanguageLabel("node", enabled: false, installed: false));
        Assert.Equal("bash       [#9A8BB8]bash from the PATH, else /bin/bash — not found[/]", SettingsMenu.ShellLabel("bash", installed: false));
        Assert.Equal("zsh        [#9A8BB8]the macOS shell[/]", SettingsMenu.ShellLabel("zsh", installed: true));
        Assert.Equal("(auto: Google Chrome)", SettingsMenu.FieldValue(SettingsField.WebBrowserPath, data, _settings.ProfileDirectory, "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"));
        Assert.Equal("/opt/tools/chrome", SettingsMenu.FieldValue(SettingsField.WebBrowserPath, new AppSettingsData { WebBrowserPath = "/opt/tools/chrome" }, _settings.ProfileDirectory, "/x/msedge"));
    }

    // ── Botchat non-TTS delay ───────────────────────────────────────────────

    /// <summary>The Botchat tab's last row (2026-09-26): typed seconds, 0 to 30, a value outside refused and the saved one kept; no reconnect.</summary>
    [Fact]
    public async Task OnThePane_BotChatNonTtsDelay_OnTheBotchatTab_SavedAndRangeChecked()
    {
        _console.Profile.Width = 240;   // the error line is longer than 100 cells
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.BotChat);
        Down(SettingsMenu.TabFields[(int)SettingsTab.BotChat].ToList().IndexOf(SettingsField.BotChatNonTtsDelaySeconds));   // the last row until Botchat skills enabled (2026-09-27, retired 2026-10-27)
        Push(Keys.Enter);                       // "5"
        Backspace(1);
        _console.Input.PushText("12");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // the cursor stays on the row just edited: "12"
        Backspace(2);
        _console.Input.PushText("31");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // still "12"
        Backspace(2);
        _console.Input.PushText("-1");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(12, _settings.Current.BotChatNonTtsDelaySeconds);
        Assert.Contains("Botchat reading pause: 12 seconds", Output);
        Assert.Contains(SettingsMenu.BotChatNonTtsDelayRangeError, Output);
        Assert.Contains("keeping 12", Output);
        pane.Dispose();
    }

    // ── Interrupt echo guard ────────────────────────────────────────────────

    [Fact]
    public async Task InterruptEchoMatch_IsRow20_SavedRangeCheckedAndAVoiceChange()
    {
        _console.Profile.Width = 240;   // the error line is longer than 100 cells
        Down(19);
        Push(Keys.Enter);                       // Interrupt echo guard "100"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("80");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // the cursor stays on the row just edited: "80"
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("49");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // still "80"
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("101");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(80, _settings.Current.SttInterruptEchoGuard);
        Assert.Contains("  · STT interrupt echo guard: 80 %", Output);
        Assert.Contains(SettingsMenu.SttInterruptEchoGuardRangeError, Output);
        Assert.Contains("keeping 80", Output);
    }

    [Fact]
    public async Task InterruptConfirm_IsRow21_SavedRangeCheckedAndAVoiceChange()
    {
        _console.Profile.Width = 240;
        Down(20);
        Push(Keys.Enter);                       // Interrupt confirm "200"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("400");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // the cursor stays on the row just edited: "400"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("2001");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Voice, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(400, _settings.Current.SttInterruptConfirmMs);
        Assert.Contains("  · STT interrupt hold: 400 ms", Output);
        Assert.Contains(SettingsMenu.SttInterruptConfirmRangeError, Output);
        Assert.Contains("keeping 400", Output);
    }

    // ── Interface › Show thumbnails (Image thumbnail size until 2026-12-05) ───────

    [Fact]
    public async Task TranscriptThumbnails_IsRow33_APicker_NoReconnect()
    {
        Down(32);
        Push(Keys.Enter);                           // Interface › Show thumbnails: the picker opens on small, off and tiny above it
        Push(Keys.Down, Keys.Enter);                // medium
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("medium", _settings.Current.TranscriptThumbnails);
        Assert.Contains(Breadcrumb("Interface › Show thumbnails"), Output);
        Assert.Contains("  · Show thumbnails: medium", Output);
        Assert.Equal(0, _synth.ListCalls);          // no server is consulted
    }

    [Fact]
    public async Task TranscriptThumbnails_OpensOnTheSavedSize_AndEscapeKeepsIt()
    {
        _settings.Update(d => d.TranscriptThumbnails = "large");
        Down(32);
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("large", _settings.Current.TranscriptThumbnails);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    /// <summary>A hand-edited "Large" opens the picker on large (a review finding, 2026-12-05: it opened on no row, so Enter took off).</summary>
    [Fact]
    public async Task TranscriptThumbnails_ASavedSizeInAnyCase_OpensOnItsRow()
    {
        _settings.Update(d => d.TranscriptThumbnails = "Large");
        Down(32);
        Push(Keys.Enter, Keys.Enter, Keys.Escape);

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Equal("large", _settings.Current.TranscriptThumbnails);
    }

    /// <summary>off, the picker's first row (2026-12-05, the user's call: the retired Show image thumbnails toggle's off), picks and saves.</summary>
    [Fact]
    public async Task TranscriptThumbnails_Off_IsTheFirstRow_AndSaves()
    {
        Down(32);
        Push(Keys.Enter, Keys.Up, Keys.Up, Keys.Enter, Keys.Escape);   // small → tiny → off

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("off", _settings.Current.TranscriptThumbnails);
        Assert.Contains("  · Show thumbnails: off", Output);
        Assert.Contains("no thumbnails", Output);
    }

    [Fact]
    public async Task TranscriptThumbnails_UpFromTheSavedSize_PicksTheOneAbove()
    {
        _settings.Update(d => d.TranscriptThumbnails = "large");
        Down(32);
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // large → medium

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("medium", _settings.Current.TranscriptThumbnails);
    }

    // ── Theme (2026-09-23) ──────────────────────────────────────────────────

    [Fact]
    public void Theme_Labels_ArePinned()
    {
        var data = new AppSettingsData();
        Assert.False(SettingsMenu.IsToggle(SettingsField.Theme));
        Assert.Equal("Theme", SettingsMenu.FieldName(SettingsField.Theme));
        Assert.Equal("cyberpunk", SettingsMenu.FieldValue(SettingsField.Theme, data, _settings.ProfileDirectory));   // the default since 2026-12-19
        Assert.Equal("noir", SettingsMenu.FieldValue(SettingsField.Theme, new AppSettingsData { Theme = "noir" }, _settings.ProfileDirectory));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.Theme) || SettingsMenu.IsTtsField(SettingsField.Theme) || SettingsMenu.IsVoiceField(SettingsField.Theme) || SettingsMenu.IsMcpField(SettingsField.Theme));
        Assert.True(SettingsMenu.RefusedMidTurn(SettingsField.Theme));   // a change starts the screen over
        // The column is the longest built-in's name and a space (ten at least); sixty built-ins since 2026-10-05.
        int width = Math.Max(10, ThemeName.Names.Max(n => n.Length) + 1);
        Assert.Equal("synthwave".PadRight(width) + "[#9A8BB8]neon sunset[/]", SettingsMenu.ThemeLabel("synthwave"));
        Assert.Equal("noir".PadRight(width) + "[#9A8BB8]grayscale[/]", SettingsMenu.ThemeLabel("noir"));
        Assert.StartsWith("No theme named \"matrix\". /theme takes abyssal, akira, ", SettingsMenu.ThemeNameError("matrix"));
        Assert.EndsWith($" or {ThemeName.Names[^1]}, or nothing to pick from a list.", SettingsMenu.ThemeNameError("matrix"));
        Assert.Equal("No theme named \"matrix\". /theme takes noir, nostromo or synthwave, or nothing to pick from a list.", SettingsMenu.ThemeNameError("matrix", ["noir", "nostromo", "synthwave"]));
        Assert.Equal("Theme: noir (already in force)", SettingsMenu.ThemeAlreadyNotice("noir"));
        // A user theme's longer name widens the column (2026-10-01).
        var mine = ShippedThemes.Synthwave with { Name = "a-much-longer-name", Description = "mine", SourcePath = "x.json" };
        IReadOnlyList<ThemePalette> themes = [.. ShippedThemes.All, mine];
        Assert.Equal("noir" + new string(' ', 15) + "[#9A8BB8]grayscale[/]", SettingsMenu.ThemeLabel("noir", themes));
        Assert.Equal("a-much-longer-name [#9A8BB8]mine[/]", SettingsMenu.ThemeLabel("a-much-longer-name", themes));
        Assert.Equal("Theme: netrunner", SettingsMenu.SavedNotice(SettingsField.Theme, new AppSettingsData { Theme = "netrunner" }, _settings.ProfileDirectory));
    }

    [Fact]
    public async Task Theme_IsTheLastRow_APicker_PutInForceAtOnce_AndTheScreenHearsIt()
    {
        using var scope = new ThemeScope();
        Down(Array.IndexOf(Enum.GetValues<SettingsField>(), SettingsField.Theme));   // the last row until the ComfyUI rows came after it (2026-09-24)
        Push(Keys.Enter);                           // Theme: the picker opens on the default, cyberpunk (2026-12-19)
        Push(Keys.Down, Keys.Enter);                // the theme after it A to Z (2026-10-03)
        Push(Keys.Escape);
        string next = ThemeName.Names[Array.IndexOf(ThemeName.Names, ThemeName.Default) + 1];

        Assert.Equal(SettingsChanges.Theme, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(next, _settings.Current.Theme);
        Assert.Same(ThemeLibrary.Get(next), Theme.Current);
        Assert.Contains(Breadcrumb("Theme"), Output);
        Assert.Contains("  · Theme: " + next, Output);
        Assert.Equal(0, _synth.ListCalls);          // no server is consulted
    }

    /// <summary>An unknown saved theme opens the picker on the default's row, not the first (abyssal since the list is A to Z, 2026-10-03).</summary>
    [Fact]
    public async Task Theme_AnUnknownSavedName_OpensThePickerOnTheDefault()
    {
        using var scope = new ThemeScope();
        _settings.Update(d => d.Theme = "matrix");
        Down(Array.IndexOf(Enum.GetValues<SettingsField>(), SettingsField.Theme));
        Push(Keys.Enter);                           // Theme: the picker
        Push(Keys.Enter);                           // the row under the cursor
        Push(Keys.Escape);

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Equal(ThemeName.Default, _settings.Current.Theme);
    }

    [Fact]
    public async Task Theme_PickedAndPickedBack_IsNoChangeForTheScreen()
    {
        using var scope = new ThemeScope();
        _settings.Update(d => d.Theme = "synthwave");   // the theme in force, as the screen would have put it
        Down(Array.IndexOf(Enum.GetValues<SettingsField>(), SettingsField.Theme));   // the last row until the ComfyUI rows came after it (2026-09-24)
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Enter);   // two themes past synthwave
        Push(Keys.Enter, Keys.Up, Keys.Up, Keys.Enter);       // synthwave again
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("synthwave", _settings.Current.Theme);
        Assert.Same(ShippedThemes.Synthwave, Theme.Current);
    }

    [Fact]
    public async Task Theme_EscapeKeepsIt()
    {
        using var scope = new ThemeScope();
        Down(Array.IndexOf(Enum.GetValues<SettingsField>(), SettingsField.Theme));   // the last row until the ComfyUI rows came after it (2026-09-24)
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(ThemeName.Default, _settings.Current.Theme);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    // ── Tree max length / Tree show sizes ───────────────────────────────────

    [Fact]
    public async Task TreeMaxLength_IsRow34_Typed_NoReconnect_AndOutOfRangeIsRefused()
    {
        _console.Profile.Width = 240;
        Down(33);
        Push(Keys.Enter);                       // Tree max length shows "500"
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("0");
        Push(Keys.Enter);                       // refused, the row stays open with "500"
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("10001");
        Push(Keys.Enter);                       // refused again
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("250");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(250, _settings.Current.FileTreeMaxLength);
        Assert.Contains(SettingsMenu.TreeMaxLengthRangeError, Output);
        Assert.Contains("keeping 500", Output);
        Assert.Contains("  · Tree max entries: 250 entries", Output);
        Assert.Equal(0, _synth.ListCalls);          // no server is consulted
    }

    [Fact]
    public async Task Toggle_TreeShowSizes_IsRow35_PersistsAndNeedsNoReconnect()
    {
        Assert.True(_settings.Current.FileTreeShowSizes);
        Down(34);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.FileTreeShowSizes);
        Assert.Contains("  · Tree show sizes: off", Output);
    }

    // ── LLM use fun verbs ───────────────────────────────────────────────────

    [Fact]
    public async Task Toggle_ThinkingFunVerbs_IsRow36_PersistsAndNeedsNoReconnect()
    {
        Assert.False(_settings.Current.LlmUseFunVerbs);
        Down(35);
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked          // one row from the end

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.True(_settings.Current.LlmUseFunVerbs);
        Assert.Contains("  · 🖥️ Fun verbs: on", Output);
    }

    // ── One local model (2026-11-10) ─────────────────────────────────────────

    [Fact]
    public async Task OnThePane_LlmOneLocalModel_IsTheModelTabsFirstRow_PersistsAndNeedsNoReconnect()
    {
        Assert.True(_settings.Current.LlmOneLocalModel);
        Assert.Equal(SettingsField.LlmOneLocalModel, SettingsMenu.TabFields[(int)SettingsTab.Llm][0]);   // first since 2026-12-12 (the user's ask); under the reasoning from 2026-12-04
        Assert.True(SettingsMenu.IsToggle(SettingsField.LlmOneLocalModel));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.LlmOneLocalModel));   // read at each connect or load
        Assert.Equal("One local model", SettingsMenu.FieldName(SettingsField.LlmOneLocalModel));
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Llm);                  // the tab opens on it: first since 2026-12-12 (under Server, Model ID and Reasoning from 2026-12-04)
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker: on under the cursor, off picked

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.LlmOneLocalModel);
        pane.Dispose();
    }

    // ── Model › Offer tools ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Toggle_LlmTools_IsRow31_PersistsAndNeedsNoReconnect_ButClearsTheConversation()
    {
        Assert.True(_settings.Current.LlmOfferTools);
        Down(30);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked          // the row above Model › Max tool iterations

        Assert.Equal(SettingsChanges.Conversation, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.LlmOfferTools);
        Assert.Contains("  · 🖥️ Offer tools: off", Output);
    }

    [Fact]
    public async Task Toggle_LlmTools_BackOn_ClearsTheConversationToo()
    {
        _settings.Update(d => d.LlmOfferTools = false);
        Down(30);
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.Conversation, await _menu.ShowAsync(CancellationToken.None));

        Assert.True(_settings.Current.LlmOfferTools);
        Assert.Contains("  · 🖥️ Offer tools: on", Output);
    }

    // ── TTS source (flat row 51, under TTS output on the TTS tab) ───────────

    [Fact]
    public async Task TtsSource_IsRow49_APicker_AndReconnectsSpeech()
    {
        Down(48);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // TTS source: the picker opens on the fixture's http (the first row)
        Push(Keys.Down, Keys.Enter);                // in-process
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("in-process", _settings.Current.TtsSource);
        Assert.Contains(Breadcrumb("TTS source"), Output);
        Assert.Contains("  · TTS source: in-process", Output);
        Assert.Contains("kokoro.onnx (326 MB) downloads on first use", Output);
        Assert.Equal(0, _synth.ListCalls);          // the menu itself connects nothing; the screen reconnects after it closes
        Assert.Equal(0, _synth.PrepareCalls);
    }

    [Fact]
    public async Task MentionFolderMode_IsAPicker_Row54()
    {
        Down(50);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // @-mention folder mode: the picker opens on the default (folder-remain, the second row, since 2026-09-19)
        Push(Keys.Up, Keys.Enter);                  // folder-apply
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("apply", _settings.Current.FileMentionFolderMode);
        Assert.Contains(Breadcrumb("Mentions › @ folder pick"), Output);
        Assert.Contains("  · @ folder pick: apply", Output);
        Assert.Contains("insert @folder/ and close the list", Output);
    }

    [Fact]
    public async Task MentionFolderMode_OpensOnTheSavedMode_AndEscapeKeepsIt()
    {
        _settings.Update(d => d.FileMentionFolderMode = "apply");
        Down(50);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("apply", _settings.Current.FileMentionFolderMode);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task MentionFolderMode_MidTurn_IsAllowed()
    {
        Down(50);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None, midTurn: true));
        Assert.Equal("apply", _settings.Current.FileMentionFolderMode);
    }

    [Fact]
    public async Task TtsSource_OpensOnTheSavedSource_AndEscapeKeepsIt()
    {
        _settings.Update(d => d.TtsSource = "in-process");
        Down(48);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("in-process", _settings.Current.TtsSource);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task TtsSource_UpFromInProcess_PicksHttp()
    {
        _settings.Update(d => d.TtsSource = "in-process");   // the compiled default; the fixture saved http
        Down(48);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // in-process → http

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("http", _settings.Current.TtsSource);
        Assert.Contains("  · TTS source: http", Output);
    }

    /// <summary>
    /// A reply asked live (2026-10-12, the user's ask: <see cref="ReplyRun"/>): one that has ended by the pick refuses nothing, so the row the
    /// running reply held back saves and its change comes back for the screen to carry out.
    /// </summary>
    [Fact]
    public async Task TtsSource_UnderAReplyThatHasEnded_IsAllowed_AndItsChangeComesBack()
    {
        using var reply = new CancellationTokenSource();
        reply.Cancel();
        _settings.Update(d => d.TtsSource = "in-process");
        Down(48);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None, new ReplyRun(reply.Token)));
        Assert.Equal("http", _settings.Current.TtsSource);
        Assert.DoesNotContain(SettingsMenu.NotWhileReplyRunsNotice, Output);
        Assert.False(ReplyRun.Idle.Running);
        Assert.True(ReplyRun.Held.Running);
        Assert.False(ReplyRun.Held.Ended.IsCancellationRequested);   // never fires
        Assert.Equal(default, ReplyRun.Idle.Stale);
        Assert.Equal("(the reply ended: every row is open now)", SettingsMenu.ReplyEndedNotice);
    }

    [Fact]
    public async Task TtsSource_MidTurn_IsRefused()
    {
        Down(49);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None, midTurn: true));
        Assert.Equal("http", _settings.Current.TtsSource);
        Assert.Contains(SettingsMenu.NotWhileReplyRunsNotice, Output);
    }

    [Fact]
    public async Task VoicePicker_UnderInProcess_ListsThroughTheSourcesSynthesizer_WithoutAConnect()
    {
        // Saved in-process while the session is connected over http: the picker asks a throwaway
        // synthesizer for that source (the fake, listing its three voices) and never prepares one.
        await ConnectSpeechAsync();
        _settings.Update(d => d.TtsSource = "in-process");
        Down(11);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // TTS voice → af_bella

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("af_bella", _settings.Current.TtsVoice);
        Assert.Equal(1, _synth.PrepareCalls);       // the fixture's connect alone
        Assert.True(_synth.ListCalls >= 1);
        Assert.Empty(_synth.Spoken);                // no preview: the connected source is not the saved one
    }

    // ── LLM tool compact type (flat row 31, under Model › Auto compact (%) on the Model tab) ──

    [Fact]
    public async Task ToolCompactType_IsRow30_APicker_NoReconnect()
    {
        Down(29);
        Push(Keys.Enter);                           // Model › Compact mid-turn: the picker opens on compact (the first row, the default since 2026-09-28)
        Push(Keys.Down, Keys.Down, Keys.Enter);     // prune, then stop
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("stop", _settings.Current.LlmToolCompactType);
        Assert.Contains(Breadcrumb("Model › Compact mid-turn"), Output);
        Assert.Contains("  · 🖥️ Compact mid-turn: stop", Output);
        Assert.Contains("end the turn with a notice; /compact or /clear first", Output);
        Assert.Contains("no check; the server's own limit answers", Output);
        Assert.Contains("prune, summarize, then cut the newest results to fit", Output);
    }

    [Fact]
    public async Task ToolCompactType_OpensOnTheSavedType_AndEscapeKeepsIt()
    {
        _settings.Update(d => d.LlmToolCompactType = "off");
        Down(28);
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("off", _settings.Current.LlmToolCompactType);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task ToolCompactType_UpFromNothing_PicksStop()
    {
        _settings.Update(d => d.LlmToolCompactType = "off");
        Down(29);
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // nothing → stop

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("stop", _settings.Current.LlmToolCompactType);
    }

    // ── The web rows (flat rows 40–45; on the General tab under Memory) ─────

    [Fact]
    public async Task Toggle_WebTools_IsRow37_PersistsAndNeedsNoReconnect()
    {
        Assert.True(_settings.Current.WebTools);
        Down(36);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.WebTools);
        Assert.Contains("  · Web tools: off", Output);
    }

    [Fact]
    public async Task WebBrowserMode_IsRow38_APicker_NoReconnect()
    {
        Down(37);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // the picker opens on default (the first row)
        Push(Keys.Down, Keys.Down, Keys.Enter);     // chromium
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("browser", _settings.Current.WebBrowserMode);
        Assert.Contains(Breadcrumb("Web › Browser mode"), Output);
        Assert.Contains("  · Browser mode: browser", Output);
        Assert.Contains("the HTTP client, then a headless browser when a page is blocked or empty", Output);
        Assert.Contains("a headless Edge, Chrome or Brave for every page", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task WebBrowserMode_OpensOnTheSavedMode_AndEscapeKeepsIt()
    {
        _settings.Update(d => d.WebBrowserMode = "http");
        Down(37);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("http", _settings.Current.WebBrowserMode);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [WindowsFact]
    public async Task WebBrowserPath_IsRow39_Typed_AMissingFileIsRefused_AndEmptyMeansAuto()
    {
        _console.Profile.Width = 240;
        string exe = Path.Combine(_dir, "chrome.exe");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(exe, "");
        Down(38);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // Browser path: empty
        _console.Input.PushText(Path.Combine(_dir, "nope.exe"));
        Push(Keys.Enter);                           // refused, the row stays open
        Push(Keys.Enter);
        _console.Input.PushText(exe);
        Push(Keys.Enter);                           // saved
        Push(Keys.Enter);
        Backspace(exe.Length);
        Push(Keys.Enter, Keys.Escape);              // cleared: auto again

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("", _settings.Current.WebBrowserPath);
        Assert.Contains("Browser path " + SettingsMenu.BrowserPathError + "; keeping (auto: msedge.exe).", Output);
        Assert.Contains("  · Browser path: " + exe, Output);
        Assert.Contains("  · Browser path: (auto: msedge.exe)", Output);
    }

    /// <summary>The Unix twin of <see cref="WebBrowserPath_IsRow41_Typed_AMissingFileIsRefused_AndEmptyMeansAuto"/> (2026-10-06, the macOS build): a Unix executable, and the auto label of the fixture's Windows path read as one name.</summary>
    [UnixFact]
    public async Task WebBrowserPath_IsRow39_Typed_AMissingFileIsRefused_AndEmptyMeansAuto_Unix()
    {
        _console.Profile.Width = 240;
        string exe = Path.Combine(_dir, "chrome");
        string auto = SettingsMenu.AutoBrowserLabel(FakeBrowserPath);   // the fixture's locator; a Windows path reads as one name off Windows
        Directory.CreateDirectory(_dir);
        File.WriteAllText(exe, "");
        Down(38);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // Browser path: empty
        _console.Input.PushText(Path.Combine(_dir, "nope"));
        Push(Keys.Enter);                           // refused, the row stays open
        Push(Keys.Enter);
        _console.Input.PushText(exe);
        Push(Keys.Enter);                           // saved
        Push(Keys.Enter);
        Backspace(exe.Length);
        Push(Keys.Enter, Keys.Escape);              // cleared: auto again

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("", _settings.Current.WebBrowserPath);
        Assert.Contains("Browser path " + SettingsMenu.BrowserPathError + "; keeping " + auto + ".", Output);
        Assert.Contains("  · Browser path: " + exe, Output);
        Assert.Contains("  · Browser path: " + auto, Output);
    }

    [Fact]
    public async Task WebBrowserNetworkMode_IsRow40_APicker_InternetByDefault_PersistsAndNeedsNoReconnect()
    {
        // The on/off Browser allow LAN until 2026-09-18, this slot kept.
        Assert.Equal("internet", _settings.Current.WebBrowserNetworkMode);
        Down(39);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // the picker opens on internet (the first row)
        Push(Keys.Down, Keys.Enter);                // lan
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("lan", _settings.Current.WebBrowserNetworkMode);
        Assert.Contains(Breadcrumb("Web › Browser network mode"), Output);
        Assert.Contains("  · Browser network mode: lan", Output);
        Assert.Contains("public addresses alone; this machine and the local network refused", Output);
        Assert.Contains("this machine and the local network alone; the internet refused", Output);
        Assert.Contains("every address", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task WebBrowserNetworkMode_OpensOnTheSavedMode_AndEscapeKeepsIt()
    {
        _settings.Update(d => d.WebBrowserNetworkMode = "both");
        Down(39);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("both", _settings.Current.WebBrowserNetworkMode);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task SearxngUrl_IsRow41_Typed_NotAUrlIsRefused_AndEmptyMeansDuckDuckGo()
    {
        _console.Profile.Width = 240;
        Down(40);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // SearXNG URL: empty
        _console.Input.PushText("localhost:8080");
        Push(Keys.Enter);                           // refused (no scheme)
        Push(Keys.Enter);
        _console.Input.PushText("http://localhost:8080");
        Push(Keys.Enter);                           // saved
        Push(Keys.Enter);
        Backspace(21);
        Push(Keys.Enter, Keys.Escape);              // cleared

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("", _settings.Current.WebSearxngUrl);
        Assert.Contains("SearXNG URL " + SettingsMenu.SearxngUrlError + "; keeping (not set).", Output);
        Assert.Contains("  · SearXNG URL: http://localhost:8080", Output);
        Assert.Contains("  · SearXNG URL: (not set)", Output);
    }

    [Fact]
    public async Task WebSearchResults_IsRow42_Typed_NoReconnect_AndOutOfRangeIsRefused()
    {
        Down(41);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // Web › Search max results shows "20" (two Backspaces clear it)
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("0");
        Push(Keys.Enter);                           // refused
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("21");
        Push(Keys.Enter);                           // refused again
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("5");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(5, _settings.Current.WebSearchMaxResults);
        Assert.Contains(SettingsMenu.WebSearchMaxResultsRangeError, Output);
        Assert.Contains("keeping 20", Output);
        Assert.Contains("  · Search max results: 5 results", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    // ── Reasoning ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Reasoning_IsRow5_APickerAndAnLlmChange()
    {
        _overrides[SettingsField.LlmReasoning] = EnvironmentOverrides.LlmReasoningVariable;
        Down(5);
        Push(Keys.Enter);                           // Model › Reasoning (after LLM servers): the picker opens on none
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // high
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("high", _settings.Current.LlmReasoning);
        Assert.Contains(Breadcrumb("Model › Reasoning"), Output);
        Assert.Contains("  · 🖥️ Reasoning: high", Output);
        Assert.Contains("  ! " + SettingsMenu.OverrideNotice(EnvironmentOverrides.LlmReasoningVariable), Output);
        Assert.Equal(0, _synth.ListCalls);          // no server is consulted
    }

    [Fact]
    public async Task Reasoning_OpensOnTheSavedLevel_AndEscapeKeepsIt()
    {
        _settings.Update(d => d.LlmReasoning = "medium");
        Down(5);
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("medium", _settings.Current.LlmReasoning);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task Reasoning_UpFromTheSavedLevel_PicksTheOneAbove()
    {
        _settings.Update(d => d.LlmReasoning = "medium");
        Down(5);
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // medium → low

        Assert.Equal(SettingsChanges.Llm, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("low", _settings.Current.LlmReasoning);
    }

    // ── TTS voice ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Voice_PicksFromTheServerList()
    {
        Down(11);
        Push(Keys.Enter);               // TTS voice: the picker opens on af_heart
        Push(Keys.Down, Keys.Enter);    // af_bella
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("af_bella", _settings.Current.TtsVoice);
        Assert.Contains(Breadcrumb("TTS voice"), Output);
        Assert.Contains("  · TTS voice: af_bella", Output);
        Assert.Equal(1, _synth.ListCalls);
    }

    [Fact]
    public async Task Voice_Escape_KeepsTheVoice()
    {
        Down(11);
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("af_heart", _settings.Current.TtsVoice);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task Voice_UnlistedSavedVoice_IsOfferedFirst()
    {
        _settings.Update(d => d.TtsVoice = "zz_custom");
        Down(11);
        Push(Keys.Enter, Keys.Enter, Keys.Escape);   // the first row is the saved voice, inserted because the server did not list it

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal("zz_custom", _settings.Current.TtsVoice);
    }

    [Fact]
    public async Task Voice_NoServer_FallsBackToTyping()
    {
        _synth.Exists = false;
        Down(11);
        Push(Keys.Enter);                       // TTS voice: no list, so the text edit shows "af_heart"
        for (int i = 0; i < 8; i++)
        {
            Push(Keys.Backspace);
        }

        _console.Input.PushText("bf_emma");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("bf_emma", _settings.Current.TtsVoice);
        Assert.Contains("did not list voices", Output);
        Assert.DoesNotContain(Breadcrumb("TTS voice"), Output);
    }

    // ── TTS voice 2 and the mix ─────────────────────────────────────────────

    [Fact]
    public async Task Voice2_IsRow11_PicksFromTheServerList_AfterANoneRow()
    {
        _settings.Update(d => d.TtsVoice2 = "");   // no second voice saved (the default is am_eric since 2026-09-16), so the picker opens on (none)
        Down(12);
        Push(Keys.Enter);                       // TTS voice 2: the picker opens on "(none)", the first row
        Push(Keys.Down, Keys.Down, Keys.Enter); // af_heart, af_bella
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("af_bella", _settings.Current.TtsVoice2);
        Assert.Contains(Breadcrumb("TTS voice 2"), Output);
        Assert.Contains("  · TTS voice 2: af_bella", Output);
        Assert.Equal(1, _synth.ListCalls);
    }

    [Fact]
    public async Task Voice2_PickingNone_ClearsIt()
    {
        _settings.Update(d => d.TtsVoice2 = "af_bella");
        Down(12);
        Push(Keys.Enter);                       // the picker opens on the saved af_bella
        Push(Keys.Up, Keys.Up, Keys.Enter);     // af_heart, (none)
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("", _settings.Current.TtsVoice2);
        Assert.Contains("  · TTS voice 2: (none)", Output);
    }

    [Fact]
    public async Task Voice2_NoServer_TypedEmptyClears_AndATypedNameIsSaved()
    {
        _synth.Exists = false;
        _settings.Update(d => d.TtsVoice2 = "af_sky");
        Down(12);
        Push(Keys.Enter);                       // TTS voice 2: no list, so the text edit shows "af_sky"
        for (int i = 0; i < 6; i++)
        {
            Push(Keys.Backspace);
        }

        Push(Keys.Enter);                       // empty = none
        Push(Keys.Enter);                       // the cursor stays on the row: edit again, now empty
        _console.Input.PushText("bf_emma");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("bf_emma", _settings.Current.TtsVoice2);
        Assert.Contains("  · TTS voice 2: (none)", Output);
        Assert.Contains("  · TTS voice 2: bf_emma", Output);
        Assert.DoesNotContain(Breadcrumb("TTS voice 2"), Output);
    }

    [Fact]
    public async Task VoiceMix_IsRow12_SavedRangeCheckedAndATtsChange()
    {
        Down(13);
        Push(Keys.Enter);                       // TTS voice mix (%) "50"
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("70");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // the cursor stays on the row just edited: "70"
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("101");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // still "70"
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("abc");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(70, _settings.Current.TtsVoiceMix);
        Assert.Contains("  · TTS voice mix: 70 % / 30 %", Output);
        Assert.Contains(SettingsMenu.TtsVoiceMixRangeError, Output);
        Assert.Contains("keeping 70", Output);
        Assert.Equal(0, _synth.ListCalls);      // a typed number consults no server
    }

    // ── /model ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Model_PicksTheSecondListedId()
    {
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("first", "second"));
        using var session = Session();
        await session.ConnectAsync(PreFlipDefaults.Data(), CancellationToken.None);   // the local scan finds the stub
        Push(Keys.Down, Keys.Enter);

        Assert.True(await _menu.PickModelAsync(session, "", CancellationToken.None));

        Assert.Equal("second", _settings.Current.LlmModel);
        Assert.Contains("  · 🖥️ Model ID: second", Output);
        Assert.Contains(SettingsMenu.ModelTitle, Output);
    }

    [Fact]
    public async Task Model_ListAlwaysContainsTheCurrentId()
    {
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("a", "b"));
        using var session = Session();
        await session.ConnectAsync(new AppSettingsData { LlmModel = "pinned", LlmServers = LocalServers.All }, CancellationToken.None);
        Push(Keys.Enter);   // the cursor opens on the current id, added in its A-to-Z place because the server did not list it

        Assert.True(await _menu.PickModelAsync(session, "", CancellationToken.None));
        Assert.Equal("pinned", _settings.Current.LlmModel);
    }

    [Fact]
    public async Task Model_Escape_KeepsTheCurrentModel()
    {
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("a", "b"));
        using var session = Session();
        await session.ConnectAsync(PreFlipDefaults.Data(), CancellationToken.None);   // the local scan finds the stub
        Push(Keys.Escape);

        Assert.False(await _menu.PickModelAsync(session, "", CancellationToken.None));
        Assert.Equal("", _settings.Current.LlmModel);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Fact]
    public async Task Model_ServerWantsAKey_OffersOnlyTheCurrentId()
    {
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.Unauthorized, "{}");
        using var session = Session();
        await session.ConnectAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:1234" }, CancellationToken.None);
        Push(Keys.Enter);   // the list is never empty: the fallback id in use is its one row

        Assert.True(await _menu.PickModelAsync(session, "", CancellationToken.None));
        Assert.Equal(LlmEndpoint.FallbackModelId, _settings.Current.LlmModel);
    }

    [Fact]
    public async Task Model_WithArgument_SetsDirectly_NoMenu()
    {
        using var session = Session();
        Assert.True(await _menu.PickModelAsync(session, "  direct-id ", CancellationToken.None));
        Assert.Equal("direct-id", _settings.Current.LlmModel);
        Assert.DoesNotContain(SettingsMenu.ModelTitle, Output);
    }

    [Fact]
    public async Task Model_NoUrlAtAll_IsAnError()
    {
        using var session = Session();
        await session.ConnectAsync(PreFlipDefaults.Data(), CancellationToken.None);   // the local scan finds the stub   // nothing answers, nothing configured
        Assert.False(await _menu.PickModelAsync(session, "", CancellationToken.None));
        Assert.Contains(SettingsMenu.NoUrlError, Output);
    }

    // ── /reasoning ──────────────────────────────────────────────────────────

    [Fact]
    public async Task ReasoningCommand_OpensOnTheCurrentLevel_AndPicks()
    {
        Push(Keys.Down, Keys.Enter);   // the cursor opens on the level in force, not the saved one

        Assert.True(await _menu.PickReasoningAsync("", "medium", CancellationToken.None));

        Assert.Equal("high", _settings.Current.LlmReasoning);
        Assert.Contains(SettingsMenu.ReasoningTitle, Output);
        Assert.DoesNotContain(Breadcrumb("Model › Reasoning"), Output);
        Assert.Contains("  · 🖥️ Reasoning: high", Output);
        Assert.Contains("maximum thinking, slowest", Output);   // every level's hint is on its row
    }

    [Fact]
    public async Task ReasoningCommand_Escape_KeepsTheLevel()
    {
        _settings.Update(d => d.LlmReasoning = "low");
        Push(Keys.Escape);

        Assert.False(await _menu.PickReasoningAsync("", "low", CancellationToken.None));

        Assert.Equal("low", _settings.Current.LlmReasoning);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    [Theory]
    [InlineData(" XHIGH ", "xhigh")]
    [InlineData("high", "high")]
    [InlineData("None", "none")]
    public async Task ReasoningCommand_WithArgument_SetsDirectly_NoMenu(string argument, string expected)
    {
        _settings.Update(d => d.LlmReasoning = "medium");

        Assert.True(await _menu.PickReasoningAsync(argument, "medium", CancellationToken.None));

        Assert.Equal(expected, _settings.Current.LlmReasoning);
        Assert.Contains("  · 🖥️ Reasoning: " + expected, Output);
        Assert.DoesNotContain(SettingsMenu.KeepKeys, Output);   // no list was shown (the title is the notice's own words)
    }

    [Theory]
    [InlineData("lots")]
    [InlineData("extra high")]
    [InlineData("2")]
    public async Task ReasoningCommand_BadArgument_IsAnError_NothingSaved(string argument)
    {
        _settings.Update(d => d.LlmReasoning = "medium");

        Assert.False(await _menu.PickReasoningAsync(argument, "medium", CancellationToken.None));

        Assert.Equal("medium", _settings.Current.LlmReasoning);
        Assert.Contains("  ✗ " + SettingsMenu.ReasoningLevelError, Output);
        Assert.DoesNotContain(SettingsMenu.KeepKeys, Output);
    }

    [Fact]
    public async Task ReasoningCommand_Overridden_SavesWithTheWarning()
    {
        _overrides[SettingsField.LlmReasoning] = EnvironmentOverrides.LlmReasoningVariable;

        Assert.True(await _menu.PickReasoningAsync("high", "none", CancellationToken.None));

        Assert.Equal("high", _settings.Current.LlmReasoning);
        Assert.Contains("  · 🖥️ Reasoning: high", Output);
        Assert.Contains("  ! " + SettingsMenu.OverrideNotice(EnvironmentOverrides.LlmReasoningVariable), Output);
    }

    [Fact]
    public async Task ReasoningCommand_NonInteractiveConsole_PrintsTheGuard_ButTakesAnArgument()
    {
        using var plain = new TestConsole();
        plain.Profile.Width = 200;
        var transcript = new TranscriptRenderer(plain);
        var menu = new SettingsMenu(plain, _settings, _ => null, new InputLine(plain, new KeySource(plain.Input)), transcript, _speech, NoPane(plain));

        Assert.False(await menu.PickReasoningAsync("", "none", CancellationToken.None));
        Assert.Contains(SettingsMenu.MenusNeedTerminalError, plain.Output);

        Assert.True(await menu.PickReasoningAsync("low", "none", CancellationToken.None));
        Assert.Equal("low", _settings.Current.LlmReasoning);
    }

    // ── Profiles ────────────────────────────────────────────────────────────

    // ── /server ─────────────────────────────────────────────────────────────

    private static LlmServer Server(int port, string name, params string[] models) =>
        new(new Uri($"http://127.0.0.1:{port}/v1"), name, new ProbeResult(true, models, models.Length == 1 ? "1 chat model" : $"{models.Length} chat models"));

    [Fact]
    public async Task Server_OpensOnTheCurrentRow_UpPicksTheFirst()
    {
        var servers = new[] { Server(1234, "LM Studio", "lm"), Server(11434, "Ollama", "phi", "llama") };
        Push(Keys.Up, Keys.Enter);   // the cursor opens on the current (second) row

        var picked = await _menu.PickServerAsync(servers, servers[1].BaseUrl, SettingsMenu.ServerTitle, CancellationToken.None);

        Assert.Same(servers[0], picked);
        Assert.Contains(SettingsMenu.ServerTitle, Output);
        Assert.Contains("LM Studio      http://127.0.0.1:1234/v1   1 chat model", Output);   // the URLs padded to one column (2026-09-29)
        Assert.Contains("Ollama         http://127.0.0.1:11434/v1  2 chat models", Output);
        Assert.Empty(_settings.Current.LlmUrl);   // picking saves nothing; the caller does
    }

    [Fact]
    public async Task Server_OnThePane_TheFiltersThinTheEmbeddedRowsAlone()
    {
        using var yours = FixtureCatalog.AsYours();   // the uncensored builds are your catalog's since 2026-12-12
        // Later on 2026-09-29 (the user's ask): the buttons only over a list with an embedded row; a server on the network
        // stays whatever is lit. Wide enough for the hint with sort size (2026-09-30).
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        LlmServer Embedded(string id) => new(NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.BaseUrl, NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.ServerName, new ProbeResult(true, [id], "installed"));
        var network = new[] { Server(1234, "LM Studio", "lm"), Server(8000, "vLLM", "v") };
        Push(Keys.Enter);
        Assert.Same(network[0], await menu.PickServerAsync(network, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.DoesNotContain("size: ", Output);

        var servers = new[] { Server(1234, "LM Studio", "lm"), Embedded("gemma-4-31b"), Embedded("gemma-4-e2b"), Embedded("gemma-4-31b-qat-uncensored") };
        Push(Keys.Alt('s'));                   // 8GB (S since later on 2026-10-13): the 31B goes, LM Studio stays
        Push(Keys.Up, Keys.Enter);              // opened on LM Studio (Self-hosted, 2026-12-06): up to E2B, Embedded's one row left (the uncensored one hidden)
        Assert.Same(servers[2], await menu.PickServerAsync(servers, null, SettingsMenu.StartupServerTitle, CancellationToken.None));
        // Uncensored last (later on 2026-09-30); the glyphs since 2026-10-03; 32GB gone since 2026-10-05; 📏 and ⛓️‍💥, no drafter, since 2026-12-06.
        Assert.Contains(" 📏 size: 8GB · ⇅ sort (name) · ⛓️ aligned ", Output);
        Assert.Contains("Esc = the first server found", Output);   // the first listed until 2026-12-06

        Push(Keys.Alt('s'), Keys.Alt('x'), Keys.Alt('x'), Keys.Enter);   // 8GB and uncensored (the third step since 2026-12-31): no embedded row passes, LM Studio is still there to pick
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.False(pane.OverlayOpen);          // the pick closes the pane
        pane.Dispose();
    }

    [Fact]
    public async Task Server_OnThePane_TheUncensoredRows_AreLeftOut_UnlessTheOneInUseIsOne()
    {
        using var yours = FixtureCatalog.AsYours();   // the uncensored builds are your catalog's since 2026-12-12
        // Later on 2026-09-30 (the user's ask and pick): an uncensored row is hidden by default, X shows the uncensored rows
        // alone; a pane that opens on an uncensored model in use starts with X lit, the cursor on it.
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        LlmServer Embedded(string id) => new(NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.BaseUrl, NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.ServerName, new ProbeResult(true, [id], "installed"));
        var servers = new[] { Server(1234, "LM Studio", "lm"), Embedded("gemma-4-e2b-uncensored"), Embedded("gemma-4-e2b") };

        Push(Keys.Up, Keys.Enter);              // the uncensored row hidden: up from LM Studio (2026-12-06) is the normal E2B
        Assert.Same(servers[2], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));

        Push(Keys.Alt('x'), Keys.Alt('x'), Keys.Up, Keys.Enter);     // X: both, then the uncensored E2B alone among the embedded rows, above LM Studio
        Assert.Same(servers[1], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains("⇅ sort (name) · 🌗 all", Output);
        Assert.Contains("⇅ sort (name) · ⛓️‍💥 uncensored", Output);

        // The first filter comes from the row in use (2026-12-31): none in use with both kinds listed is aligned, though the cursor can only be on an embedded row.
        LlmServer[] embeddedOnly = [servers[1], servers[2]];
        Push(Keys.Enter);
        Assert.Same(servers[2], await menu.PickServerAsync(embeddedOnly, null, SettingsMenu.ServerTitle, CancellationToken.None));

        Push(Keys.Alt('x'), Keys.Alt('x'), Keys.Up, Keys.Enter);
        Assert.Same(servers[1], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));

        Push(Keys.Enter);                       // opened on the uncensored model in use: lit, the cursor on its row
        Assert.Same(servers[1], await menu.PickServerAsync(servers, NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.BaseUrl, SettingsMenu.ServerTitle, CancellationToken.None, "gemma-4-e2b-uncensored"));
        pane.Dispose();
    }

    [Fact]
    public async Task Server_Escape_IsUnchanged_OnlyForTheCommand()
    {
        var servers = new[] { Server(1234, "LM Studio", "lm"), Server(8000, "vLLM", "v") };

        Push(Keys.Escape);
        Assert.Null(await _menu.PickServerAsync(servers, null, SettingsMenu.StartupServerTitle, CancellationToken.None));
        Assert.Contains(SettingsMenu.StartupServerTitle, Output);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);

        Push(Keys.Escape);
        Assert.Null(await _menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        PaneMessage.AssertNever(Output, SettingsMenu.UnchangedNotice);
    }

    [Fact]
    public async Task Server_NonInteractiveConsole_ListsAndPicksNothing()
    {
        using var plain = new TestConsole();
        var transcript = new TranscriptRenderer(plain);
        var input = new InputLine(plain, new KeySource(plain.Input, TimeSpan.FromMilliseconds(1)));
        var menu = new SettingsMenu(plain, _settings, _ => null, input, transcript, _speech, NoPane(plain));
        var servers = new[] { Server(1234, "LM Studio", "lm"), Server(8000, "vLLM", "v") };

        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.StartupServerTitle, CancellationToken.None));

        // The plain console wraps at 80 cells: assert on the stable fragments.
        Assert.Contains("LLM servers: LM Studio http://127.0.0.1:1234/v1, vLLM", plain.Output);
        Assert.Contains("http://127.0.0.1:8000/v1", plain.Output);
        Assert.DoesNotContain(SettingsMenu.StartupServerTitle, plain.Output);
    }

    [Fact]
    public void SaveServer_WritesTheUrl_AndClearsTheModelOnlyWhenTheUrlChanged()
    {
        _settings.Update(d => d.LlmModel = "old-model");

        Assert.True(_menu.SaveServer(new Uri("http://127.0.0.1:8000/v1")));
        Assert.Equal("http://127.0.0.1:8000/v1", _settings.Current.LlmUrl);
        Assert.Equal("", _settings.Current.LlmModel);
        Assert.Contains("  · 🖥️ Server: endpoint (http://127.0.0.1:8000/v1)", Output);   // 2026-12-09, Item #6

        _settings.Update(d => d.LlmModel = "new-model");
        Assert.False(_menu.SaveServer(new Uri("http://127.0.0.1:8000/v1")));
        Assert.Equal("new-model", _settings.Current.LlmModel);

        _overrides[SettingsField.LlmUrl] = "--url";
        Assert.True(_menu.SaveServer(new Uri("http://127.0.0.1:1234/v1")));
        Assert.Contains("  ! " + SettingsMenu.OverrideNotice("--url"), Output);
    }

    [Fact]
    public async Task ModelFromList_PicksFromTheListInHand_TheUnlistedCurrentOfferedInItsPlace()
    {
        var listed = new ProbeResult(true, new[] { "a", "b" }, "2 chat models");
        Push(Keys.Down, Keys.Enter);
        Assert.True(await _menu.PickModelFromListAsync(listed, "", CancellationToken.None));
        Assert.Equal("b", _settings.Current.LlmModel);

        Push(Keys.Enter);   // the unlisted current id is offered (A to Z since 2026-10-03, first before), the cursor on it
        Assert.True(await _menu.PickModelFromListAsync(listed, "pinned", CancellationToken.None));
        Assert.Equal("pinned", _settings.Current.LlmModel);

        Push(Keys.Escape);
        Assert.False(await _menu.PickModelFromListAsync(listed, "a", CancellationToken.None));
        Assert.Equal("pinned", _settings.Current.LlmModel);

        Assert.False(await _menu.PickModelFromListAsync(ProbeResult.Missing("refused"), "", CancellationToken.None));
        Assert.Contains("The server did not answer (refused). " + SettingsMenu.NoModelsListedError, Output);
    }

    [Fact]
    public async Task ModelId_TheSettingsRowsPicker_FirstListedFirst_ClearsTheId()
    {
        // 2026-12-12 (the user's ask: hardly anyone types a model id): Model › Model ID's Enter is /model's picker with (first listed) first,
        // which clears the saved id; /model's own list has no such row.
        var listed = new ProbeResult(true, new[] { "a", "b" }, "2 chat models");
        _settings.Update(d => d.LlmModel = "b");
        Push(Keys.Up, Keys.Up, Keys.Enter);   // the cursor on b, the saved one: up past a to (first listed)
        Assert.True(await _menu.PickModelFromListAsync(listed, "b", CancellationToken.None, firstListedRow: true));
        Assert.Equal("", _settings.Current.LlmModel);
        Assert.Contains(SettingsMenu.FirstListedLabel, Output);

        Push(Keys.Enter);   // blank already: the cursor opens on (first listed), and taking it is no change
        Assert.False(await _menu.PickModelFromListAsync(listed, "", CancellationToken.None, firstListedRow: true));
        Assert.Contains(SettingsMenu.UnchangedNotice, Output);

        Push(Keys.Down, Keys.Enter);
        Assert.True(await _menu.PickModelFromListAsync(listed, "", CancellationToken.None, firstListedRow: true));
        Assert.Equal("a", _settings.Current.LlmModel);
    }

    [Fact]
    public async Task ModelId_Enter_OpensTheModelPicker_WhenOneIsWired()
    {
        var (menu, pane) = PaneMenu();
        int asked = 0;
        menu.ModelPickerRun = _ => { asked++; return Task.FromResult(true); };
        GoTo(SettingsTab.Llm); Push(Keys.Down, Keys.Down);   // One local model, Server, Model ID (One local model first since 2026-12-12)
        Push(Keys.Enter);
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));
        Assert.Equal(1, asked);
        pane.Dispose();
    }

    /// <summary>Model ID's picker keeps the settings pane open (2026-12-13, review #1): <c>close: false</c> reaches the pick; the default closes it.</summary>
    [Fact]
    public async Task ModelId_ThePicker_KeepsTheSettingsPaneOpen()
    {
        var listed = new ProbeResult(true, new[] { "a", "b" }, "2 chat models");
        foreach (bool close in new[] { false, true })
        {
            var (menu, pane) = PaneMenu();
            bool? openAfter = null;
            menu.ModelPickerRun = async token =>
            {
                bool changed = await menu.PickModelFromListAsync(listed, "", token, firstListedRow: true, close: close);
                openAfter = pane.OverlayOpen;
                return changed;
            };
            GoTo(SettingsTab.Llm); Push(Keys.Down, Keys.Down);   // Model ID
            Push(Keys.Enter);    // the picker
            Push(Keys.Escape);   // keeps the model
            Push(Keys.Escape);

            await menu.ShowAsync(CancellationToken.None);

            Assert.Equal(!close, openAfter);
            pane.Dispose();
        }
    }

    /// <summary>
    /// A Server pick in the visit tells Model ID's picker the server moved (2026-12-13, review #9): the session lists the old one's models until the
    /// pane's close reconnects, so the screen asks the saved server itself.
    /// </summary>
    [Fact]
    public async Task ModelId_AfterAServerChange_SaysTheServerMoved()
    {
        var (menu, pane) = PaneMenu();
        var moved = new List<bool>();
        menu.ServerPickerRun = _ => { _settings.Update(d => d.LlmUrl = "http://10.0.0.9:8000/v1"); return Task.FromResult(true); };
        menu.ModelPickerRun = _ => { moved.Add(menu.ServerMovedThisVisit); return Task.FromResult(false); };
        GoTo(SettingsTab.Llm); Push(Keys.Down, Keys.Down);   // Model ID
        Push(Keys.Enter);                                   // before any change
        Push(Keys.Up, Keys.Enter);                          // Server: a pick saved
        Push(Keys.Down, Keys.Enter);                        // Model ID again
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal([false, true], moved);
        pane.Dispose();
    }

    [Fact]
    public void ServerStrings_ArePinned()
    {
        Assert.Equal(SettingsMenu.ServerTitle + "   Enter = choose · Esc = keep", SettingsMenu.PromptTitle(SettingsMenu.ServerTitle, SettingsMenu.KeepKeys));
        Assert.Equal("LM Studio      [#EFE6FF]http://127.0.0.1:1234/v1[/][#9A8BB8]  1 chat model[/]", SettingsMenu.ServerLabel(Server(1234, "LM Studio", "lm")));
        Assert.Equal("Not a usable server URL: bad", SettingsMenu.ServerUrlError("bad"));
        Assert.Equal("http://127.0.0.1:9/v1 did not answer /v1/models (refused); using it anyway because you asked.",
            SettingsMenu.ServerNotAnsweringWarning(new Uri("http://127.0.0.1:9/v1"), "refused"));
    }

    /// <summary>The server in use draws its name and URL in the Bench grid's accent mark (2026-11-30, Item #33): nothing added, no column moved.</summary>
    [Fact]
    public void ServerLabel_InUse_IsTheMarkedStyle_TheDetailAsBefore()
    {
        var server = Server(1234, "LM Studio", "lm");
        string marked = SettingsMenu.ServerLabel(server, 0, 0, inUse: true);
        Assert.StartsWith(Theme.MarkedMarkup("LM Studio".PadRight(SettingsMenu.ServerNameWidth)) + Theme.MarkedMarkup("http://127.0.0.1:1234/v1"), marked);
        Assert.EndsWith("[#9A8BB8]  1 chat model[/]", marked);
        Assert.Equal(Markup.Remove(SettingsMenu.ServerLabel(server)), Markup.Remove(marked));

        var servers = new[] { server, Server(11434, "Ollama", "phi", "llama") };
        var labels = SettingsMenu.ServerLabels(servers, null, inUse: 1);
        Assert.Contains(Theme.MarkedMarkup("Ollama".PadRight(SettingsMenu.ServerNameWidth)), labels[1]);
        Assert.DoesNotContain(Theme.MarkedMarkup("LM Studio".PadRight(SettingsMenu.ServerNameWidth)), labels[0]);
        Assert.Equal(SettingsMenu.ServerLabels(servers), SettingsMenu.ServerLabels(servers, null, inUse: -1));
    }

    [Fact]
    public void ProfileStrings_ArePinned()
    {
        Assert.Equal(@"Profile                           [#EFE6FF]work[/][#9A8BB8] (D:\home\profiles\work)[/]", SettingsMenu.ProfileLabel("work", @"D:\home\profiles\work"));
        Assert.Equal(@"Profile                           [#EFE6FF]p[/][#9A8BB8] (D:\h[[x]]\profiles\p)[/]", SettingsMenu.ProfileLabel("p", @"D:\h[x]\profiles\p"));   // the path escaped
        Assert.Equal("profiles: neon (current), work", SettingsMenu.ProfileListLine(new[] { "neon", "work" }, "neon"));
        Assert.Equal("profiles: neon, work (current)", SettingsMenu.ProfileListLine(new[] { "neon", "work" }, "Work"));
        Assert.Equal("(🪪 already on profile \"neon\")", SettingsMenu.AlreadyCurrentNotice("neon"));
        Assert.Equal("(🪪 switched to profile \"work\"; conversation cleared)", SettingsMenu.SwitchedNotice("work"));
        Assert.Equal("Profile", SettingsMenu.FieldName(SettingsField.Profile));
        Assert.Equal("", SettingsMenu.FieldValue(SettingsField.Profile, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("", SettingsMenu.EditableValue(SettingsField.Profile, new AppSettingsData()));
        Assert.False(SettingsMenu.IsToggle(SettingsField.Profile));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.Profile));
        Assert.False(SettingsMenu.IsTtsField(SettingsField.Profile));
        Assert.False(SettingsMenu.IsVoiceField(SettingsField.Profile));
    }

    [Fact]
    public async Task Menu_ShowsTheLoadedProfile_OnTheFirstRow()
    {
        Push(Keys.Escape);

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Contains("Profile                           " + Profiles.DefaultName, Output);
        Assert.StartsWith(Profiles.DefaultName, _settings.ProfileName);
    }

    [Fact]
    public async Task ProfileRow_PicksAnotherProfile_SwitchesTheStore_AndIsAProfileChange()
    {
        _settings.Update(d => d.LlmModel = "default-model");
        await _settings.FlushAsync();
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model" });
        Push(Keys.Enter);                       // the Profile row
        Push(Keys.Down, Keys.Enter);            // default → work
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Profile, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("work", _settings.ProfileName);
        Assert.Equal("work-model", _settings.Current.LlmModel);
        Assert.DoesNotContain(SettingsMenu.SwitchedNotice("work"), Output);   // the screen announces it, after its redraw
        Assert.Contains("Profile                           work", Output);   // the menu again, on the new profile
    }

    [Fact]
    public async Task ProfileRow_PickingTheLoadedOne_SaysSo_AndChangesNothing()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        Push(Keys.Enter, Keys.Enter, Keys.Escape);    // the Profile row, then default (opened on it)

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(Profiles.DefaultName, _settings.ProfileName);
        Assert.Contains("  · " + SettingsMenu.AlreadyCurrentNotice(Profiles.DefaultName), Output);
    }

    [Fact]
    public async Task ProfileRow_Escape_KeepsTheProfile()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        Push(Keys.Enter, Keys.Down, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(Profiles.DefaultName, _settings.ProfileName);
        PaneMessage.AssertNever(Output, SettingsMenu.UnchangedNotice);
    }

    private void PushText(string text)
    {
        foreach (char c in text)
        {
            Push(Keys.Char(c));
        }
    }

    /// <summary>
    /// The profile picker's add row (2026-11-24, the user's ask): on top, a rule under it, the cursor still opening on the loaded profile; + goes
    /// there, a letter still jumps among names; a name, then Copy, makes the profile from this one's settings and switches, its notice held.
    /// </summary>
    [Fact]
    public async Task PickProfile_TheAddRow_CopiesThisProfile_AndSwitches_TheNoticeHeld()
    {
        Profiles.Create(_dir, "dba", new AppSettingsData());
        _settings.Update(d => d.TtsSpeed = 1.5);
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('d'));                                    // a letter: dba, never the add row
        Push(Keys.Char('+'), Keys.Enter);                        // + goes to the add row; Enter names one
        PushText("lab");
        Push(Keys.Enter);
        Push(Keys.Enter);                                        // Copy neon's settings (the cursor's)
        Push(Keys.Enter);                                        // the default persona (the cursor's, 2026-12-19)

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal("lab", _settings.ProfileName);
        Assert.Equal(1.5, _settings.Current.TtsSpeed);
        Assert.Equal([ChatScreen.ProfileCreatedNotice("lab")], menu.TakeProfileCreatedNotices());
        Assert.Empty(menu.TakeProfileCreatedNotices());
        Assert.Contains("+ Add a profile…", Output);
        // The name step says a choice follows, and the choices say what comes along and the switch that does the same (2026-12-18, the user's pick).
        Assert.Contains("Name the new profile; next, choose what it starts from and its persona", Output);
        Assert.Contains("Enter = next · Esc = back", Output);
        Assert.Contains("What should it start from?", Output);
        Assert.Contains("▸ Copy neon  its settings, memories and prompts\n  Default    default settings, nothing copied    --default\n  Root       everything off, nothing copied      --root\n", Output);
        pane.Dispose();
    }

    /// <summary>The choices' columns (2026-12-18): padded past the longest label, a 32-character profile name too; where they don't fit the notes go first, then the switches, never a label.</summary>
    [Fact]
    public void ProfileSeedRows_LineUp_AndGiveWayInANarrowWindow()
    {
        string longest = new('n', 32);
        var wide = ProfileText.SeedRows(longest, int.MaxValue);
        Assert.Equal(["Copy " + longest + "  ", "Default" + new string(' ', 32), "Root" + new string(' ', 35)], wide.Select(r => r.Label));
        Assert.Equal(["its settings, memories and prompts", "default settings, nothing copied    --default", "everything off, nothing copied      --root"], wide.Select(r => r.Dim));

        Assert.Equal(wide, ProfileText.SeedRows(longest, 39 + 36 + 9));            // just fits
        Assert.Equal(["", "--default", "--root"], ProfileText.SeedRows(longest, 39 + 36 + 8).Select(r => r.Dim));
        var bare = ProfileText.SeedRows(longest, 39 + 8);
        Assert.Equal(["Copy " + longest, "Default", "Root"], bare.Select(r => r.Label));
        Assert.All(bare, r => Assert.Equal("", r.Dim));
    }

    /// <summary>
    /// Alt+W on Settings › Client › WebUI opens the /webui pane's door once and comes back to the same row (2026-12-18, the user's ask), with its
    /// hint there alone; on another tab, and with no door (no server in the build), it does nothing. A plain w is the search's.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AltW_OnTheWebUiTab_OpensItsPane_AndComesBack(bool door)
    {
        var (menu, pane) = PaneMenu();
        int opened = 0;
        if (door)
        {
            menu.WebUiPane = _ => { opened++; _settings.Update(d => d.WebUiPort = 9000); return Task.CompletedTask; };
        }

        Push(Keys.Alt('w'));                                             // the Chat tab: nothing
        Push(Keys.Down, Keys.Alt('w'), Keys.Escape);
        await menu.ShowAsync(CancellationToken.None, midTurn: false);
        Assert.Equal(0, opened);
        Assert.DoesNotContain(SettingsMenu.WebUiTabKeys, Output);

        int mark = Output.Length;
        Push(Keys.Alt('w'), Keys.Escape);
        await menu.ShowAsync(CancellationToken.None, ReplyRun.Idle, at: SettingsField.WebUiPort);
        string shown = Output[mark..];
        Assert.Equal(door ? 1 : 0, opened);
        Assert.Equal(door, shown.Contains(SettingsMenu.WebUiTabKeys, StringComparison.Ordinal));
        Assert.Contains("\n▸ Port                         " + (door ? "9000" : "8765"), shown, StringComparison.Ordinal);   // the row it was on, its value read again

        mark = Output.Length;
        Push(Keys.Char('w'), Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None, ReplyRun.Idle, at: SettingsField.WebUi);
        Assert.Contains(SettingsMenu.SearchCrumbLabel("w"), Output[mark..], StringComparison.Ordinal);
        Assert.Equal(door ? 1 : 0, opened);
        pane.Dispose();
    }

    [Fact]
    public async Task PickProfile_TheAddRow_StartDefault_MakesItFromTheDefaults()
    {
        _settings.Update(d => d.TtsSpeed = 1.5);
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('+'), Keys.Enter);
        PushText("clean");
        Push(Keys.Enter);
        Push(Keys.Down, Keys.Enter, Keys.Enter);                 // Default, the default persona

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal("clean", _settings.ProfileName);
        Assert.Equal(new AppSettingsData().TtsSpeed, _settings.Current.TtsSpeed);
        Assert.Equal([ProfileText.ProfileCreatedDefaultNotice("clean")], menu.TakeProfileCreatedNotices());
        pane.Dispose();
    }

    /// <summary>The add row's third seed (2026-12-06, the user's ask): everything off and the root avatars, as <c>/profile add --root</c>.</summary>
    [Fact]
    public async Task PickProfile_TheAddRow_StartRoot_MakesItWithEverythingOff()
    {
        _settings.Update(d => d.TtsSpeed = 1.5);
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('+'), Keys.Enter);
        PushText("bare");
        Push(Keys.Enter);
        Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Enter);      // Root, the default persona

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal("bare", _settings.ProfileName);
        Assert.Equal(new AppSettingsData().TtsSpeed, _settings.Current.TtsSpeed);
        Assert.Equal((App.MemoryMode.Off, false, false), (_settings.Current.MemoryMode, _settings.Current.AskUser, _settings.Current.AgentSkills));
        Assert.Equal((Emojis.AvatarRules.RootModelAvatar, Emojis.AvatarRules.RootUserAvatar), (_settings.Current.ModelAvatar, _settings.Current.UserAvatar));
        Assert.Equal([ProfileText.ProfileCreatedRootNotice("bare")], menu.TakeProfileCreatedNotices());
        pane.Dispose();
    }

    /// <summary>
    /// A profile the disk refuses (2026-11-24, the last-7 review's #36): a file where its folder goes makes the create throw; the picker shows
    /// the error, no profile is made or switched to, and nothing is held. The file, not a profile, is left alone.
    /// </summary>
    [Fact]
    public async Task PickProfile_TheAddRow_ACreateTheDiskRefuses_IsReported_NothingMade()
    {
        string blocker = Path.Combine(_dir, "profiles", "blocked");
        Directory.CreateDirectory(Path.GetDirectoryName(blocker)!);
        File.WriteAllText(blocker, "not a profile");
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('+'), Keys.Enter);
        PushText("blocked");
        Push(Keys.Enter);
        Push(Keys.Enter, Keys.Enter);                            // Copy, the default persona: the create throws
        Push(Keys.Escape);                                       // back on the list

        Assert.False(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal(Profiles.DefaultName, _settings.ProfileName);
        Assert.Contains("Could not make profile blocked:", Output);
        Assert.StartsWith("Could not make profile blocked: ", ProfileText.CreateFailedError("blocked", "x"));
        Assert.Null(Profiles.Resolve(_dir, "blocked"));
        Assert.True(File.Exists(blocker));
        Assert.Empty(menu.TakeProfileCreatedNotices());
        pane.Dispose();
    }

    /// <summary>The picker opens on the loaded profile found as the list compares names (2026-11-24, the last-7 review's #42), never the add row.</summary>
    [Fact]
    public async Task PickProfile_OpensOnTheLoadedProfile_NotTheAddRow()
    {
        Profiles.Create(_dir, "alpha", new AppSettingsData());
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter);                                        // Enter at once: the loaded profile, unchanged

        Assert.False(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal(Profiles.DefaultName, _settings.ProfileName);
        Assert.Contains(SettingsMenu.AlreadyCurrentNotice(Profiles.DefaultName), Output);
        Assert.DoesNotContain(ProfileText.AddProfileNameTitle, Output);
        pane.Dispose();
    }

    /// <summary>A taken name and an invalid one each show their error and ask again; Esc at the name or the seed page makes nothing.</summary>
    [Fact]
    public async Task PickProfile_TheAddRow_RefusesATakenOrBadName_AndEscMakesNothing()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('+'), Keys.Enter);
        PushText("work");
        Push(Keys.Enter);                                        // taken: asked again, prefilled
        Backspace(4);
        PushText("bad name");
        Push(Keys.Enter);                                        // invalid: asked again
        Push(Keys.Escape);                                       // Esc at the name: back on the list, on the add row
        Push(Keys.Enter);
        PushText("ok");
        Push(Keys.Enter);
        Push(Keys.Escape);                                       // Esc at the seed page: nothing made
        Push(Keys.Escape);                                       // Esc on the list

        Assert.False(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal(Profiles.DefaultName, _settings.ProfileName);
        Assert.Contains(ChatScreen.ProfileExistsError("work"), Output);
        Assert.Contains(ChatScreen.ProfileNameError[..40], Output);   // the band wraps the rest
        Assert.Null(Profiles.Resolve(_dir, "ok"));
        Assert.Empty(menu.TakeProfileCreatedNotices());
        pane.Dispose();
    }

    /// <summary>Two adds in one /settings visit: the Profile row stays on the list after a switch, so both notices are held, in order.</summary>
    [Fact]
    public async Task TheProfileRow_TwoAddsInOneVisit_HoldBothNotices()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter, Keys.Char('+'), Keys.Enter);            // Profile, then its add row
        PushText("one");
        Push(Keys.Enter, Keys.Enter, Keys.Enter);                // Copy, the default persona
        Push(Keys.Enter, Keys.Char('+'), Keys.Enter);            // again from the list
        PushText("two");
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Enter);     // Start from the default settings, the default persona
        Push(Keys.Escape);

        Assert.True((await menu.ShowAsync(CancellationToken.None)).HasFlag(SettingsChanges.Profile));

        Assert.Equal("two", _settings.ProfileName);
        Assert.Equal([ChatScreen.ProfileCreatedNotice("one"), ProfileText.ProfileCreatedDefaultNotice("two")], menu.TakeProfileCreatedNotices());
        pane.Dispose();
    }

    /// <summary>
    /// Without the pane on an interactive console the shared prompt offers the add row (no rule among its choices), the name is read on the
    /// input row, and Copy is picked from the prompt.
    /// </summary>
    [Fact]
    public async Task PickProfile_WithoutThePane_TheAddRowWorksThroughThePrompts()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        Push(Keys.Up, Keys.Enter);                               // the prompt opens on neon; Up is the add row (the rule is no choice)
        PushText("solo");
        Push(Keys.Enter);
        Push(Keys.Enter, Keys.Enter);                            // Copy, the default persona (the prompt opens on it)

        Assert.True(await _menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal("solo", _settings.ProfileName);
        Assert.Equal([ChatScreen.ProfileCreatedNotice("solo")], _menu.TakeProfileCreatedNotices());
        Assert.DoesNotContain("──", Output);
    }

    /// <summary>A typed letter jumps to the next profile starting with it, a second press to the one after (2026-10-06, the user's ask: as the theme picker).</summary>
    [Fact]
    public async Task PickProfile_ATypedLetter_JumpsToTheNextProfileStartingWithIt()
    {
        Profiles.Create(_dir, "admin", new AppSettingsData());
        Profiles.Create(_dir, "web", new AppSettingsData());
        Profiles.Create(_dir, "work", new AppSettingsData());
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('W'), Keys.Char('w'), Keys.Enter);   // opened on default: web, then work

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal("work", _settings.ProfileName);
        Assert.Contains(SettingsMenu.ProfileKeys, Output);
        Assert.Contains("a–z = jump", SettingsMenu.SwitchKeys);
        Assert.Contains("+ = add a profile", SettingsMenu.SwitchKeys);   // the add row (2026-11-24); "= pick" as the house's cursor keys (review #66)
        Assert.Contains("+ = add a profile", SettingsMenu.ProfileKeys);
        pane.Dispose();
    }

    /// <summary>
    /// Each profile's avatar leads its row (2026-10-10, the user's ask): the loaded one's from the store, another's from its file, three
    /// blanks for one with none so the names line up; the type-ahead still reads the names.
    /// </summary>
    [Fact]
    public async Task PickProfile_LeadsEachNameWithItsAvatar_BlanksForNone()
    {
        Profiles.Create(_dir, "einstein", new AppSettingsData { ModelAvatar = "🥸" });
        Profiles.Create(_dir, "joe", new AppSettingsData { ModelAvatar = "" });
        _settings.Update(d => d.ModelAvatar = "🤖");
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('j'), Keys.Enter);

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal("joe", _settings.ProfileName);
        Assert.Contains("🥸 einstein", Output);
        Assert.Contains("🤖 " + Profiles.DefaultName, Output);
        Assert.Contains("   joe", Output);
        Assert.Equal("🥸 einstein", SettingsMenu.ProfilePickerRow("einstein", "🥸"));
        Assert.Equal("   joe", SettingsMenu.ProfilePickerRow("joe", ""));
        Assert.Equal("   [[x]]", SettingsMenu.ProfilePickerRow("[x]", "not an emoji"));   // escaped; anything but one emoji reads as none
        pane.Dispose();
    }

    [Fact]
    public async Task PickProfile_WithoutMenus_ListsThem_AndSwitchesNothing()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        var plain = new TestConsole();   // not interactive
        var menu = new SettingsMenu(plain, _settings, _ => null, new InputLine(plain, new KeySource(plain.Input, TimeSpan.FromMilliseconds(1))), new TranscriptRenderer(plain), _speech, NoPane(plain));

        Assert.False(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Contains("  · profiles: neon (current), work", plain.Output);
        Assert.Equal(Profiles.DefaultName, _settings.ProfileName);
    }
    // ── Working directory ───────────────────────────────────────────────────

    [Fact]
    public async Task WorkingDirectory_IsRow24_FullPathOrEmpty_CreatedOnSave_NoReconnect()
    {
        _console.Profile.Width = 240;
        string elsewhere = Path.Combine(_dir, "elsewhere");
        Down(23);
        Push(Keys.Enter);                       // Working directory ""
        _console.Input.PushText(elsewhere);
        Push(Keys.Enter);
        Push(Keys.Enter);                       // the cursor stays on the row: the saved path
        Push(Keys.Escape);                      // one ESC keeps the saved value
        Push(Keys.Enter);
        Backspace(elsewhere.Length);            // the saved path deleted, another typed
        _console.Input.PushText("not\\rooted");
        Push(Keys.Enter);                       // refused, back to the menu
        Push(Keys.Enter);
        Backspace(elsewhere.Length);
        Push(Keys.Enter);                       // empty = back to the profile's folder
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.True(Directory.Exists(elsewhere));
        Assert.Contains("  · Working directory (cwd): " + elsewhere, Output);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
        Assert.Contains("  ✗ Working directory (cwd) " + SettingsMenu.WorkingDirectoryError + "; keeping " + elsewhere + ".", Output);
        Assert.Contains("  · Working directory (cwd): " + SettingsMenu.DefaultWorkingDirectoryLabel(_settings.ProfileDirectory), Output);
        Assert.Equal("", _settings.Current.WorkingDirectory);
    }

    [WindowsFact]
    public void TrySaveWorkingDirectory_IsTheOneSavePath()
    {
        _console.Profile.Width = 240;
        string elsewhere = Path.Combine(_dir, "made", "here") + "\\";
        Assert.True(_menu.TrySaveWorkingDirectory(" " + elsewhere + " "));
        Assert.Equal(Path.Combine(_dir, "made", "here"), _settings.Current.WorkingDirectory);   // full, no trailing separator
        Assert.True(Directory.Exists(elsewhere));

        Assert.False(_menu.TrySaveWorkingDirectory("relative"));
        Assert.Equal(Path.Combine(_dir, "made", "here"), _settings.Current.WorkingDirectory);

        // A path that cannot be created: a file is in the way.
        string blocked = Path.Combine(_dir, "file.txt");
        File.WriteAllText(blocked, "x");
        Assert.False(_menu.TrySaveWorkingDirectory(Path.Combine(blocked, "sub")));
        Assert.Contains("  ✗ Could not create " + Path.Combine(blocked, "sub") + " (", Output);
        Assert.Contains("; keeping " + Path.Combine(_dir, "made", "here") + ".", Output);

        Assert.True(_menu.TrySaveWorkingDirectory(""));
        Assert.Equal("", _settings.Current.WorkingDirectory);
        Assert.True(SettingsMenu.IsWorkingDirectoryCandidate(""));
        Assert.True(SettingsMenu.IsWorkingDirectoryCandidate(@"C:\x"));
        Assert.False(SettingsMenu.IsWorkingDirectoryCandidate("x"));
        Assert.False(SettingsMenu.IsWorkingDirectoryCandidate(null));
    }

    /// <summary>The Unix twin of <see cref="TrySaveWorkingDirectory_IsTheOneSavePath"/> (2026-10-06, the macOS build): its paths with <c>/</c>.</summary>
    [UnixFact]
    public void TrySaveWorkingDirectory_IsTheOneSavePath_Unix()
    {
        _console.Profile.Width = 240;
        string elsewhere = Path.Combine(_dir, "made", "here") + "/";
        Assert.True(_menu.TrySaveWorkingDirectory(" " + elsewhere + " "));
        Assert.Equal(Path.Combine(_dir, "made", "here"), _settings.Current.WorkingDirectory);   // full, no trailing separator
        Assert.True(Directory.Exists(elsewhere));

        Assert.False(_menu.TrySaveWorkingDirectory("relative"));
        Assert.Equal(Path.Combine(_dir, "made", "here"), _settings.Current.WorkingDirectory);

        // A path that cannot be created: a file is in the way.
        string blocked = Path.Combine(_dir, "file.txt");
        File.WriteAllText(blocked, "x");
        Assert.False(_menu.TrySaveWorkingDirectory(Path.Combine(blocked, "sub")));
        Assert.Contains("  ✗ Could not create " + Path.Combine(blocked, "sub") + " (", Output);
        Assert.Contains("; keeping " + Path.Combine(_dir, "made", "here") + ".", Output);

        Assert.True(_menu.TrySaveWorkingDirectory(""));
        Assert.Equal("", _settings.Current.WorkingDirectory);
        Assert.True(SettingsMenu.IsWorkingDirectoryCandidate(""));
        Assert.True(SettingsMenu.IsWorkingDirectoryCandidate("/x"));
        Assert.False(SettingsMenu.IsWorkingDirectoryCandidate("x"));
        Assert.False(SettingsMenu.IsWorkingDirectoryCandidate(null));
    }

    // ── On the pane ─────────────────────────────────────────────────────────

    /// <summary>The menu over a pane with geometry: every list is a level of the pane, the notices its status line.</summary>
    /// <param name="browseFolder">The folder picker the Working directory (cwd) row opens (2026-09-22); null leaves the row asking for a typed path, as it did before the picker.</param>
    private (SettingsMenu Menu, ScreenPane Pane) PaneMenu(Func<CancellationToken, Task<string?>>? browseFolder = null, Func<IReadOnlyList<Skill>>? botChatSkills = null, Func<IReadOnlyList<ToolGroup>>? botChatTools = null, Action<string>? openFile = null)
    {
        _console.Profile.Height = 63;   // 59 until Chat's ten headings (2026-12-04: 49 lines, the tallest tab); 51 until the Ralph loop run on Common (2026-10-18), 50 until the Hints bar row (2026-10-14), 49 until the User avatar row (2026-10-12), 48 until the Hint bar row, 47 until the Tool bars heading (later on 2026-10-12), 46 until the Toolbar order row, 45 until the Show home bar row (2026-10-12); 44 until the Client group's second strip over Chat and Botchat (later still on 2026-10-10); 43 until the Avatar row (later on 2026-10-10); 42 until 2026-10-10 (the footer grew to five rows), 41 until 2026-10-07 (to four), 40 until 2026-10-05, when the footer's rule took a row and the Model tab no longer fit
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        var keys = new KeySource(_console.Input, TimeSpan.FromMilliseconds(1));
        var menu = new SettingsMenu(new ConsoleWithInput(pane, keys), _settings, f => _overrides.GetValueOrDefault(f), new InputLine(pane, keys), new TranscriptRenderer(pane), _speech, new MenuPane(pane, keys), _ => FakeBrowserPath, browseFolder: browseFolder, openFile: openFile, botChatSkills: botChatSkills, botChatTools: botChatTools);
        menu.ToolbarItemHere = _ => true;   // every toolbar item listed, on a Mac too (2026-10-22): the pinned rows hold
        pane.Show();
        return (menu, pane);
    }

    /// <summary>
    /// The Working directory (cwd) row over a pane (2026-09-22, the user's ask): Enter opens the
    /// <c>/cwd browse</c> folder picker instead of asking for a typed path, and what it chose goes
    /// through the one save — which creates the folder. <c>/cwd &lt;path&gt;</c> still types one.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheWorkingDirectoryRow_OpensTheFolderPicker_AndSavesWhatItChose()
    {
        _console.Profile.Width = 240;
        string picked = Path.Combine(_dir, "picked");
        int opened = 0;
        var (menu, _) = PaneMenu(_ =>
        {
            opened++;
            return Task.FromResult<string?>(picked);
        });
        Push(Keys.Down, Keys.Enter, Keys.Escape);   // the working directory row, right under Profile (Avatar between them from 2026-10-10 until 2026-10-11; New profile mode before it until later on 2026-10-10)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(1, opened);
        Assert.Equal(picked, _settings.Current.WorkingDirectory);
        Assert.True(Directory.Exists(picked));
        Assert.DoesNotContain(SettingsMenu.WorkingDirectoryError, Output);   // nothing was typed, so nothing was rejected
    }

    /// <summary>The picker closed with nothing chosen: the setting stands and the row says so, as every cancelled edit does.</summary>
    [Fact]
    public async Task OnThePane_TheWorkingDirectoryRow_PickerCancelled_KeepsTheSetting()
    {
        _console.Profile.Width = 240;
        _settings.Update(d => d.WorkingDirectory = _dir);
        var (menu, _) = PaneMenu(_ => Task.FromResult<string?>(null));
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(_dir, _settings.Current.WorkingDirectory);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    /// <summary>The picker chose the profile's own folder: the empty value is saved, so the row reads as the default again.</summary>
    [Fact]
    public async Task OnThePane_TheWorkingDirectoryRow_PickerChoseTheProfileFolder_ClearsTheSetting()
    {
        _console.Profile.Width = 240;
        _settings.Update(d => d.WorkingDirectory = _dir);
        var (menu, _) = PaneMenu(_ => Task.FromResult<string?>(""));   // what the screen returns for the profile's files folder
        Push(Keys.Down, Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("", _settings.Current.WorkingDirectory);
    }

    /// <summary><see cref="PaneMenu"/> over a scripted source that carries clicks, the overlay's first row at buffer row <paramref name="cursorTop"/> (the strip; the spacer under it, the rows from +2).</summary>
    private (SettingsMenu Menu, ScreenPane Pane, ScriptedInput Input) ClickablePaneMenu(int cursorTop)
    {
        _console.Profile.Height = 40;
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => cursorTop), new ManualTimeProvider()) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var keys = new KeySource(input, TimeSpan.FromMilliseconds(1));
        var menu = new SettingsMenu(new ConsoleWithInput(pane, keys), _settings, f => _overrides.GetValueOrDefault(f), new InputLine(pane, keys), new TranscriptRenderer(pane), _speech, new MenuPane(pane, keys), _ => FakeBrowserPath);
        menu.ToolbarItemHere = _ => true;   // every toolbar item listed, on a Mac too (2026-10-22): the pinned rows hold
        pane.Show();
        return (menu, pane, input);
    }

    private static string Rule(int width) => new(ScreenPane.RuleGlyph, width);

    /// <summary>A tab's rows, then the blank rows that hold every tab at its pane's tallest tab's height (2026-10-01), then the rule under the list.</summary>
    private void AssertTabEnds(string rows, int width) =>
        Assert.Matches(new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(rows) + "(?:(?: |  [^\n]*)\n)*" + System.Text.RegularExpressions.Regex.Escape(Rule(width))), Output);

    /// <summary>A picker's rows, then the blank rows that hold it at the height of the page it opened from (2026-10-14, ScreenPane's held height), then the rule.</summary>
    private void AssertPickerEnds(string rows, int width) =>
        Assert.Matches(new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(rows) + "\n*" + System.Text.RegularExpressions.Regex.Escape(Rule(width))), Output);

    /// <summary>A title or strip row as the pane prints it since 2026-09-18: the text, then the × close glyph in column width − 2 (the console's width as the test set it).</summary>
    private string Titled(string row) => row + new string(' ', _console.Profile.Width - 2 - TextCells.Width(row)) + ScreenPane.CloseGlyph;

    /// <summary>The strip as the pane prints it: the label, then every tab title with a space either side, two spaces between. Pinned.</summary>
    private const string Strip = SettingsMenu.Title + " │ Client · Local · Frontier · Agents ";   // Local, Frontier and Agents since 2026-12-06 (the user's asks); Voice's TTS and STT and Layout under Client since 2026-12-05; the Servers and Voice groups since 2026-10-10, Client later that day

    /// <summary>The strip over settings tab <paramref name="tab"/> as the pane prints it (2026-10-10): a group's second strip under it, its tabs' titles (the badges cut by <see cref="Output"/>).</summary>
    private string Head(SettingsTab tab)
    {
        var (strip, _) = SettingsMenu.PlaceOf(tab);
        return !SettingsMenu.IsGroup(strip)
            ? Titled(Strip)
            : Titled(Strip) + "\n" + Markup.Remove(InfoPane.SubStripRows(SettingsMenu.Title, SettingsMenu.StripTabs[strip].Select(t => SettingsMenu.TabTitles[(int)t]).ToList(), 0, _console.Profile.Width)[0]);   // no │ since 2026-12-06 (the Servers strip's from 2026-12-04)
    }

    /// <summary>A group tab's picker crumb (2026-10-10, <see cref="SettingsMenu.GroupCrumb"/>): <c>Settings › Voice › TTS output</c>.</summary>
    internal static string GroupBreadcrumb(SettingsTab tab, string label) => SettingsMenu.GroupCrumb(tab) + " › " + label;   // LLM second since 2026-10-04   // six since 2026-09-25 (Botchat); five tabs since 2026-09-19: Ask, Files and Web are /tools' (ToolsMenuTests), Skills is /skills' Options tab (SkillsMenuTests)

    [WindowsFact]
    public async Task OnThePane_TheListOpensOnTheChatTab_AndEscClosesIt()
    {
        // Wide enough for the working directory row: the profile's files folder, spelt out (a temp path here).
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        // Chat (General until later on 2026-10-10, under Client's second strip since): its rows in their own order (eight runs since 2026-12-05, the user's calls: Profile, Theme, Avatars, Queue, Input, Prompts, Replies, Updates, Thumbnails folded into Replies and Layout gone to the Layout tab; ten from 2026-12-04, the user's picks; five runs from 2026-10-01, the user's call: who and where, the input line, the transcript, the screen, the outside apps; Interface › Message history under Command typo intercept, 2026-09-25; Mouse in menus gone, 2026-09-21; Draft editor last, 2026-09-19; Show toolbar after Show working directory, 2026-09-21) (the six web rows moved to the Web tab and the two /tree rows to Files, 2026-09-15; Interface › Show markdown and Paste preview lines, 2026-09-16; the @-mention folder mode to Files, 2026-09-17; the two line switches, Welcome splash, then Show working directory last, and the queue's two rows under Working directory, 2026-09-18), padded to the tab's own column (28 since 2026-12-05), nothing of the other tabs.
        string cwd = SettingsMenu.DefaultWorkingDirectoryLabel(_settings.ProfileDirectory);
        Assert.StartsWith("(", cwd);
        Assert.EndsWith(@"\profiles\neon\files)", cwd);
        // The rows and the footer, then blank rows to the tallest tab's height (Common since its Ralph loop run, 2026-10-18), then the rule.
        Assert.Matches(new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(Rule(240) + "\n" + Head(SettingsTab.Interface) + "\n \n" + MenuLayout.Heading("Workspace", 240) + "\n▸ Profile                      neon (" + _settings.ProfileDirectory + ")\n  Working directory (cwd)      " + cwd + "\n  Memory mode                  read-only\n  \n" + MenuLayout.Heading("Theme", 240) + "\n  Theme                        cyberpunk\n  Themed background            on\n  Themed external windows      on\n  Gradient rules               on\n  Welcome splash               image\n  Model avatar                 🤖 robot\n  User avatar                  🙊 speak-no-evil monkey\n  \n" + MenuLayout.Heading("Input", 240) + "\n  Message history              on\n  Command typo intercept       on\n  Show /exit in autocomplete   off\n  Input ghost                  on\n  Clear button                 on\n  Emoji picker                 off\n  MIDI input                   off\n  \n" + MenuLayout.Heading("Queue", 240) + "\n  Queue mode                   automatic\n  Queue cancel mode            hold\n  \n" + MenuLayout.Heading("Transcript", 240) + "\n  User line style              bold\n  Paste preview lines          25 lines\n  Show markdown                on\n  Show thinking                off\n  Show command output          off\n  Show thumbnails              small\n  Reply footer                 off\n  Web footer                   off\n  \n" + MenuLayout.Heading("Folding", 240) + "\n  Tool collapse count          2 lines\n  Code collapse count          20 lines\n  \n" + MenuLayout.Heading("Diffs", 240) + "\n  Show file diffs              on\n  Edit diff max lines          10 lines\n  Diff collapse count          10 lines\n  \n" + MenuLayout.Heading("Updates", 240) + "\n  Check for updates at start   on\n" + MenuLayout.Footer(SettingsField.Profile, 240)) + "(?: *\\n)*" + System.Text.RegularExpressions.Regex.Escape(Rule(240) + "\n" + SettingsMenu.SettingsTabKeys + "\n")), Output);
        Assert.DoesNotContain("File › Tree max entries", Output);   // the Files tab's since 2026-09-15
        Assert.DoesNotContain("Model › Server", Output);
        Assert.False(pane.OverlayOpen);
        Assert.EndsWith(Rule(240) + "\n› \n" + Rule(240) + "\nidle", Output);
        Assert.Equal(0, pane.FlowRow);   // nothing reached the transcript
        pane.Dispose();
    }

    /// <summary>The Unix twin of <see cref="OnThePane_TheListOpensOnTheChatTab_AndEscClosesIt"/> (2026-10-06, the macOS build): its paths with <c>/</c>.</summary>
    [UnixFact]
    public async Task OnThePane_TheListOpensOnTheChatTab_AndEscClosesIt_Unix()
    {
        // Wide enough for the working directory row: the profile's files folder, spelt out (a temp path here).
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        // Chat (General until later on 2026-10-10, under Client's second strip since): its rows in their own order (eight runs since 2026-12-05, the user's calls: Profile, Theme, Avatars, Queue, Input, Prompts, Replies, Updates, Thumbnails folded into Replies and Layout gone to the Layout tab; ten from 2026-12-04, the user's picks; five runs from 2026-10-01, the user's call: who and where, the input line, the transcript, the screen, the outside apps; Interface › Message history under Command typo intercept, 2026-09-25; Mouse in menus gone, 2026-09-21; Draft editor last, 2026-09-19; Show toolbar after Show working directory, 2026-09-21) (the six web rows moved to the Web tab and the two /tree rows to Files, 2026-09-15; Interface › Show markdown and Paste preview lines, 2026-09-16; the @-mention folder mode to Files, 2026-09-17; the two line switches, Welcome splash, then Show working directory last, and the queue's two rows under Working directory, 2026-09-18), padded to the tab's own column (28 since 2026-12-05), nothing of the other tabs.
        string cwd = SettingsMenu.DefaultWorkingDirectoryLabel(_settings.ProfileDirectory);
        Assert.StartsWith("(", cwd);
        Assert.EndsWith(@"/profiles/neon/files)", cwd);
        // The rows and the footer, then blank rows to the tallest tab's height (Common since its Ralph loop run, 2026-10-18), then the rule.
        Assert.Matches(new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(Rule(240) + "\n" + Head(SettingsTab.Interface) + "\n \n" + MenuLayout.Heading("Workspace", 240) + "\n▸ Profile                      neon (" + _settings.ProfileDirectory + ")\n  Working directory (cwd)      " + cwd + "\n  Memory mode                  read-only\n  \n" + MenuLayout.Heading("Theme", 240) + "\n  Theme                        cyberpunk\n  Themed background            on\n  Themed external windows      on\n  Gradient rules               on\n  Welcome splash               image\n  Model avatar                 🤖 robot\n  User avatar                  🙊 speak-no-evil monkey\n  \n" + MenuLayout.Heading("Input", 240) + "\n  Message history              on\n  Command typo intercept       on\n  Show /exit in autocomplete   off\n  Input ghost                  on\n  Clear button                 on\n  Emoji picker                 off\n  MIDI input                   off\n  \n" + MenuLayout.Heading("Queue", 240) + "\n  Queue mode                   automatic\n  Queue cancel mode            hold\n  \n" + MenuLayout.Heading("Transcript", 240) + "\n  User line style              bold\n  Paste preview lines          25 lines\n  Show markdown                on\n  Show thinking                off\n  Show command output          off\n  Show thumbnails              small\n  Reply footer                 off\n  Web footer                   off\n  \n" + MenuLayout.Heading("Folding", 240) + "\n  Tool collapse count          2 lines\n  Code collapse count          20 lines\n  \n" + MenuLayout.Heading("Diffs", 240) + "\n  Show file diffs              on\n  Edit diff max lines          10 lines\n  Diff collapse count          10 lines\n  \n" + MenuLayout.Heading("Updates", 240) + "\n  Check for updates at start   on\n" + MenuLayout.Footer(SettingsField.Profile, 240)) + "(?: *\\n)*" + System.Text.RegularExpressions.Regex.Escape(Rule(240) + "\n" + SettingsMenu.SettingsTabKeys + "\n")), Output);
        Assert.DoesNotContain("File › Tree max entries", Output);   // the Files tab's since 2026-09-15
        Assert.DoesNotContain("Model › Server", Output);
        Assert.False(pane.OverlayOpen);
        Assert.EndsWith(Rule(240) + "\n› \n" + Rule(240) + "\nidle", Output);
        Assert.Equal(0, pane.FlowRow);   // nothing reached the transcript
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_EveryTab_ShowsItsRowsInOrder()
    {
        var (menu, pane) = PaneMenu();
        Push(Enumerable.Repeat(Keys.Right, 16).Append(Keys.Escape).ToArray());   // every tab (sixteen since Voice, 2026-12-29; seventeen since Mentions, 2026-12-28; sixteen since Frontier's Gemini and OpenRouter, 2026-12-11), the arrows walking the Client group's tabs first since later on 2026-10-10 (LLM among them since 2026-12-06, then Local's, Frontier's and Agents') (fourteen to reach STT since the Toolbars tab, 2026-11-21; thirteen since the Automation tab, 2026-10-21; twelve since the Web UI tab, 2026-10-14; eleven until then; Advisors before Voice since later still); the Servers and Voice groups' tabs in turn since 2026-10-10 (Common and Http for LLM later that day); until then LLM, Embedded (Tab; LLM second since 2026-10-04), then Docker, Anthropic, OpenAI (2026-10-03), TTS, STT, Sessions; until 2026-10-04 Embedded, Docker (Tab), then Claude, OpenAI, LLM, TTS, STT, Sessions (Docker since 2026-10-02) (the user's order, 2026-09-29; the three tool tabs left for /tools on 2026-09-19, the Skills tab for /skills later that day)

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        // Each tab under the strip, padded to its own column (26, 26, 32, 19, 26; Common 32 until its plan, Ralph and audit rows went to Automation, 2026-10-21), the whole tab in view, nothing of another tab on it.
        // Every tab headed since later on 2026-10-10 (the user's ask), Sessions' save thinking up in the Saving run.
        AssertTabEnds("\n \n" + MenuLayout.Heading("Saving", 120) + "\n▸ Session logging              on\n  Save thinking                off\n  Retention                    forever\n  \n" + MenuLayout.Heading("Titles", 120) + "\n  Naming mode                  model-written\n  Show name                    all\n  Tab title                    profile\n  \n" + MenuLayout.Heading("Private", 120) + "\n  Private at start             off\n  Private pictures             ask\n  Private deletes              ask\n  Private learning             off\n", 120);   // padded to 26 since its Search tool rows went to /tools › Core › Sessions (2026-11-21; 28 until then)
        // The Web UI tab (2026-10-14, the user's ask): the switch, the port and the reach under Server; since 2026-10-16 (the user's ask) what the
        // page may do under Guardrails and which tabs it shows under Tabs ("The page" held both until then); the connection details off since then; the bot check control on under them since 2026-10-17; the reach local since 2026-11-08.
        AssertTabEnds("\n \n" + MenuLayout.Heading("Server", 120) + "\n▸ Web UI                       off\n  Port                         8765\n  Reach                        local\n  HTTPS address                auto\n  Sign-in mode                 one-time-link\n  \n" + MenuLayout.Heading("Guardrails", 120) + "\n  Commands                     off\n  Connection notes             off\n  Bot check                    off\n  \n" + MenuLayout.Heading("Page", 120) + "\n  Theme                        on\n  Chat                         on\n  Voice                        off\n  Home                         off\n  Shopping                     off\n  Video                        off\n", 120);
        // The Layout tab (Toolbars from 2026-11-21, the user's ask and headings, until 2026-12-05): Chat's Layout rows first since then, in screen order (the user's pick):
        // Header, Menus, Bars, Order, padded to Working directory in header (27) and the gap (Performance bar's 15 until then).
        AssertTabEnds("\n \n" + MenuLayout.Heading("Header", 120) + "\n▸ Show header                  on\n  Working directory in header  off\n  \n" + MenuLayout.Heading("Menus", 120) + "\n  Menus max height             full\n  \n" + MenuLayout.Heading("Bars", 120) + "\n  Hints bar                    auto\n  Status bar                   default\n  Tool bar                     20 of 52\n  Performance bar              CPU, RAM, GPU, " + Perf.PerfText.VramLabel + ", CTX, TOKS, TTFT · led\n  Home bar                     off\n  \n" + MenuLayout.Heading("Order", 120) + "\n  Toolbar order                default\n", 120);
        // The Mentions tab (2026-12-28, the user's ask): every mention's switch in one place, @'s own first, padded to the Client group's column (29).
        AssertTabEnds("\n \n" + MenuLayout.Heading("Autocomplete", 120) + "\n▸ @ files                      on\n  @ folder pick                remain\n  # skills                     on\n  $ tools                      on\n  % databases                  on\n  ^ UNC shares                 on\n  * ComfyUI workflows          on\n", 120);
        // The Common tab (2026-10-10, the user's call; the Model tab before): whole names, no row starting "Common ", in the Model tab's five runs (2026-10-01, the user's call).
        AssertTabEnds("\n \n" + MenuLayout.Heading("Connection", 120) + "\n▸ One local model              on\n  Server                       (not set; your saved servers)\n  Model ID                     (first listed)\n  Reasoning                    none\n  \n" + MenuLayout.Heading("Tools and limits", 120) + "\n  Offer tools                  on\n  Max tool iterations          10,000 round trips\n  Request timeout              3,600 seconds\n  Turn timeout                 21,600 seconds\n  \n" + MenuLayout.Heading("Context", 120) + "\n  Context length               (from the server)\n  Mid-turn usage               last-known\n  Turns kept                   auto\n  Preserve thinking            off\n  Auto compact                 90 %\n  Compact end-turn             summary\n  Compact mid-turn             compact\n  Compact keep recent          2 turns\n  Compact show summary         off\n  \n" + MenuLayout.Heading("Pictures and verbs", 120) + "\n  Max images                   20 pictures\n  Max images size              24 MB\n  Fun verbs                    off\n", 120);
        // Endpoints and Sampling (2026-12-18, the user's asks and mockups; Common until 2026-12-30; one Self-hosted tab in three runs until then).
        AssertTabEnds("\n \n" + MenuLayout.Heading("OpenAI-compatible servers", 120) + "\n▸ Saved servers              1: 127.0.0.1:1234\n", 120);
        AssertTabEnds("\n \n" + MenuLayout.Heading("All local servers", 120) + "\n▸ Your values                (server defaults)\n  Model cards                on\n", 120);
        // The Plans tab (Automation from 2026-10-21, the user's ask, until 2026-12-05): the gap review, code audits, the shared row and the Ralph loop (the
        // user's order since 2026-12-05), off Common, padded to 29 (28 until Plans › Low keeps streak, 2026-11-17; 32 until the rows lost "LLM " later on 2026-10-21).
        AssertTabEnds("\n \n" + MenuLayout.Heading("Plan", 120) + "\n▸ Plan size limit          20,000 characters\n  \n" + MenuLayout.Heading("Gap review", 120) + "\n  Max passes               5 passes\n  Clean streak             1 pass\n  Ask user                 on\n  Stop tone                silent\n  \n" + MenuLayout.Heading("Code audit", 120) + "\n  Max passes               5 passes\n  Clean streak             1 pass\n  Low keeps streak         off\n  Ask user                 on\n  Focus                    all\n  Web research             off\n  Pass tool calls          40 tool calls\n  Stop tone                silent\n  \n" + MenuLayout.Heading("Gap reviews and code audits", 120) + "\n  Confirm focus by change  off\n  \n" + MenuLayout.Heading("Ralph loop", 120) + "\n  Reviewer                 any\n  Checkpoint               off\n  Max passes               auto (3 a step)\n  Max step passes          4 passes\n  Check timeout            600 seconds\n  Token budget             no budget\n  Stop tone                silent\n", 120);
        AssertTabEnds("\n \n" + MenuLayout.Heading("Text-to-speech", 120) + "\n▸ Output                       on\n  Source                       http\n  URL                          http://localhost:8880/v1\n  \n" + MenuLayout.Heading("Voices", 120) + "\n  Voice preview                on\n  Voice preset                 neon\n  Voice                        af_heart\n  Voice 2                      am_eric\n  Voice mix                    80 % / 20 %\n  Speed                        1.2\n  \n" + MenuLayout.Heading("Speech-to-text", 120) + "\n  Input                        off\n  Destination                  chat\n  Push-to-talk key             F4\n  Whisper model                ggml-base.en.bin\n  \n" + MenuLayout.Heading("Wake word", 120) + "\n  Wake                         off\n  Wake phrase                  hey neon\n  Vosk model                   vosk-model-small-en-us-0.15\n  \n" + MenuLayout.Heading("Interruptions", 120) + "\n  Interrupt                    off\n  Interrupt echo guard         100 %\n  Interrupt hold               200 ms\n", 120);
        Assert.DoesNotContain("Ask repeat guard", Output);   // /tools' Ask tab since 2026-09-19 ("Ask user" is Plans' own row too since 2026-12-12)
        Assert.DoesNotMatch(@"\n[▸ ] File tools ", Output);   // the row; @ files' own description names it (2026-12-28)
        Assert.DoesNotContain("Web tools", Output);
        Assert.DoesNotContain("Agent skills", Output);   // /skills' Options tab since 2026-09-19
        Assert.DoesNotMatch(@"[ ▲]▼ \d+–\d+ of \d+", Output);
        Assert.Equal(0, pane.FlowRow);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_AToggle_SavesOntoTheStatusLine_NotTheTranscript()
    {
        var (menu, pane) = PaneMenu();
        _overrides[SettingsField.TtsOutput] = "X";
        GoTo(SettingsTab.Voice);                // the TTS tab, its first row
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off page (2026-09-17): on under the cursor, off picked

        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.TtsOutput);
        // The on/off page under the breadcrumb: the saved value on the cursor, each row with its sentence.
        Assert.Contains("\n" + Titled(GroupBreadcrumb(SettingsTab.Voice, "TTS output")) + "\n \n▸ on  " + SettingsMenu.ToggleDescribe(SettingsField.TtsOutput, true) + "\n  off " + SettingsMenu.ToggleDescribe(SettingsField.TtsOutput, false) + "\n", Output);
        // The status under the strip: the saved notice and the override warning, the tab's list under them with the cursor kept.
        Assert.Contains("\n" + Head(SettingsTab.Voice) + "\n \n  · TTS output: off\n  ! " + SettingsMenu.OverrideNotice("X") + "\n \n" + MenuLayout.Heading("Text-to-speech", 120) + "\n▸ Output                       off  (overridden by X)\n  Source", Output);
        Assert.Equal(0, pane.FlowRow);
        pane.Dispose();
    }

    /// <summary>The × at the strip's right edge (2026-09-18): on a nested page it is one level back — the list again, unchanged — and on the list it closes the pane.</summary>
    [Fact]
    public async Task OnThePane_TheCloseGlyph_BacksOutOfAPage_AndClosesTheList()
    {
        _console.Profile.Width = 240;
        _settings.Update(d => d.MemoryMode = MemoryMode.ReadWrite);   // the walk counts from read-write (read-only the default since 2026-11-20)
        var (menu, pane, input) = ClickablePaneMenu(cursorTop: 100);
        input.PushClick(4, 106);                 // Memory mode (a double-click; right under Working directory since 2026-10-01, the queue's two rows above it from 2026-09-18; the section heading over Profile since 2026-10-04; Avatar under Profile from 2026-10-10, under Memory mode since 2026-10-11; Client's second strip over it later on 2026-10-10)
        input.PushClick(4, 106);
        input.PushClick(238, 100);               // the × on the mode page: back to the list
        input.PushClick(239, 100);               // the × on the list: closed
        input.Push(Keys.Escape);                 // never read

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("read-write", _settings.Current.MemoryMode);
        Assert.Contains("\n" + Titled(GroupBreadcrumb(SettingsTab.Interface, "Memory mode")) + "\n \n▸ read-write  ", Output);
        Assert.Contains("\n" + Head(SettingsTab.Interface) + "\n \n", Output);
        Assert.False(pane.OverlayOpen);
        Assert.True(input.IsAvailable);
        pane.Dispose();
    }

    /// <summary>The user's example (2026-09-18): a double-click on Chat's (General's until 2026-10-10) Memory row opens its page as Enter would, a double-click on a choice picks it (Memory mode's read-only since 2026-10-04).</summary>
    [Fact]
    public async Task OnThePane_ADoubleClickOnARow_OpensItsPage_AndOneOnAChoice_PicksIt()
    {
        _console.Profile.Width = 240;
        _settings.Update(d => d.MemoryMode = MemoryMode.ReadWrite);   // the walk counts from read-write (read-only the default since 2026-11-20)
        var (menu, pane, input) = ClickablePaneMenu(cursorTop: 100);
        input.PushClick(4, 106);                 // Memory mode: strip 100, Client's second strip 101 (later on 2026-10-10), spacer 102, the Who and where heading 103 (2026-10-04), Profile 104, Working directory 105 (Avatar between them from 2026-10-10, under Memory mode since 2026-10-11; New profile mode before it until later on 2026-10-10) (under it since 2026-10-01, the queue's two rows before)
        input.PushClick(4, 106);
        input.PushClick(4, 103);                 // read-only: breadcrumb 100, spacer 101, read-write 102
        input.PushClick(6, 103);
        input.Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("read-only", _settings.Current.MemoryMode);
        Assert.Contains("\n" + Titled(GroupBreadcrumb(SettingsTab.Interface, "Memory mode")) + "\n \n▸ read-write  " + MemoryMode.Describe("read-write") + "\n  read-only   " + MemoryMode.Describe("read-only") + "\n", Output);
        PaneMessage.AssertOnRule(Output, "Memory mode: read-only", "\n" + Head(SettingsTab.Interface) + "\n \n" + MenuLayout.Heading("Workspace", 240) + "\n  Profile                      neon (");
        Assert.Contains("\n▸ Memory mode                  read-only\n", Output);
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    /// <summary>Two clicks on the transcript under a nested page (Memory's on/off under the list, later on 2026-09-18) close the whole settings menu at once: nothing saved, no list redrawn, the ESC left unread; a single one does nothing.</summary>
    [Fact]
    public async Task OnThePane_TwoClicksOffThePane_UnderANestedPage_CloseTheWholeMenu()
    {
        _console.Profile.Width = 240;
        _settings.Update(d => d.MemoryMode = MemoryMode.ReadWrite);   // the walk counts from read-write (read-only the default since 2026-11-20)
        var (menu, pane, input) = ClickablePaneMenu(cursorTop: 100);
        input.PushClick(4, 106);                 // Memory mode (see the double-click test for the rows)
        input.PushClick(4, 106);
        input.PushClick(4, 50);                  // the transcript under the mode page: a first
        input.Push(Keys.Down);                   // a key ends the pair: read-only under the cursor, nothing picked
        input.PushClick(4, 50);                  // a first again
        input.PushClick(60, 50);                 // the pair: every level closes
        input.Push(Keys.Escape);                 // never read

        int mark = Output.Length;
        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("read-write", _settings.Current.MemoryMode);
        Assert.False(pane.OverlayOpen);
        Assert.False(pane.Dismissed);
        Assert.True(input.IsAvailable);
        // Nothing after the page's draw: the unwinding drew no list.
        int page = Output.LastIndexOf(Titled(GroupBreadcrumb(SettingsTab.Interface, "Memory mode")), StringComparison.Ordinal);
        Assert.True(page > mark);
        Assert.DoesNotContain(Titled(Strip), Output[page..]);
        Assert.Equal(0, pane.FlowRow);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_MidTurn_TheReconnectingRows_AreRefused_AndTheOthersEdit()
    {
        _settings.Update(d => d.MemoryMode = MemoryMode.ReadWrite);   // the walk counts from read-write (read-only the default since 2026-11-20)
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter);                       // Profile: refused
        Push(Keys.Down, Keys.Enter);            // Working directory: refused (right under Profile since 2026-10-11; past Avatar from 2026-10-10)
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter);   // Memory mode (right under Working directory since 2026-10-01): a Chat picker, its page opens, read-only picked, saved
        GoFrom(SettingsTab.Interface, SettingsTab.Llm); Push(Keys.Down, Keys.Enter);   // Server, under One local model since 2026-12-12 (the Model tab's first row until then (Common 2026-10-10 to 2026-12-05): refused; Client's second since 2026-12-06, so first in the walk (last until then)
        GoFrom(SettingsTab.Llm, SettingsTab.Voice); Push(Keys.Enter);   // TTS output: refused (under Client since 2026-12-05)
        Down(9); Push(Keys.Enter);              // STT input: refused (on the same tab since 2026-12-29)
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None, midTurn: true));

        Assert.Equal("read-only", _settings.Current.MemoryMode);
        Assert.True(_settings.Current.TtsOutput);
        Assert.False(_settings.Current.SttInput);
        // The refusal on the status line under the strip (a redraw repeats it, so no count), the toggle's own line too.
        PaneMessage.AssertOnRule(Output, SettingsMenu.NotWhileReplyRunsNotice, "\n" + Head(SettingsTab.Interface) + "\n \n" + MenuLayout.Heading("Workspace", 120) + "\n▸ Profile");
        PaneMessage.AssertOnRule(Output, SettingsMenu.NotWhileReplyRunsNotice, " \n" + MenuLayout.Heading("Text-to-speech", 120) + "\n▸ Output");
        Assert.Contains("\n" + MenuLayout.Heading("Speech-to-text", 120) + "\n▸ Input", Output);   // the same tab's third run since 2026-12-29
        PaneMessage.AssertOnRule(Output, "Memory mode: read-only", whole: false);
        Assert.DoesNotContain(SettingsMenu.ProfileTitle + "\n", Output);
        Assert.Equal(0, pane.FlowRow);
        pane.Dispose();
    }

    [Fact]
    public void RefusedMidTurn_IsTheProfile_TheSandbox_EveryReconnectingRow_AndTheToolsFlip()
    {
        foreach (var field in Enum.GetValues<SettingsField>())
        {
            bool expected = field is SettingsField.Profile or SettingsField.WorkingDirectory or SettingsField.LlmOfferTools or SettingsField.Theme
                || SettingsMenu.IsLlmField(field) || SettingsMenu.IsTtsField(field) || SettingsMenu.IsVoiceField(field) || SettingsMenu.IsMcpField(field)
                || SettingsMenu.IsWebUiField(field)   // the Web UI's rows (2026-10-14): a reply's hand-over would drop the restart
                || field == SettingsField.WebUiVoice   // it loads or drops the voice models (2026-11-13, the webui-voice plan)
                || field == SettingsField.WebUiChatControls   // so does the Chat tab's row (2026-11-14, the review's #43)
                || field is SettingsField.ShellIsolation or SettingsField.ShellIsolationNetwork or SettingsField.ShellIsolationHosts or SettingsField.ShellIsolationReadFolders;   // 2026-11-30: a running isolated command keeps its grants
            Assert.Equal(expected, SettingsMenu.RefusedMidTurn(field));
        }

        // The MCP master switch reconnects (2026-09-20), so it is refused; the timeout is read at the next connect.
        Assert.True(SettingsMenu.IsMcpField(SettingsField.McpServers));
        Assert.False(SettingsMenu.IsMcpField(SettingsField.McpConnectTimeoutSeconds));
        Assert.True(SettingsMenu.RefusedMidTurn(SettingsField.McpServers));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.McpConnectTimeoutSeconds));

        Assert.True(SettingsMenu.RefusedMidTurn(SettingsField.LlmUrl));
        Assert.True(SettingsMenu.RefusedMidTurn(SettingsField.TtsVoice));
        Assert.True(SettingsMenu.RefusedMidTurn(SettingsField.SttPushToTalkKey));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.LlmCompactType));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.LlmMaxToolIterations));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.TtsVoicePreview));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.MemoryMode));
    }

    /// <summary>A question of several lines keeps each on its own row (2026-12-16, the user's screenshot: <c>/clear pictures</c>' folders ran into one paragraph).</summary>
    [Fact]
    public async Task OnThePane_AQuestionOfSeveralLines_KeepsItsRows()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Escape);
        Assert.False(await menu.ConfirmAsync("Delete 3 pictures?\n2 in comfy_images\n1 in pasted_images", CancellationToken.None));
        Assert.Contains("\n2 in comfy_images\n1 in pasted_images\n", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_Confirm_OpensOnNo_DownEnterIsYes_EnterAndEscAreNo()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Enter);
        Assert.True(await menu.ConfirmAsync("💾 Forget 2 memories?", CancellationToken.None));
        Assert.Contains("\n" + Titled("💾 Forget 2 memories?") + "\n \n▸ No\n  Yes\n" + Rule(120) + "\n" + SettingsMenu.ConfirmKeys + "\n", Output);
        Assert.Contains("\n  No\n▸ Yes\n", Output);
        Assert.False(pane.OverlayOpen);

        Push(Keys.Enter);
        Assert.False(await menu.ConfirmAsync("💾 Forget 2 memories?", CancellationToken.None));
        Push(Keys.Escape);
        Assert.False(await menu.ConfirmAsync("💾 Forget 2 memories?", CancellationToken.None));
        Assert.False(pane.OverlayOpen);
        Assert.Equal(0, pane.FlowRow);
        pane.Dispose();
    }

    [Fact]
    public async Task Confirm_WithoutThePane_IsAPrompt_OnNo()
    {
        Push(Keys.Enter);
        Assert.False(await _menu.ConfirmAsync("Empty the trash?", CancellationToken.None));
        Assert.Contains(SettingsMenu.PromptTitle("Empty the trash?", SettingsMenu.ConfirmKeys), Output);
        Assert.Contains("No", Output);
        Assert.Contains("Yes", Output);

        Push(Keys.Down, Keys.Enter);
        Assert.True(await _menu.ConfirmAsync("Empty the trash?", CancellationToken.None));
        Assert.Equal(new[] { "No", "Yes" }, SettingsMenu.ConfirmRows);
        Assert.Equal(new Dictionary<char, int> { ['n'] = 0, ['y'] = 1 }, SettingsMenu.ConfirmHotkeys);
    }

    [Fact]
    public async Task OnThePane_Confirm_YAndNMoveTheCursor_EnterStillPicks_EscIsStillNo()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('y'), Keys.Enter);
        Assert.True(await menu.ConfirmAsync("💾 Forget 2 memories?", CancellationToken.None));
        Assert.Contains("\n  No\n▸ Yes\n", Output);

        _console.Clear();
        Push(Keys.Char('Y'), Keys.Char('n'), Keys.Enter);
        Assert.False(await menu.ConfirmAsync("💾 Forget 2 memories?", CancellationToken.None));
        Assert.Contains("\n  No\n▸ Yes\n", Output);
        Assert.Contains("\n▸ No\n  Yes\n", Output);

        _console.Clear();
        Push(Keys.Char('y'), Keys.Escape);
        Assert.False(await menu.ConfirmAsync("💾 Forget 2 memories?", CancellationToken.None));
        Assert.Contains("\n  No\n▸ Yes\n", Output);

        Push(Keys.Char('x'), Keys.Enter);
        Assert.False(await menu.ConfirmAsync("💾 Forget 2 memories?", CancellationToken.None));
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_ATypedEdit_RunsUnderTheList_EnterSaves_OneEscKeeps()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Llm); Push(Keys.Down, Keys.Down); // the Model tab (Common 2026-10-10 to 2026-12-05), its third row (One local model and the URL above it since 2026-12-12; the second until then)
        Push(Keys.Enter);                       // Model › Model ID: the slot opens empty (first listed)
        _console.Input.PushText("qwen3");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // again, pre-filled with qwen3
        _console.Input.PushText("-typo");
        Push(Keys.Escape);                      // one ESC: back to the list, qwen3 kept
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("qwen3", _settings.Current.LlmModel);
        // The edit: the tab's list under its strip with the row marked, the slot under it, the edit keys in the hint row.
        Assert.Contains("\n" + Head(SettingsTab.Llm) + "\n \n" + MenuLayout.Heading("Connection", 120) + "\n  One local model              on\n  Server                       (not set; your saved servers)\n▸ Model ID                     (first listed)\n", Output);
        Assert.Contains("\n› \n" + Rule(120) + "\n" + SettingsMenu.EditKeys, Output);
        Assert.Contains("qwen3-typo", Output);
        // The results on the status line, never as a › line or a notice in the flow.
        PaneMessage.AssertOnRule(Output, "🖥️ Model ID: qwen3", "\n" + Head(SettingsTab.Llm) + "\n \n");
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);   // Esc says nothing (2026-12-20)
        Assert.DoesNotContain("› qwen3", Output);
        Assert.Equal(0, pane.FlowRow);
        pane.Dispose();
    }

    /// <summary>The field report of 2026-09-13: after a typed edit, ESC out of the pane left its top rule and title on the screen.</summary>
    [Fact]
    public async Task OnThePane_AfterATypedEdit_EscLeavesNothingOfThePaneBehind()
    {
        _console.EmitAnsiSequences();
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice, SettingsField.SttWakePhrase);
        Push(Keys.Enter);                       // Wake phrase, pre-filled
        _console.Input.PushText(" there");
        Push(Keys.Enter);                       // saved: the list again
        Push(Keys.Escape);                      // closed

        Assert.Equal(SettingsChanges.Voice, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("hey neon there", _settings.Current.SttWakePhrase);
        Assert.False(pane.OverlayOpen);
        // Nothing is in the flow, so every lift (cursor up, erase to the end of the screen) must land on
        // row 0 — whatever shape the pane had before it. A lift from the wrong row leaves rows behind.
        AssertEveryEraseStartsAtRow(Output, 0, height: 40);
        pane.Dispose();
    }

    /// <summary>
    /// Replays the cursor rows of an ANSI stream — line feeds, <c>ESC[nA</c>, <c>ESC[nB</c> — and asserts
    /// that every <c>ESC[J</c> (the pane's lift) is issued on <paramref name="row"/>.
    /// </summary>
    private static void AssertEveryEraseStartsAtRow(string output, int row, int height)
    {
        int cursor = 0;
        int erases = 0;
        for (int i = 0; i < output.Length; i++)
        {
            char c = output[i];
            if (c == '\n')
            {
                cursor = Math.Min(cursor + 1, height - 1);
                continue;
            }

            if (c != '\e' || i + 1 >= output.Length || output[i + 1] != '[')
            {
                continue;
            }

            int j = i + 2;
            while (j < output.Length && (char.IsDigit(output[j]) || output[j] == ';' || output[j] == '?'))
            {
                j++;
            }

            if (j >= output.Length)
            {
                break;
            }

            string arg = output[(i + 2)..j];
            int n = arg.Length == 0 ? 1 : int.TryParse(arg, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;
            switch (output[j])
            {
                case 'A': cursor = Math.Max(0, cursor - n); break;
                case 'B': cursor = Math.Min(height - 1, cursor + n); break;
                case 'J':
                    erases++;
                    Assert.True(cursor == row, $"erase #{erases} at index {i} started on row {cursor}, expected {row}");
                    break;
            }

            i = j;
        }

        Assert.True(erases > 0, "no erase at all");
    }

    [Fact]
    public async Task OnThePane_ABadValue_IsAnErrorOnTheStatusLine_WithTheCursorOnTheRow()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice, SettingsField.TtsSpeed);
        Push(Keys.Enter);                                // TTS speed, pre-filled "1.2"
        Backspace(3);
        _console.Input.PushText("9");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(1.2, _settings.Current.TtsSpeed);
        PaneMessage.AssertOnRule(Output, "✗ TTS speed " + SettingsMenu.TtsSpeedRangeError + "; keeping 1.2.", "\n" + Head(SettingsTab.Voice) + "\n \n");
        string afterError = Output[Output.IndexOf("✗ TTS speed", StringComparison.Ordinal)..];
        Assert.Contains("\n  Voice mix                    80 % / 20 %\n▸ Speed                        1.2\n", afterError.Split(Rule(120))[0]);
        Assert.Equal(0, pane.FlowRow);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheProfileRow_IsASecondLevel_AndEscReturnsToTheList()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        _console.Profile.Width = 240;   // the profile row carries its directory (a temp path here)
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter);                       // Profile
        Push(Keys.Down, Keys.Escape);           // back to the settings list
        Push(Keys.Escape);                      // closed

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(Profiles.DefaultName, _settings.ProfileName);
        // The picker held at the Chat tab's height (2026-10-14): blank rows under the two names, the title on the tab strip's row; the add
        // row on top and a rule under it since 2026-11-24 (the user's ask), the cursor still opening on the loaded profile.
        Assert.Matches(new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(Rule(240) + "\n" + Titled(Breadcrumb("Profile")) + "\n \n  " + ProfileText.AddProfileRow + "\n")
            + " *─+ *\\n" + System.Text.RegularExpressions.Regex.Escape("▸ 🤖 neon\n  🤖 work\n") + "\n*" + System.Text.RegularExpressions.Regex.Escape(Rule(240))), Output);
        Assert.Contains(Rule(240) + "\n" + SettingsMenu.SwitchKeys + "\n", Output);
        Assert.Contains("\n" + Head(SettingsTab.Interface) + "\n \n" + MenuLayout.Heading("Workspace", 240) + "\n▸ Profile                      neon (", Output);
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    /// <summary>
    /// The model picker A to Z (2026-10-03, the user's ask), case folded, whatever order the server listed them in; the cursor
    /// opens on the model in use, or with none on the one the server lists first (its default).
    /// </summary>
    [Fact]
    public async Task OnThePane_TheModelPicker_IsAToZ_TheCursorOnTheModelInUse()
    {
        var (menu, pane) = PaneMenu();
        var listed = new ProbeResult(true, new[] { "zeta", "Beta", "alpha", "gamma" }, "4 chat models");
        Push(Keys.Escape);
        Assert.False(await menu.PickModelFromListAsync(listed, "gamma", CancellationToken.None));
        Assert.Contains("\n \n  alpha\n  Beta\n▸ gamma\n  zeta\n", Output);

        Push(Keys.Enter);
        Assert.True(await menu.PickModelFromListAsync(listed, "", CancellationToken.None));
        Assert.Equal("zeta", _settings.Current.LlmModel);   // none in use: the cursor on the server's first

        Assert.Equal(["a", "B", "b", "c"], SettingsMenu.ModelOrder(["c", "b", "B", "a"]));
        pane.Dispose();
    }

    /// <summary>
    /// The model picker's type-to-filter (2026-10-03, the user's ask: as <c>/tools</c>' Offered tab): typed text narrows the
    /// rows to the ids holding it, case folded, the caption counting them and the hint naming Backspace and ESC; Enter takes
    /// the first left; Enter on the no-match row does nothing; the first ESC clears the text, the next keeps the model.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheModelPicker_FiltersAsItIsTyped()
    {
        var (menu, pane) = PaneMenu();
        var listed = new ProbeResult(true, new[] { "gpt-5", "claude-haiku", "claude-sonnet", "gemma" }, "4 chat models");
        Push([.. "SON".Select(Keys.Char), Keys.Enter]);
        Assert.True(await menu.PickModelFromListAsync(listed, "gemma", CancellationToken.None));
        Assert.Equal("claude-sonnet", _settings.Current.LlmModel);
        Assert.Contains(MenuFilter.Caption("SON", 1, 4), Output);
        Assert.Contains(MenuFilter.Hint(SettingsMenu.ModelKeys, "SON"), Output);

        Push([.. "zz".Select(Keys.Char), Keys.Enter, Keys.Escape, Keys.Escape]);
        Assert.False(await menu.PickModelFromListAsync(listed, "gemma", CancellationToken.None));
        Assert.Equal("claude-sonnet", _settings.Current.LlmModel);
        Assert.Contains(MenuFilter.NoMatchNameLine("zz"), Output);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
        Assert.False(pane.OverlayOpen);

        Assert.Equal("Enter = choose · type = filter · Esc = keep", SettingsMenu.ModelKeys);
        Assert.Equal("Enter = choose · Backspace = erase · Esc = clear filter", MenuFilter.Hint(SettingsMenu.ModelKeys, "x"));
        Assert.Equal("Nothing here has \"zz\" in its name.", MenuFilter.NoMatchNameLine("zz"));
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_ASingleLevelPicker_ClosesOnThePick_AndTheNoticeGoesToTheTranscript()
    {
        var (menu, pane) = PaneMenu();
        var listed = new ProbeResult(true, new[] { "a", "b" }, "2 chat models");
        Push(Keys.Down, Keys.Enter);

        Assert.True(await menu.PickModelFromListAsync(listed, "a", CancellationToken.None));

        Assert.Equal("b", _settings.Current.LlmModel);
        Assert.Contains(Rule(120) + "\n" + Titled(SettingsMenu.ModelTitle) + "\n \n▸ a\n  b\n" + MenuLayout.Footer(SettingsMenu.ModelFooter("a", inUse: true), 120) + Rule(120) + "\n" + SettingsMenu.ModelKeys + "\n", Output);   // the id whole under the list (2026-10-07)
        Assert.False(pane.OverlayOpen);
        Assert.Contains("  · 🖥️ Model ID: b\n", Output);
        Assert.Equal(1, pane.FlowRow);   // the notice is a transcript line, under no pane
        pane.Dispose();
    }

    // ── The voice preview ───────────────────────────────────────────────────

    /// <summary>The session as the screen has it after a connect with speech on: the fixture's saved URL, the fake server listing three voices.</summary>
    private async Task ConnectSpeechAsync()
    {
        await _speech.ConnectAsync(_settings.Current, null, CancellationToken.None);
        Assert.True(_speech.IsReady);
    }

    /// <summary>The preview phrase as <see cref="SentenceChunker"/> hands it to the synthesizer: two sentences, so two requests in the same voice at the same speed.</summary>
    private static (string Text, string Voice, double Speed)[] Preview(string voice, double speed) =>
        [.. PreviewSentences.Select(text => (text, voice, speed))];

    private static readonly string[] PreviewSentences = ["Hello.", "I am Neon, your friendly and concise terminal sidekick."];

    private async Task WaitForTheTailAsync()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (_speech.Playing is not null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.Null(_speech.Playing);
    }

    [Fact]
    public async Task OnThePane_TheVoicePicker_SpeaksTheRowTheCursorLandsOn_AndEnterSavesIt()
    {
        await ConnectSpeechAsync();
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // the TTS tab, TTS voice (its fifth row since 2026-09-16, sixth since 2026-09-27)
        Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Escape);             // af_heart → af_bella → bm_george

        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        await WaitForTheTailAsync();

        Assert.Equal("bm_george", _settings.Current.TtsVoice);
        // The row under the cursor spoke the phrase alone at the session's speed; af_bella may or may
        // not have reached the server before bm_george superseded it, so only the last is pinned.
        Assert.NotEmpty(_synth.Spoken);
        Assert.All(_synth.Spoken, s => { Assert.Contains(s.Text, PreviewSentences); Assert.Equal(1.2, s.Speed); });
        Assert.Equal("bm_george", _synth.Spoken[^1].Voice);
        Assert.DoesNotContain(_synth.Spoken, s => s.Voice == "af_heart");   // the opening row is not a move
        Assert.Contains("\n▸ Voice                        bm_george\n", Output);
        pane.Dispose();
    }

    [Fact]
    public void VoicePreset_IsDerived_TheMatchingPresetOrCustom()
    {
        var data = _settings.Current;   // the fresh profile's af_heart + am_eric, 80, 1.2 is the neon preset

        Assert.Equal("TTS voice preset", SettingsMenu.FieldName(SettingsField.TtsVoicePreset));
        Assert.Equal("neon", SettingsMenu.FieldValue(SettingsField.TtsVoicePreset, data, _settings.ProfileDirectory));
        _settings.Update(d => d.TtsVoice = "af_sky");
        Assert.Equal(SettingsMenu.CustomPreset, SettingsMenu.FieldValue(SettingsField.TtsVoicePreset, _settings.Current, _settings.ProfileDirectory));
        Assert.True(SettingsMenu.IsTtsField(SettingsField.TtsVoicePreset));
        Assert.True(SettingsMenu.RefusedMidTurn(SettingsField.TtsVoicePreset));
    }

    [Fact]
    public void VoicePreset_ThePickerRows_LineUpInColumns()
    {
        var rows = SettingsMenu.PresetRows([
            new VoicePreset("amanda", "af_bella", "af_nicole", 60, 1.2),
            new VoicePreset("jo", "bm_george", "", 100, 1.25),
            new VoicePreset("hunter", "am_adam", "am_michael", 100, 1.3),
        ]);

        Assert.Equal(
        [
            "amanda  af_bella   + af_nicole   60 % / 40 %  1.2",
            "jo      bm_george                             1.25",
            "hunter  am_adam    + am_michael  100 % / 0 %  1.3",
        ], rows);
    }

    [Fact]
    public async Task VoicePreset_IsRow11_APicker_WritingAllFour_AndATtsChange()
    {
        Down(10);
        Push(Keys.Enter);                        // TTS voice preset: the picker opens on neon, the second row
        Push(Keys.Down, Keys.Down, Keys.Enter);  // richard, hunter
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        var saved = _settings.Current;
        Assert.Equal(("am_adam", "am_michael", 70, 1.3), (saved.TtsVoice, saved.TtsVoice2, saved.TtsVoiceMix, saved.TtsSpeed));
        Assert.Contains("TTS voice preset: hunter · am_adam + am_michael · 70 % / 30 % · 1.3", Output);
        Assert.Equal("hunter", SettingsMenu.FieldValue(SettingsField.TtsVoicePreset, saved, _settings.ProfileDirectory));
    }

    [Fact]
    public async Task VoicePreset_EscapeKeepsTheFour_AndAnOverriddenOneIsWarnedAbout()
    {
        _settings.Update(d => d.TtsSpeed = 1.5);   // custom: the picker opens on the first row
        Down(10);
        Push(Keys.Enter, Keys.Escape, Keys.Escape);
        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(1.5, _settings.Current.TtsSpeed);
        Assert.Equal("af_heart", _settings.Current.TtsVoice);

        _overrides[SettingsField.TtsSpeed] = "NEONSIDEKICK_TTS_SPEED";
        Down(10);
        Push(Keys.Enter, Keys.Enter, Keys.Escape);   // amanda
        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(("af_bella", "af_nicole", 60, 1.2), (_settings.Current.TtsVoice, _settings.Current.TtsVoice2, _settings.Current.TtsVoiceMix, _settings.Current.TtsSpeed));
        Assert.Contains(SettingsMenu.OverrideNotice("NEONSIDEKICK_TTS_SPEED"), Output);
    }

    [Fact]
    public async Task OnThePane_ThePresetPicker_SpeaksTheHighlightedBlend_AtItsSpeed()
    {
        await ConnectSpeechAsync();
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // TTS voice preset, the TTS tab's fifth row, opening on neon
        Push(Keys.Down, Keys.Enter, Keys.Escape);                                    // richard

        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        await WaitForTheTailAsync();

        Assert.Equal("bm_george", _settings.Current.TtsVoice);
        Assert.Equal(Preview(VoiceMix.Spec("bm_george", "am_fenrir", 50), 1.2), _synth.Spoken);
        Assert.Contains("\n▸ Voice preset                 richard\n  Voice                        bm_george\n", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheVoice2Picker_SpeaksAVoiceAlone_AndTheNoneRowIsSilent()
    {
        await ConnectSpeechAsync();
        _settings.Update(d => d.TtsVoice2 = "");   // no second voice saved, so the picker opens on (none)
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // TTS voice 2, opening on (none)
        Push(Keys.Down, Keys.Enter, Keys.Escape);                                    // af_heart

        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        await WaitForTheTailAsync();

        Assert.Equal("af_heart", _settings.Current.TtsVoice2);
        Assert.Equal(Preview("af_heart", 1.2), _synth.Spoken);

        // Back onto (none): nothing is spoken for it, and the earlier preview is silenced.
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // opening on af_heart now
        Push(Keys.Down, Keys.Up, Keys.Escape);                                       // af_bella, then (none)
        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));
        await WaitForTheTailAsync();
        Assert.Equal("af_heart", _settings.Current.TtsVoice2);
        Assert.DoesNotContain(_synth.Spoken, s => s.Voice == SettingsMenu.NoSecondaryVoice);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheVoice2Picker_BackspaceJumpsToNone_EnterClearsIt_ThePrimaryPickerIgnoresIt()
    {
        _settings.Update(d => { d.TtsVoice = "af_heart"; d.TtsVoice2 = "af_bella"; });
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // TTS voice 2, opening on af_bella
        Push(Keys.Backspace, Keys.Enter, Keys.Escape);                               // (none)

        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("", _settings.Current.TtsVoice2);
        Assert.Contains("\n▸ (none)\n  af_heart\n", Output);
        Assert.Contains("\n" + SettingsMenu.NoneKeys + "\n", Output);
        Assert.Contains("TTS voice 2: (none)", Output);

        // The primary picker has no (none) row: Backspace is swallowed, Enter saves the row the cursor is on.
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);              // TTS voice, opening on af_heart
        Push(Keys.Backspace, Keys.Enter, Keys.Escape);
        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        Assert.Equal("af_heart", _settings.Current.TtsVoice);
        Assert.Contains("TTS voice: af_heart", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_ThePreviewIsSilent_WithTheToggleOff_OrSpeechOutputOff_AndThePickerStillWorks()
    {
        await ConnectSpeechAsync();
        _settings.Update(d => d.TtsVoicePreview = false);
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // TTS voice

        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("af_bella", _settings.Current.TtsVoice);
        Assert.Empty(_synth.Spoken);

        // The switch back on but TTS output off (as saved; the session still thinks it is on until the reconnect).
        _settings.Update(d => { d.TtsVoicePreview = true; d.TtsOutput = false; });
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // TTS voice
        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        Assert.Equal("bm_george", _settings.Current.TtsVoice);
        Assert.Empty(_synth.Spoken);
        Assert.Equal(3, _synth.ListCalls);   // the connect and the two pickers
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheVoicePreviewRow_IsUnderTheHttpUrl_AToggleWithNoReconnect()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the TTS tab's fourth row (2026-09-16); its page, off picked

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.TtsVoicePreview);
        PaneMessage.AssertOnRule(Output, "TTS voice preview: off", "\n" + Head(SettingsTab.Voice) + "\n \n");
        Assert.Contains("\n  URL                          http://localhost:8880/v1\n  \n" + MenuLayout.Heading("Voices", 120) + "\n▸ Voice preview                off\n  Voice preset                 neon\n  Voice                        af_heart\n", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheHttpUrl_CanBeCleared_AndReadsNotSet()
    {
        // Empty is allowed since 2026-10-05 (the default since); "cannot be empty" until then.
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Enter);   // the TTS tab's third row
        for (int i = 0; i < 30; i++)
        {
            Push(Keys.Backspace);
        }

        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("", _settings.Current.TtsHttpUrl);
        Assert.Contains("URL                          " + SettingsMenu.NoTtsUrlLabel + "\n", Output);
        Assert.DoesNotContain("cannot be empty", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task Voice_TheFlatListPicker_HasNoPreview()
    {
        await ConnectSpeechAsync();
        Down(11);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("af_bella", _settings.Current.TtsVoice);
        Assert.Empty(_synth.Spoken);
    }

    [Fact]
    public async Task OnThePane_TheMixRow_SpeaksTheBlendItSaved()
    {
        await ConnectSpeechAsync();
        _settings.Update(d => { d.TtsVoice2 = "af_sky"; d.TtsSpeed = 1.5; });   // the speed as the row says it, not the session's 1.2
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // TTS voice mix (%), "50" in the slot
        Backspace(2);
        _console.Input.PushText("70");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        await WaitForTheTailAsync();

        Assert.Equal(70, _settings.Current.TtsVoiceMix);
        Assert.Equal(Preview("af_heart(70)+af_sky(30)", 1.5), _synth.Spoken);
        PaneMessage.AssertOnRule(Output, "TTS voice mix: 70 % / 30 %", "\n" + Head(SettingsTab.Voice) + "\n \n");

        // No second voice: the blend is the primary alone, and that is what plays.
        _settings.Update(d => d.TtsVoice2 = "");
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // TTS voice mix (%)
        Backspace(2);
        _console.Input.PushText("30");
        Push(Keys.Enter, Keys.Escape);
        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        await WaitForTheTailAsync();
        Assert.Equal(Preview("af_heart", 1.5), _synth.Spoken.Skip(2));
        Assert.Equal(4, _synth.Spoken.Count);   // two previews, two sentences each
        Assert.Equal(1, _synth.ListCalls);   // the connect; a typed number consults no server
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheMixRow_IsSilent_WhenRefused_OrTheToggleIsOff()
    {
        await ConnectSpeechAsync();
        _settings.Update(d => d.TtsVoice2 = "af_sky");
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // TTS voice mix (%)
        Backspace(2);
        _console.Input.PushText("101");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(80, _settings.Current.TtsVoiceMix);
        PaneMessage.AssertOnRule(Output, "✗ TTS voice mix " + SettingsMenu.TtsVoiceMixRangeError + "; keeping 80.", "\n" + Head(SettingsTab.Voice) + "\n \n");
        Assert.Empty(_synth.Spoken);
        Assert.Null(_speech.Playing);

        _settings.Update(d => d.TtsVoicePreview = false);
        GoTo(SettingsTab.Voice); Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // TTS voice mix (%)
        Backspace(2);
        _console.Input.PushText("70");
        Push(Keys.Enter, Keys.Escape);
        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        Assert.Equal(70, _settings.Current.TtsVoiceMix);
        Assert.Empty(_synth.Spoken);
        Assert.Null(_speech.Playing);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheSpeedRow_SpeaksTheBlend_AtTheSpeedItSaved()
    {
        await ConnectSpeechAsync();
        _settings.Update(d => { d.TtsVoice2 = "af_sky"; d.TtsVoiceMix = 70; });
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice, SettingsField.TtsSpeed); Push(Keys.Enter);   // TTS speed (the tab's last row since 2026-09-16), "1.2" in the slot
        Backspace(3);
        _console.Input.PushText("1.4");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        await WaitForTheTailAsync();

        Assert.Equal(1.4, _settings.Current.TtsSpeed);
        Assert.Equal(Preview("af_heart(70)+af_sky(30)", 1.4), _synth.Spoken);
        PaneMessage.AssertOnRule(Output, "TTS speed: 1.4", "\n" + Head(SettingsTab.Voice) + "\n \n");
        Assert.Equal(1, _synth.ListCalls);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheSpeedRow_IsSilent_WhenRefused_OrTheToggleIsOff()
    {
        await ConnectSpeechAsync();
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice, SettingsField.TtsSpeed); Push(Keys.Enter);   // TTS speed
        Backspace(3);
        _console.Input.PushText("2.5");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(1.2, _settings.Current.TtsSpeed);
        PaneMessage.AssertOnRule(Output, "✗ TTS speed " + SettingsMenu.TtsSpeedRangeError + "; keeping 1.2.", "\n" + Head(SettingsTab.Voice) + "\n \n");
        Assert.Empty(_synth.Spoken);
        Assert.Null(_speech.Playing);

        _settings.Update(d => d.TtsVoicePreview = false);
        GoTo(SettingsTab.Voice, SettingsField.TtsSpeed); Push(Keys.Enter);   // TTS speed
        Backspace(3);
        _console.Input.PushText("1.4");
        Push(Keys.Enter, Keys.Escape);
        Assert.Equal(SettingsChanges.Tts, await menu.ShowAsync(CancellationToken.None));
        Assert.Equal(1.4, _settings.Current.TtsSpeed);
        Assert.Empty(_synth.Spoken);
        Assert.Null(_speech.Playing);
        pane.Dispose();
    }

    [Fact]
    public async Task TtsSpeed_TheFlatList_SpeaksTheBlendToo()
    {
        await ConnectSpeechAsync();
        Down(14);
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("0.5");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));
        await WaitForTheTailAsync();

        Assert.Equal(0.5, _settings.Current.TtsSpeed);
        Assert.Equal(Preview("af_heart(80)+am_eric(20)", 0.5), _synth.Spoken);   // the fresh profile's blend
    }

    [Fact]
    public async Task VoiceMix_TheFlatList_SpeaksTheBlendToo()
    {
        // A typed edit has no cursor hook to miss: the flat list previews the mix like the pane.
        await ConnectSpeechAsync();
        _settings.Update(d => d.TtsVoice2 = "af_sky");
        Down(13);
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("0");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.Tts, await _menu.ShowAsync(CancellationToken.None));
        await WaitForTheTailAsync();

        Assert.Equal(0, _settings.Current.TtsVoiceMix);
        Assert.Equal(Preview("af_sky", 1.2), _synth.Spoken);   // 0 = the second voice alone
    }

    [Fact]
    public async Task Toggle_TtsVoicePreview_IsRow43_NotATtsChange()
    {
        Down(42);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.TtsVoicePreview);
        Assert.Contains("  · TTS voice preview: off", Output);
    }

    // ── File tools / Web › Search method (2026-09-15) ─────────────────────

    [Fact]
    public async Task Toggle_FileTools_IsRow44_NoReconnect()
    {
        Down(43);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.FileTools);
        Assert.Contains("  · File tools: off", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task WebSearchMethod_IsRow45_APicker_NoReconnect()
    {
        Down(44);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // the picker opens on metasearch (the first row)
        Push(Keys.Down, Keys.Enter);                // searxng, the second row since the DuckDuckGo scrape went (2026-11-07)
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("searxng", _settings.Current.WebSearchMethod);
        Assert.Contains(Breadcrumb("Web › Search method"), Output);
        Assert.Contains("  · Search method: searxng", Output);
        Assert.Contains("built-in SearXNG port, no setup", Output);
        Assert.Contains("external SearXNG instance at Web › SearXNG URL", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    // ── The Ask tab (2026-09-15) ───────────────────────────────────────────

    [Fact]
    public async Task Toggle_AskUser_IsRow46_NoReconnect()
    {
        Down(45);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.AskUser);
        Assert.Contains("  · Ask user: off", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task AskMaxQuestions_IsRow47_Typed_NoReconnect_AndOutOfRangeIsRefused()
    {
        Down(46);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // Ask › Max questions shows "10"
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("0");
        Push(Keys.Enter);                           // refused
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("11");
        Push(Keys.Enter);                           // refused again
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("3");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(3, _settings.Current.AskMaxQuestions);
        Assert.Contains("Max questions " + SettingsMenu.AskMaxQuestionsRangeError + "; keeping 10.", Output);
        Assert.Contains("  · Max questions: 3 questions", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task AskMaxChoices_IsRow48_Typed_NoReconnect_AndOutOfRangeIsRefused()
    {
        Down(47);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // Ask › Max choices per question shows "10"
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("1");
        Push(Keys.Enter);                           // refused: a choice needs two
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("16");
        Push(Keys.Enter);                           // refused again
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("2");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(2, _settings.Current.AskMaxChoices);
        Assert.Contains("Max choices per question " + SettingsMenu.AskMaxChoicesRangeError + "; keeping 10.", Output);
        Assert.Contains("  · Max choices per question: 2 choices", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    // ── The Skills tab (2026-09-16) ─────────────────────────────────────────

    [Fact]
    public async Task Toggle_AgentSkills_IsRow52_NoReconnect()
    {
        Down(51);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.AgentSkills);
        Assert.Contains("  · Agent skills: off", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task Toggle_ExternalSkills_IsRow53_OffByDefault_NoReconnect()
    {
        Down(52);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.True(_settings.Current.ExternalSkills);
        Assert.Contains("  · " + SettingsMenu.ExternalSkillsName + ": on", Output);   // a Mac spells it with /, 2026-10-06
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task SkillCompactMode_IsAPicker_TheLastRow()
    {
        Down(53);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // Skill compact mode: the picker opens on the default (the first row)
        Push(Keys.Down, Keys.Enter);                // unprotected
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("unprotected", _settings.Current.SkillCompactMode);
        Assert.Contains(Breadcrumb("Skill compact mode"), Output);
        Assert.Contains("  · Skill compact mode: unprotected", Output);
        Assert.Contains("loaded skills prune like any tool result", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task Toggle_HashMention_IsRow57_TheLast_OnByDefault_NoReconnect()
    {
        Down(56);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.SkillHashMention);
        Assert.Contains("  · # skills: off", Output);
        Assert.Contains("# is ordinary text", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task Toggle_DollarMention_IsRow76_TheLast_OnByDefault_NoReconnect()
    {
        // The $-mention switch (2026-09-19): the enum's last member, /tools' Options tab on the pane.
        Down(79);   // one row up since Allow skill delete went, 2026-09-23; one down for Show header, 2026-10-01; four down for the Private rows, 2026-11-25; one for Private deletes, 2026-12-03; one up for the scan setting, gone 2026-12-11; one up for Private log text, gone 2026-12-18
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.ToolsDollarMention);
        Assert.Contains("  · $ tools: off", Output);
        Assert.Contains("$ is ordinary text", Output);
        Assert.True(SettingsMenu.IsToggle(SettingsField.ToolsDollarMention));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ToolsDollarMention));
        Assert.Equal("$ tools", SettingsMenu.FieldName(SettingsField.ToolsDollarMention));
        Assert.Equal("$ and part of a name lists the offered tools on the line", SettingsMenu.ToggleDescribe(SettingsField.ToolsDollarMention, true));
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task DraftEditor_IsRow80_TheLast_Typed_AnyTextIsKept_AndEmptyMeansTheShellsDefault()
    {
        // 2026-09-19: the enum's last member, the General tab's last row on the pane; a command line, not a path, so nothing is checked here.
        _console.Profile.Width = 240;
        Down(83);   // one row up since Allow skill delete went, 2026-09-23; one down for Show header, 2026-10-01; four down for the Private rows, 2026-11-25; one for Private deletes, 2026-12-03; one up for the scan setting, gone 2026-12-11; one up for Private log text, gone 2026-12-18
        Push(Keys.Enter);                           // Draft editor: empty
        _console.Input.PushText("code --wait");
        Push(Keys.Enter);                           // saved
        Push(Keys.Enter);
        Backspace(11);
        Push(Keys.Enter, Keys.Escape);              // cleared

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("", _settings.Current.DraftEditor);
        Assert.Contains("  · Draft editor: code --wait", Output);
        Assert.Contains("  · Draft editor: " + SettingsMenu.DefaultDraftEditorLabel, Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task ReflectionMaxRequests_IsRow62_SavedRangeChecked_NoReconnect()
    {
        // Flat row 65 since Mouse in menus went on 2026-09-21 (66 since the stale line number guard went with edit_lines later still on 2026-09-19 (67 since Reflection verbose went earlier that day, 68 before); the enum's last member from 2026-09-17 until the two General switches of 2026-09-18: the Reflection tab's fifth row.
        _console.Profile.Width = 240;
        Down(61);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                       // Reflection › Max requests "4"
        Push(Keys.Backspace);
        _console.Input.PushText("7");
        Push(Keys.Enter);
        Push(Keys.Enter);                       // the cursor stays on the row just edited: "7"
        Push(Keys.Backspace);
        _console.Input.PushText("21");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal(7, _settings.Current.ReflectionMaxRequests);
        Assert.Contains("  · Max requests: 7 requests", Output);
        Assert.Contains(SettingsMenu.ReflectionMaxRequestsRangeError, Output);
        Assert.Contains("keeping 7", Output);
        Assert.Equal(0, _synth.ListCalls);
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ReflectionMaxRequests));
    }

    // ── Interface › Show markdown (2026-09-16) ────────────────────────────────────

    [Fact]
    public async Task Toggle_TranscriptMarkdown_IsRow55_OnByDefault_NoReconnect()
    {
        Down(54);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.TranscriptMarkdown);
        Assert.Contains("  · Show markdown: off", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task Toggle_TranscriptMarkdown_MidTurn_IsAllowed()
    {
        Down(54);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker (2026-09-17): the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None, midTurn: true));
        Assert.False(_settings.Current.TranscriptMarkdown);
    }

    // ── Paste preview lines (2026-09-16) ────────────────────────────────────

    [Fact]
    public async Task PastePreviewLines_IsRow56_Typed_ZeroIsOff_NoReconnect_AndOutOfRangeIsRefused()
    {
        _console.Profile.Width = 240;
        Down(55);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                       // Paste preview lines shows "25"
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("-1");
        Push(Keys.Enter);                       // refused, the row stays open with "25"
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("201");
        Push(Keys.Enter);                       // refused again
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("0");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.Equal(0, _settings.Current.PastePreviewLines);
        Assert.Contains(SettingsMenu.PastePreviewLinesRangeError, Output);
        Assert.Contains("keeping 25", Output);
        Assert.Contains("  · Paste preview lines: off", Output);
        Assert.Equal(0, _synth.ListCalls);          // no server is consulted
    }

    [Fact]
    public async Task PastePreviewLines_MidTurn_IsAllowed()
    {
        Down(55);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);
        Push(Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("40");
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None, midTurn: true));
        Assert.Equal(40, _settings.Current.PastePreviewLines);
        Assert.Contains("  · Paste preview lines: 40 lines", Output);
    }

    [Fact]
    public async Task OnThePane_TheLlmTab_IsSecond_UnderClient_ThenSessions_AndLocalHoldsEmbeddedThenSelfHosted()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Llm);                                  // Chat → LLM, Client's second since 2026-12-06 (the user's change of mind; Servers' first, after Client's Layout, until then; General → Common, the Model tab until 2026-10-10; General → LLM since 2026-10-04, the user's order; General → Embedded → Docker → Claude → OpenAI → LLM from 2026-10-03, General → Embedded → LLM from 2026-09-29)
        Push(Keys.Right);                                       // Sessions, right after it (Http, now Self-hosted, until 2026-12-06)
        GoFrom(SettingsTab.Sessions, SettingsTab.Embedded);     // Local's first, Embedded (2026-12-06)
        Push(Keys.Right);                                       // Endpoints, after it
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Contains("\n" + Head(SettingsTab.Llm) + "\n \n" + MenuLayout.Heading("Connection", 120) + "\n▸ One local model              on\n  Server                       (not set; your saved servers)\n", Output);   // One local model first since 2026-12-12
        Assert.Contains("\n" + Head(SettingsTab.SelfHosted) + "\n \n" + MenuLayout.Heading("OpenAI-compatible servers", 120) + "\n▸ Saved servers ", Output);   // the scan setting first until 2026-12-11
        Assert.Contains("\n▸ Servers enabled", Output);   // the Embedded tab's rows wear no "Embedded" since 2026-10-04
        Assert.Contains("\n▸ Session logging", Output);   // Sessions after LLM (2026-12-06)
        Assert.DoesNotContain("Agent skills", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheSessionsTab_IsThird_UnderClient()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Sessions);                             // two Rights since 2026-12-06 (LLM between, the user's change of mind); one Right, Chat's neighbour under Client (later on 2026-10-10, the user's order); nine before (Common and Http for LLM since 2026-10-10; eight from 2026-10-04, LLM second; Claude and OpenAI before LLM from 2026-10-03; six from 2026-10-02, Docker before LLM; five from 2026-09-29, after STT; one from 2026-09-18, the wrap from General that morning)
        Push(Keys.Down, Keys.Down, Keys.Enter);                 // Sessions › Retention (days), the third row (under save thinking since 2026-10-10): typed over the fixture's 0 (PreFlipDefaults; 365 by default since 2026-12-07, 30 from 2026-12-05)
        _console.Input.PushText("30");
        Push(Keys.Enter);
        Push(Keys.Down, Keys.Enter, Keys.Up, Keys.Enter);       // Sessions › Naming mode, the fourth row, past the Titles heading: the page opens on model-written (the default), first-line picked
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Down, Keys.Enter);   // Sessions › Show name, the fifth row: the page opens on all (the fixture's, PreFlipDefaults; model-written by default since 2026-12-05), none picked
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter);     // Sessions › Tab title, the sixth row (2026-12-07): the page opens on profile, profile-session picked
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("first-line", _settings.Current.SessionNamingMode);
        Assert.Equal("none", _settings.Current.SessionShowName);
        Assert.Equal("profile-session", _settings.Current.SessionTabTitle);
        Assert.Equal(30, _settings.Current.SessionRetentionDays);
        // The seven rows padded to the tab's own column (28) in the user's order (the show-name picker under the naming mode, the tool above the search cap; save thinking last
        // from 2026-09-28, under the logging switch since 2026-10-10), in three runs since 2026-10-10, then the picker's page, then the notices on the status line.
        AssertTabEnds("\n" + Head(SettingsTab.Sessions) + "\n \n" + MenuLayout.Heading("Saving", 120) + "\n▸ Session logging              on\n  Save thinking                off\n  Retention                    forever\n  \n" + MenuLayout.Heading("Titles", 120) + "\n  Naming mode                  model-written\n  Show name                    all\n  Tab title                    profile\n  \n" + MenuLayout.Heading("Private", 120) + "\n  Private at start             off\n  Private pictures             ask\n  Private deletes              ask\n  Private learning             off\n", 120);   // padded to 26 since its Search tool rows went to /tools › Core › Sessions (2026-11-21; 28 until then)
        AssertPickerEnds("\n" + Titled(GroupBreadcrumb(SettingsTab.Sessions, "Sessions › Naming mode")) + "\n \n  first-line     the session is named after its first sent line\n▸ model-written  the model writes a short title after the first turn\n", 120);
        PaneMessage.AssertOnRule(Output, "Retention: 30 days");
        Assert.Contains("\n▸ Retention                    30 days\n", Output);
        PaneMessage.AssertOnRule(Output, "Naming mode: first-line");
        Assert.Contains("\n▸ Naming mode                  first-line\n", Output);
        AssertPickerEnds("\n" + Titled(GroupBreadcrumb(SettingsTab.Sessions, "Sessions › Show name")) + "\n \n▸ all            every session name shows on the line above the input row\n  model-written  only a model-written or typed name shows; the first line never does\n  none           no name shows above the input row\n", 120);
        PaneMessage.AssertOnRule(Output, "Show name: none");
        AssertPickerEnds("\n" + Titled(GroupBreadcrumb(SettingsTab.Sessions, "Sessions › Tab title")) + "\n \n▸ profile          the tab names the profile alone: 🤖 neon\n  profile-session  the profile, then the session's name: 🤖 neon · HELLO\n  session          the session's name, the profile until it has one: 🤖 HELLO\n", 120);
        PaneMessage.AssertOnRule(Output, "Tab title: profile-session");
        Assert.Contains("\n▸ Show name                    none\n", Output);
        Assert.False(SettingsMenu.IsToggle(SettingsField.SessionShowName));
        Assert.Equal(SettingsTab.Llm, (SettingsTab)1);   // Client's second since 2026-12-06 (the user's change of mind)
        Assert.Equal(SettingsTab.Sessions, (SettingsTab)2);   // after LLM since 2026-12-06; under Client after Chat since later on 2026-10-10 (the user's order); ninth from the Model tab's split, 2026-10-10; eighth until then; seventh until Claude and OpenAI, 2026-10-03; fifth until Docker, 2026-10-02
        Assert.Equal(SettingsTab.WebUi, (SettingsTab)3);         // before Botchat since 2026-11-29 (the user's ask); after it from 2026-10-14
        Assert.Equal(SettingsTab.BotChat, (SettingsTab)17);   // 17 since Voice (2026-12-29); 18 since Mentions (2026-12-28); 17 since Common (2026-12-18); 16 since Gemini and OpenRouter (2026-12-11); last, a root tab after Agents, since 2026-12-07 (the user's ask); 4 until then
        Assert.Equal(SettingsTab.Layout, (SettingsTab)5);      // 5 since Voice (2026-12-29); 6 since Botchat left Client (2026-12-07), 7 until then; Client's last, after TTS and STT, since 2026-12-05 (the user's ask); a root tab, last, 2026-11-29..12-05; Client's last from 2026-11-21
        Assert.Equal(SettingsTab.Embedded, (SettingsTab)7);   // 7 since Voice (2026-12-29); 8 since Mentions (2026-12-28); 7 since 2026-12-07 (8 until then); Local's first since 2026-12-06 (the user's ask); LLM second under Client (above), after the Client group's seven 2026-12-05..06
        Assert.Equal(SettingsTab.LocalSampling, (SettingsTab)10);   // 10 since Voice (2026-12-29); Local's last, after Docker (2026-12-18, the user's ask)
        Assert.Equal(SettingsTab.SelfHosted, (SettingsTab)8);      // 8 since Voice (2026-12-29); 9 since Mentions (2026-12-28); 8 since 2026-12-07 (9 until then); after Embedded since 2026-12-06; right after LLM until then (Http from 2026-10-10; after Embedded for part of 2026-12-04, then back, the user's change of mind)
        Assert.Equal([SettingsField.SessionLogging, SettingsField.SessionSaveThinking, SettingsField.SessionRetentionDays, SettingsField.SessionNamingMode, SettingsField.SessionShowName, SettingsField.SessionTabTitle, SettingsField.PrivateAtStart, SettingsField.PrivatePictures, SettingsField.PrivateDeletes, SettingsField.PrivateLearning], SettingsMenu.TabFields[(int)SettingsTab.Sessions]);   // the Private rows 2026-11-25   // the tool switch and the search cap on /tools › Core › Sessions since 2026-11-21
        // Save thinking (2026-09-28): a toggle off by default; the Sessions tab's last row until 2026-10-10, under the logging switch since.
        Assert.True(SettingsMenu.IsToggle(SettingsField.SessionSaveThinking));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.SessionSaveThinking, new AppSettingsData(), ""));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.SessionSaveThinking, new AppSettingsData { SessionSaveThinking = true }, ""));
        Assert.True(SettingsMenu.IsToggle(SettingsField.SessionLogging));
        Assert.True(SettingsMenu.IsToggle(SettingsField.SessionTool));
        Assert.False(SettingsMenu.IsToggle(SettingsField.SessionNamingMode));
        Assert.Equal("must be 0 to 3650 days", SettingsMenu.SessionRetentionDaysRangeError);
        Assert.Equal("must be 1 to 20 results", SettingsMenu.SessionSearchMaxResultsRangeError);
        Assert.Equal("forever", SettingsMenu.Days(0));
        Assert.Equal("1 day", SettingsMenu.Days(1));
        Assert.Equal("every turn is written to the session store, except a private one's", SettingsMenu.ToggleDescribe(SettingsField.SessionLogging, true));   // the private-conversations plan, 2026-11-25
        Assert.Equal("nothing is written; stored sessions can still be restored or purged", SettingsMenu.ToggleDescribe(SettingsField.SessionLogging, false));
        Assert.Equal("the model can search, list and read this profile's earlier sessions", SettingsMenu.ToggleDescribe(SettingsField.SessionTool, true));
        Assert.Equal("the model never sees an earlier session", SettingsMenu.ToggleDescribe(SettingsField.SessionTool, false));
        pane.Dispose();
    }

    // ── The on/off pickers (2026-09-17) ─────────────────────────────────────

    [Fact]
    public void ToggleDescribe_HasASentenceForEveryToggle_BothWays_AndNoneForTheRest()
    {
        foreach (var field in Enum.GetValues<SettingsField>())
        {
            if (SettingsMenu.IsToggle(field))
            {
                Assert.False(string.IsNullOrWhiteSpace(SettingsMenu.ToggleDescribe(field, true)), field.ToString());
                Assert.False(string.IsNullOrWhiteSpace(SettingsMenu.ToggleDescribe(field, false)), field.ToString());
                Assert.NotEqual(SettingsMenu.ToggleDescribe(field, true), SettingsMenu.ToggleDescribe(field, false));
                Assert.True(SettingsMenu.ToggleDescribe(field, true).Length <= 72, field.ToString());   // one pane row after "on  " at 80 columns
                Assert.True(SettingsMenu.ToggleDescribe(field, false).Length <= 72, field.ToString());
            }
            else
            {
                Assert.Equal("", SettingsMenu.ToggleDescribe(field, true));
                Assert.Equal("", SettingsMenu.ToggleDescribe(field, false));
            }
        }

        Assert.Equal("on  " + Theme.DimMarkup("replies are read aloud"), SettingsMenu.ToggleLabel(SettingsField.TtsOutput, true));
        Assert.Equal("off " + Theme.DimMarkup("replies are text only"), SettingsMenu.ToggleLabel(SettingsField.TtsOutput, false));
        Assert.Equal("no tools at all; a change starts a new conversation", SettingsMenu.ToggleDescribe(SettingsField.LlmOfferTools, false));
        Assert.Equal(OperatingSystem.IsMacOS() ? "~/.agents/skills is read too" : "%USERPROFILE%\\.agents\\skills is read too", SettingsMenu.ToggleDescribe(SettingsField.ExternalSkills, true));   // the Mac's home, 2026-10-06
        Assert.Equal("use the working directory's NEON.md, AGENTS.md or CLAUDE.md", SettingsMenu.ToggleDescribe(SettingsField.ProjectFile, true));   // the user's words, 2026-10-01; CLAUDE.md 2026-10-18
        Assert.Equal("project files in the working directory are ignored", SettingsMenu.ToggleDescribe(SettingsField.ProjectFile, false));
        // 2026-09-18: the two new line switches (and the user's own sentences for /copy, whose switch retired on 2026-12-05).
        Assert.Equal("show '/exit' in the autocomplete list", SettingsMenu.ToggleDescribe(SettingsField.HideExitAutocomplete, true));   // the user's words, 2026-09-21; the row asks "show?" since 2026-10-13
        Assert.Equal("hide '/exit' from the autocomplete list", SettingsMenu.ToggleDescribe(SettingsField.HideExitAutocomplete, false));
        Assert.Equal("a command typed without its slash or with extra ones offers the command", SettingsMenu.ToggleDescribe(SettingsField.CommandTypoIntercept, true));   // extra slashes since later still on 2026-09-24
        Assert.Equal("a command typed without its slash or with extra ones is sent as typed", SettingsMenu.ToggleDescribe(SettingsField.CommandTypoIntercept, false));
        Assert.Equal("theme the terminal's background", SettingsMenu.ToggleDescribe(SettingsField.ThemedBackground, true));   // 2026-10-03
        Assert.Equal("keep the terminal profile's background", SettingsMenu.ToggleDescribe(SettingsField.ThemedBackground, false));
        Assert.Equal("show the header", SettingsMenu.ToggleDescribe(SettingsField.ShowHeader, true));   // 2026-10-01
        Assert.Equal("hide the header", SettingsMenu.ToggleDescribe(SettingsField.ShowHeader, false));
        Assert.Equal("show the working directory in the header", SettingsMenu.ToggleDescribe(SettingsField.ShowWorkingDirectory, true));   // the user's words, 2026-09-21
        Assert.Equal("hide the working directory in the header", SettingsMenu.ToggleDescribe(SettingsField.ShowWorkingDirectory, false));
        Assert.Equal("theme the external windows", SettingsMenu.ToggleDescribe(SettingsField.ThemedExternalWindows, true));   // later on 2026-09-27; every window of ours since 2026-10-03
        Assert.Equal("keep the external windows black", SettingsMenu.ToggleDescribe(SettingsField.ThemedExternalWindows, false));
        Assert.Equal("vault_delete may move a note or attachment to the vault's .trash", SettingsMenu.ToggleDescribe(SettingsField.ObsidianAllowDelete, true));   // later on 2026-09-22
        Assert.Equal("vault_delete is disabled", SettingsMenu.ToggleDescribe(SettingsField.ObsidianAllowDelete, false));
    }

    [Fact]
    public async Task Toggle_HideExitAutocomplete_IsRow63_OnByDefault_PersistsAndNeedsNoReconnect()
    {
        // 2026-09-18: the first of the two General switches appended after Reflection › Max requests; the General tab's row after Paste preview lines.
        Assert.True(_settings.Current.HideExitAutocomplete);
        Down(62);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // the on/off picker: the shown value (off: the row asks "show?" since 2026-10-13) under the cursor, on picked

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.HideExitAutocomplete);
        Assert.Contains("  · Show /exit in autocomplete: on", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task OnThePane_EmojiPicker_IsAnInputRow_OffByDefault_PersistsAndNeedsNoReconnect()
    {
        // 2026-10-11: the Chat tab's eleventh row (tenth until User avatar, 2026-10-12), under Hide /exit autocomplete; on by default from later that day (the user's ask), off since 2026-12-05 (the user's call).
        Assert.False(_settings.Current.EmojiPicker);
        var (menu, pane) = PaneMenu();
        Down(SettingsMenu.TabFields[0].ToList().IndexOf(SettingsField.EmojiPicker));
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the on/off picker: the saved value under the cursor, the other row picked

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.True(_settings.Current.EmojiPicker);
        PaneMessage.AssertOnRule(Output, "Emoji picker: on", whole: false);
        Assert.Equal("the draft row's ☺ opens the emoji picker", SettingsMenu.ToggleDescribe(SettingsField.EmojiPicker, true));
        Assert.Equal("no emoji button on the draft row", SettingsMenu.ToggleDescribe(SettingsField.EmojiPicker, false));
        Assert.Equal(0, _synth.ListCalls);
        pane.Dispose();
    }

    [Fact]
    public async Task Toggle_CommandTypoIntercept_IsRow64_OnByDefault_PersistsAndNeedsNoReconnect()
    {
        // 2026-09-18: the General tab's row before Welcome splash (the last of both until it landed, later that day).
        Assert.True(_settings.Current.CommandTypoIntercept);
        Down(63);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.CommandTypoIntercept);
        Assert.Contains("  · Command typo intercept: off", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task WelcomeSplash_IsRow65_APicker_ImageByDefault_PersistsAndNeedsNoReconnect()
    {
        // 2026-09-18: the General tab's row before Show working directory (the user's order); a picker since 2026-09-24.
        Assert.Equal("image", _settings.Current.WelcomeSplashMode);
        Down(64);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // the picker opens on image (the first row)
        Push(Keys.Down, Keys.Enter);                // robot (2026-10-20; tiled until then)
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("robot", _settings.Current.WelcomeSplashMode);
        Assert.Contains(Breadcrumb("Welcome splash"), Output);
        Assert.Contains("  · Welcome splash: robot", Output);
        Assert.Contains(SplashMode.Describe("off"), Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task MenuMaxHeight_IsAPicker_FullScreenByDefault_PersistsAndNeedsNoReconnect()
    {
        // 2026-10-01, the user's ask: the General tab's row under Theme; the enum's last member.
        Assert.Equal("full", _settings.Current.MenuMaxHeight);
        Down(Array.IndexOf(Enum.GetValues<SettingsField>(), SettingsField.MenuMaxHeight));
        Push(Keys.Enter);                           // the picker opens on full-screen (the third row)
        Push(Keys.Up, Keys.Up, Keys.Enter);         // half-screen
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("half", _settings.Current.MenuMaxHeight);
        Assert.Contains(Breadcrumb("Menus max height"), Output);
        Assert.Contains("  · Menus max height: half", Output);
        Assert.Contains("a menu grows to all but one row of the window", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task Toggle_ShowHeader_IsRow66_OnByDefault_PersistsAndNeedsNoReconnect()
    {
        // 2026-10-01 (the user's ask): the General tab's row under Welcome splash; the banner reads it at its next draw. On by default, so the flip lands on off.
        Assert.True(_settings.Current.ShowHeader);
        Down(65);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.ShowHeader);
        Assert.Contains("  · Show header: off", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task Toggle_ShowWorkingDirectory_IsRow67_OffByDefault_PersistsAndNeedsNoReconnect()
    {
        // 2026-09-18: the General tab's last row (the enum's last member until the queue's two, later that day); the banner reads it at its next draw. Off by default since 2026-09-21, so the flip lands on on.
        Assert.False(_settings.Current.ShowWorkingDirectory);
        Down(66);   // one down for Show header, 2026-10-01; one up for the scan setting, gone 2026-12-11
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.True(_settings.Current.ShowWorkingDirectory);
        Assert.Contains("  · Working directory in header: on", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    /// <summary>
    /// Show toolbar is a checklist (2026-09-29, the user's ask; a switch at row 105 until then): the defaults checked at
    /// first (Settings, Tools, Skills, Memory, the lock, the officer, Files, Web and the path since 2026-10-05; Shell too until 2026-12-01), Enter or Space flipping one and saving at once in strip
    /// order, ESC back; the row reads how many are checked.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_IsAChecklist_SavedInStripOrder_NeedingNoReconnect()
    {
        Assert.Null(_settings.Current.ToolbarItems);
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);                       // the checklist, on Settings
        Push(Keys.Char(' '));                   // Settings off (a default since 2026-10-05; on until then)
        Down(ToolbarItems.DefaultOrder.Length - 3);   // the default order's divider rows too (2026-10-13)
        Push(Keys.Enter);                       // the path off (third from the end since 2026-12-05, before the KV cache and the model's name; the last but the name since 2026-10-12: the thirteenth since the ID card and the rising chart, later on 2026-09-29; the thirtieth since 2026-10-03)
        Push(Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(["profile", "webui", "tools", "skills", "commands", "usage", "memory", "prompts", "ask", "cmdlist", "police", "isolation", "isolationnet", "files", "web", "advisors", "unc", "huggingface"], _settings.Current.ToolbarItems);   // neon's defaults since 2026-12-13 (🙋 🔗 🤗 in, 🧮 💬 ⏳ out); the neon profile's defaults since 2026-11-23 (🧱 the isolation network since 2026-12-09) ("shell" after "police" until 🐚 went, 2026-12-01); 📱 a default since 2026-10-17; 🪄 📊 🙋 from 2026-11-07
        Assert.Contains("[x] ⚙️  Settings", Output);
        Assert.Contains("[ ] ⚙️  Settings", Output);
        Assert.Contains("[x] 📂  Working directory path", Output);
        Assert.Contains("[ ] 📂  Working directory path", Output);
        Assert.Contains("[ ] 🔌  MCP", Output);
        Assert.Contains("[x] 🪪  Profile", Output);   // a default since 2026-11-23
        Assert.Contains("[x] 🙋  Ask", Output);   // a default from 2026-11-07 until 2026-11-23, and again since 2026-12-13 (neon's defaults)
        Assert.DoesNotContain("📈  Performance", Output);   // retired (2026-10-14)
        PaneMessage.AssertOnRule(Output, "Tool bar: 19 of 52", whole: false);   // of 52 until 📥 (2026-12-08); of 51 since the KV cache (2026-12-05); 18 of 50 until 🐚 went (2026-12-01); of 49 until 💖 (2026-11-29); 16 of 49 until 2026-11-23; 13 of 49 until 🪄, 📊 and 🙋 became defaults and 🎭 went (2026-11-07); of 48 until 🪄 (2026-11-01); "Toolbar" until later on 2026-10-12; 12 until 📱 became a default, 2026-10-17
        PaneMessage.AssertOnRule(Output, "Tool bar: 18 of 52", whole: false);   // of 52 until 📥 (2026-12-08); of 51 since 2026-12-05; 17 of 50 until 🐚 went (2026-12-01); of 49 until 💖 (2026-11-29); 15 of 49 until 2026-11-23; 12 of 49 until 2026-11-07; 11 until 📱 became a default, 2026-10-17
        pane.Dispose();
    }

    /// <summary>
    /// The checklist's title-row buttons (2026-09-29, the user's ask, the Folders pane's collapse all their model): A ticks
    /// every item — a full list — N none, a click on a button the same; each saves at once, and one that changes nothing saves nothing.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_SelectAll_AndSelectNone_ByKey_AndByClick()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Push(Keys.Alt('a'));                   // every item
        Push(Keys.Alt('a'));                   // again: nothing to save
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(ToolbarItems.Names, _settings.Current.ToolbarItems);
        Assert.Contains(SettingsMenu.SelectAllButton, Output);
        Assert.Contains(SettingsMenu.SelectNoneButton, Output);
        Assert.Contains(SettingsMenu.DefaultsButton, Output);
        Assert.Contains(SettingsMenu.ToolbarToggleKeys, Output);
        Assert.Single(PaneMessage.Drawings(Output, "Tool bar: all"));
        pane.Dispose();

        (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Push(Keys.Alt('n'));                   // none: no toolbar
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal([], _settings.Current.ToolbarItems);
        pane.Dispose();
    }

    /// <summary>
    /// Show toolbar's ⊡ default (2026-09-29, the user's ask): D puts the checklist back to <see cref="ToolbarItems.Defaults"/>
    /// — saved as null, so the profile follows a later default — and D again on the defaults saves nothing.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_Default_PutsTheDefaultsBack()
    {
        _settings.Update(d => d.ToolbarItems = [.. ToolbarItems.Names]);
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Push(Keys.Alt('d'));                   // the defaults
        Push(Keys.Alt('d'));                   // again: nothing to save
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Null(_settings.Current.ToolbarItems);
        Assert.Equal(ToolbarItems.Defaults.ToHashSet(StringComparer.Ordinal), ToolbarItems.Resolve(_settings.Current.ToolbarItems));
        Assert.Contains(SettingsMenu.DefaultsButton, Output);
        Assert.Single(PaneMessage.Drawings(Output, "Tool bar: " + ToolbarItems.Value(null)));
        pane.Dispose();
    }

    /// <summary>
    /// Show performance bar as a checklist (2026-09-30, the user's ask): Enter flips a meter and saves at once, in the bar's
    /// order; N unchecks every meter, which saves the empty list — no bar (null until 2026-10-02, when null became the four).
    /// The looks were title-row buttons (T, G, L) until 2026-10-12 (the user's call): G is nothing now. Since 2026-10-14 (the user's ask)
    /// one button steps them, L: text to gauge here, saved with the row's notice.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowPerformanceBar_ChecksMeters_TheLookButtonSteps()
    {
        _settings.Update(d => { d.PerformanceBarItems = []; d.PerformanceBarLastItems = []; d.PerformanceBarLook = "text"; });   // from no bar (the four show by default since 2026-10-02); nothing kept, or the page reads hidden (2026-11-21)
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ShowPerformanceBar));
        Push(Keys.Enter);
        Push(Keys.Down, Keys.Enter);            // RAM
        Push(Keys.Up, Keys.Enter);              // CPU
        Push(Keys.Alt('g'));                   // no button of its own: the look stays text
        Push(Keys.Alt('l'));                   // the look button: text to gauge (2026-10-14)
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["cpu", "ram"], _settings.Current.PerformanceBarItems);
        Assert.Equal("gauge", _settings.Current.PerformanceBarLook);
        Assert.Contains(SettingsMenu.PerfBarToggleKeys, Output);
        Assert.Contains(SettingsMenu.SelectAllButton, Output);
        Assert.Contains(PerfBarMode.LookButton(PerfBarStyle.Text), Output);
        Assert.Contains(PerfBarMode.LookButton(PerfBarStyle.Gauge), Output);   // the page again, the button on the new look
        PaneMessage.AssertOnRule(Output, "Performance bar: CPU, RAM · text", whole: false);
        PaneMessage.AssertOnRule(Output, "Performance bar: CPU, RAM · gauge", whole: false);
        Assert.DoesNotContain("◔ gauge", Output);
        Assert.DoesNotContain("t / g / l", Output);
        Assert.Contains("l look", SettingsMenu.PerfBarToggleKeys);   // the hint bar's keys and the look (2026-10-14), in the Alt form since 2026-12-23
        pane.Dispose();

        (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ShowPerformanceBar));
        Push(Keys.Enter);
        Push(Keys.Alt('n'));                   // none: no bar
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.PerformanceBarItems!);   // none saves as the empty list (null is the four since 2026-10-02)
        Assert.Equal("gauge", _settings.Current.PerformanceBarLook);   // the look the button left stays for the next meter checked
        pane.Dispose();
    }

    /// <summary>
    /// Show performance bar's default button (2026-10-02, the user's ask, as Show toolbar has): D checks the defaults alone (CPU, RAM, GPU,
    /// VRAM and, since 2026-11-30, CTX; TOKS and TTFT since 2026-12-13, neon's defaults), saved as the list; pressed again it saves nothing, and the look is left be.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowPerformanceBar_Default_ChecksTheDefaults()
    {
        _settings.Update(d =>
        {
            d.PerformanceBarItems = ["cpu", "netup"];
            d.PerformanceBarLook = "gauge";
        });
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ShowPerformanceBar));
        Push(Keys.Enter);
        Push(Keys.Alt('d'));                   // the defaults
        Push(Keys.Alt('d'));                   // again: nothing to save
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(PerfBarItems.Defaults, _settings.Current.PerformanceBarItems);
        Assert.Equal("gauge", _settings.Current.PerformanceBarLook);
        Assert.Contains(SettingsMenu.DefaultsButton, Output);
        PaneMessage.AssertOnRule(Output, "Performance bar: CPU, RAM, GPU, " + Perf.PerfText.VramLabel + ", CTX, TOKS, TTFT · gauge", whole: false);   // TOKS and TTFT since 2026-12-13 (neon's defaults)
        pane.Dispose();
    }

    /// <summary>Every item flipped off (2026-09-29): an empty list — no toolbar — and nothing refused.</summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_AllOff_IsAnEmptyList()
    {
        _settings.Update(d => d.ToolbarItems = [.. ToolbarItems.Names]);   // every item on, as the default was until later on 2026-09-29
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        for (int i = 0; i < ToolbarItems.DefaultOrder.Length; i++)
        {
            Push(Keys.Enter, Keys.Down);   // Enter on a divider's row does nothing (2026-10-13)
        }

        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal([], _settings.Current.ToolbarItems);
        PaneMessage.AssertOnRule(Output, "Tool bar: off", whole: false);
        pane.Dispose();
    }

    /// <summary>
    /// Botchat limited skills on the pane (2026-09-27 as the preloaded skills'; the first drive of it, with its buttons, 2026-09-29;
    /// renamed 2026-10-04): Space flips one, A ticks every installed skill, N none — saved as null. A name ticked before but not
    /// listed now is a row of its own after the skills (2026-10-04, the user's call; it rode along unseen until then): A keeps it,
    /// N clears it, Space on its row unticks it.
    /// </summary>
    [Fact]
    public async Task OnThePane_BotchatLimitedSkills_FlipsOne_SelectsAll_ThenNone_AGoneNameARowOfItsOwn()
    {
        _settings.Update(d => d.BotChatLimitedSkills = ["gone"]);
        Skill[] skills = [new("haiku", "Writes haiku.", SkillScope.Profile, _dir), new("pony-prompts", "Writes prompts.", SkillScope.Profile, _dir)];
        var (menu, pane) = PaneMenu(botChatSkills: () => skills);
        GoTo(SettingsTab.BotChat);
        Down(SettingsMenu.TabFields[(int)SettingsTab.BotChat].ToList().IndexOf(SettingsField.BotChatLimitedSkills));
        Push(Keys.Enter);
        Push(Keys.Char(' '));                   // haiku on
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Equal(["haiku", "gone"], _settings.Current.BotChatLimitedSkills);
        Assert.Contains(SettingsMenu.NotAvailableNote, Output);

        (menu, pane) = PaneMenu(botChatSkills: () => skills);
        GoTo(SettingsTab.BotChat);
        Down(SettingsMenu.TabFields[(int)SettingsTab.BotChat].ToList().IndexOf(SettingsField.BotChatLimitedSkills));
        Push(Keys.Enter);
        Push(Keys.Alt('a'));                   // both
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Equal(["haiku", "pony-prompts", "gone"], _settings.Current.BotChatLimitedSkills);

        (menu, pane) = PaneMenu(botChatSkills: () => skills);
        GoTo(SettingsTab.BotChat);
        Down(SettingsMenu.TabFields[(int)SettingsTab.BotChat].ToList().IndexOf(SettingsField.BotChatLimitedSkills));
        Push(Keys.Enter);
        Push(Keys.Alt('n'));                   // none, the gone name too
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Null(_settings.Current.BotChatLimitedSkills);
        Assert.Contains(SettingsMenu.SelectAllButton, Output);

        _settings.Update(d => d.BotChatLimitedSkills = ["haiku", "gone"]);
        (menu, pane) = PaneMenu(botChatSkills: () => skills);
        GoTo(SettingsTab.BotChat);
        Down(SettingsMenu.TabFields[(int)SettingsTab.BotChat].ToList().IndexOf(SettingsField.BotChatLimitedSkills));
        Push(Keys.Enter);
        Push(Keys.Down, Keys.Down, Keys.Char(' '));   // the gone row, the third, off
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Equal(["haiku"], _settings.Current.BotChatLimitedSkills);
    }

    /// <summary>
    /// Botchat limited workflows on the pane (later on 2026-10-04, the user's ask): every installed workflow, the profile's
    /// and the home's, offered to the main chat or not; Space flips one, A all, N none. A name no longer installed is dropped as the
    /// list opens, the status line naming it (2026-10-04, the user's call; it stayed, unseen, until then). Its caption, saying the
    /// list waited while Botchat ComfyUI enabled was on, went with that switch (2026-10-27).
    /// </summary>
    [Fact]
    public async Task OnThePane_BotchatLimitedComfyWorkflows_AnyInstalledOne_FlipsOne_SelectsAll_ThenNone_DroppingAGoneName()
    {
        foreach (var (folder, name) in new[] { (_settings.ProfileComfyDirectory, "pony"), (_settings.GlobalComfyDirectory, "flux") })
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name + ".json"), "{\"6\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{prompt}}\"}}}");
        }

        _settings.Update(d => { d.ComfyWorkflowsOffered = ["flux"]; d.BotChatLimitedComfyWorkflows = ["gone"]; });
        int row = SettingsMenu.TabFields[(int)SettingsTab.BotChat].ToList().IndexOf(SettingsField.BotChatLimitedComfyWorkflows);
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.BotChat);
        Down(row);
        Push(Keys.Enter);
        Push(Keys.Down, Keys.Char(' '));        // pony, the second (the catalog's order), the profile's and not offered, on
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Equal(["pony"], _settings.Current.BotChatLimitedComfyWorkflows);
        Assert.Contains(SettingsMenu.StaleDroppedNotice(SettingsField.BotChatLimitedComfyWorkflows, ["gone"]), Output);

        (menu, pane) = PaneMenu();
        GoTo(SettingsTab.BotChat);
        Down(row);
        Push(Keys.Enter);
        Push(Keys.Alt('a'));                   // both
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Equal(["flux", "pony"], _settings.Current.BotChatLimitedComfyWorkflows);

        (menu, pane) = PaneMenu();
        GoTo(SettingsTab.BotChat);
        Down(row);
        Push(Keys.Enter);
        Push(Keys.Alt('n'));                   // none
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Null(_settings.Current.BotChatLimitedComfyWorkflows);
    }

    private sealed class NamedTool(string name, string description) : AIFunction
    {
        public override string Name => name;

        public override string Description => description;

        protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) => new("ok");
    }

    /// <summary>
    /// Botchat limited tools on the pane (2026-10-04, the user's ask): the tools by group under their headings, the cursor on the
    /// first tool; Space flips one, A ticks every listed tool, N none — saved as null. A name ticked before but not listed (another
    /// group's, an MCP server's: since 2026-10-22 the list holds the eight groups a bot may have) is dropped as the checklist opens,
    /// with the notice, even when Esc leaves at once.
    /// </summary>
    [Fact]
    public async Task OnThePane_BotchatLimitedTools_ByGroup_DropsAnUnlistedName_FlipsOne_SelectsAll_ThenNone()
    {
        _settings.Update(d => d.BotChatLimitedTools = ["get_current_time", "run_command"]);
        ToolGroup[] groups =
        [
            new("Clock (1)", "", [new NamedTool("get_current_time", "The time.")], true) { Label = "Clock" },
            new("Web (2)", "not offered: web tools is off", [new NamedTool("web_search", "Searches."), new NamedTool("web_fetch", "Fetches.")], false) { Label = "Web" },
        ];
        var (menu, pane) = PaneMenu(botChatTools: () => groups);
        GoTo(SettingsTab.BotChat);
        Down(SettingsMenu.TabFields[(int)SettingsTab.BotChat].ToList().IndexOf(SettingsField.BotChatLimitedTools));
        Push(Keys.Enter);
        Push(Keys.Escape, Keys.Escape);         // nothing flipped: the unlisted name goes as the list opens
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Equal(["get_current_time"], _settings.Current.BotChatLimitedTools);
        Assert.Contains(SettingsMenu.StaleDroppedNotice(SettingsField.BotChatLimitedTools, ["run_command"]), Output);
        Assert.Contains("not offered: web tools is off", Output);

        (menu, pane) = PaneMenu(botChatTools: () => groups);
        GoTo(SettingsTab.BotChat);
        Down(SettingsMenu.TabFields[(int)SettingsTab.BotChat].ToList().IndexOf(SettingsField.BotChatLimitedTools));
        Push(Keys.Enter);
        Push(Keys.Char(' '));                   // the clock, the first tool, off
        Push(Keys.Alt('a'));                   // all three
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Equal(["get_current_time", "web_search", "web_fetch"], _settings.Current.BotChatLimitedTools);

        (menu, pane) = PaneMenu(botChatTools: () => groups);
        GoTo(SettingsTab.BotChat);
        Down(SettingsMenu.TabFields[(int)SettingsTab.BotChat].ToList().IndexOf(SettingsField.BotChatLimitedTools));
        Push(Keys.Enter);
        Push(Keys.Alt('n'));                   // none
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        Assert.Null(_settings.Current.BotChatLimitedTools);
    }

    /// <summary>The limited tools' rows (2026-10-04): a heading per group, a gap between, the mark and the name per tool, the tool's name beside its row alone.</summary>
    [Fact]
    public void LimitedToolRows_AreHeadingsAndMarkedTools()
    {
        ToolGroup[] groups =
        [
            new("Clock (1)", "", [new NamedTool("get_current_time", "The time.")], true) { Label = "Clock" },
            new("Empty (0)", "", [], true) { Label = "Empty" },
            new("Web (1)", "", [new NamedTool("web_search", "Searches.")], true) { Label = "Web" },
        ];
        var rows = SettingsMenu.LimitedToolRows(groups, new HashSet<string>(["web_search"], StringComparer.Ordinal));

        Assert.Equal([null, "get_current_time", null, null, "web_search"], rows.Select(r => r.Tool));
        Assert.Equal([true, false, false, true, false], rows.Select(r => r.Heading));
        Assert.StartsWith("[[ ]] get_current_time", rows[1].Markup);
        Assert.StartsWith("[[x]] web_search", rows[4].Markup);
    }

    /// <summary>The bars' show/hide button (2026-11-07, the user's ask). Pinned: its words say the state, <c>h</c> on the two checklists.</summary>
    [Fact]
    public void ShowBarButton_IsPinned()
    {
        Assert.Equal("bar: shown", SettingsMenu.ShowBarButton(true));
        Assert.Equal("bar: hidden", SettingsMenu.ShowBarButton(false));
        Assert.Equal('h', SettingsMenu.ShowBarKey);
        Assert.DoesNotContain("h = ", SettingsMenu.PerfBarToggleKeys);   // the hints are full: the key is in the docs and neon_help
        Assert.DoesNotContain("h = ", SettingsMenu.ToolbarToggleKeys);   // the Tool bar's too (2026-11-08, the review)
    }

    /// <summary>
    /// The Tool bar page's <c>bar:</c> reads what the row draws (2026-11-08, the review), not what is checked: an item checked but not
    /// offered on this system (a Mac's 🧩 or 📅) draws nothing, so it reads hidden. 🔒 and 👮 alone under <c>Shell policy</c>
    /// <c>off</c> were the case until 2026-11-23, when they began to draw on the slab (the user's ask).
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_TheBarButton_ReadsHidden_WhenNothingCheckedIsOfferedHere()
    {
        _settings.Update(d => d.ToolbarItems = ["tasks"]);
        var (menu, pane) = PaneMenu();
        menu.ToolbarItemHere = id => id != "tasks";
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ShowBarButton(false), Output);
        Assert.DoesNotContain(SettingsMenu.ShowBarButton(true), Output);
        pane.Dispose();
    }

    /// <summary>
    /// 🔒 and 👮 alone under <c>Shell policy</c> <c>off</c> draw on the slab (2026-11-23, the user's ask), so <c>bar:</c> reads shown;
    /// <c>h</c> still does what <c>/toolbar</c> does (the user's pick), the two kept in the last list.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_TheBarButton_ReadsShown_ForTheLockAndTheOfficer_UnderThePolicyOff()
    {
        _settings.Update(d => { d.ToolbarItems = ["cmdlist", "police"]; d.ShellCommandPolicy = "off"; });
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Push(Keys.Alt(SettingsMenu.ShowBarKey));
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ShowBarButton(true), Output);
        Assert.Empty(_settings.Current.ToolbarItems!);
        Assert.Equal(["cmdlist", "police"], _settings.Current.ToolbarLastItems);
        pane.Dispose();
    }

    /// <summary>With <c>Shell policy</c> <c>ask</c> the same two draw, so <c>bar:</c> reads shown (2026-11-08, the review).</summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_TheBarButton_ReadsShown_WhenTheLockAndTheOfficerDraw()
    {
        _settings.Update(d => { d.ToolbarItems = ["cmdlist", "police"]; d.ShellCommandPolicy = "ask"; });
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ShowBarButton(true), Output);
        Assert.DoesNotContain(SettingsMenu.ShowBarButton(false), Output);
        pane.Dispose();
    }

    /// <summary>On a Mac 🧩 and 📅 are never drawn (2026-11-08, the review): with only them checked, <c>bar:</c> reads hidden.</summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_TheBarButton_ReadsHidden_OnAMac_WithOnlyServicesAndTasksChecked()
    {
        _settings.Update(d => d.ToolbarItems = ["services", "tasks"]);
        var (menu, pane) = PaneMenu();
        menu.ToolbarItemHere = id => ToolbarItems.IsHere(id, windows: false);
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ShowBarButton(false), Output);
        Assert.DoesNotContain(SettingsMenu.ShowBarButton(true), Output);
        pane.Dispose();
    }

    /// <summary>
    /// The Tool bar page's <c>bar:</c> button (2026-11-07, the user's ask): <c>h</c> hides the bar as <c>/toolbar</c> does, the items kept in
    /// the last list, the row's own notice; <c>h</c> again shows exactly them.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_TheBarButton_HidesKeepingTheItems_AndShowsThemAgain()
    {
        _settings.Update(d => d.ToolbarItems = ["usage", "memory"]);
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Push(Keys.Alt(SettingsMenu.ShowBarKey));   // hidden
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.ToolbarItems!);
        Assert.Equal(["usage", "memory"], _settings.Current.ToolbarLastItems);
        Assert.Contains(SettingsMenu.ShowBarButton(true), Output);
        Assert.Contains(SettingsMenu.ShowBarButton(false), Output);   // the page again, the button on the new state
        PaneMessage.AssertOnRule(Output, "Tool bar: off", whole: false);
        pane.Dispose();

        (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Push(Keys.Alt(SettingsMenu.ShowBarKey));   // shown again
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["usage", "memory"], _settings.Current.ToolbarItems);
        PaneMessage.AssertOnRule(Output, "Tool bar: 2 of 52", whole: false);   // of 52 until 📥 (2026-12-08); of 51 since the KV cache (2026-12-05); of 50 until 🐚 went (2026-12-01); of 49 until 💖 (2026-11-29)
        pane.Dispose();
    }

    /// <summary>
    /// The Performance bar page's <c>bar:</c> button (2026-11-07): as the Tool bar's, the look untouched; from a bar hidden with no last list
    /// it shows the default meters, as <c>/perfbar</c> does. Since 2026-11-21 the hidden page still draws the kept meters checked.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowPerformanceBar_TheBarButton_HidesKeepingTheMeters_AndShowsThemAgain()
    {
        _settings.Update(d => { d.PerformanceBarItems = ["cpu", "ram"]; d.PerformanceBarLook = "gauge"; });
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ShowPerformanceBar));
        Push(Keys.Enter);
        Push(Keys.Alt(SettingsMenu.ShowBarKey));
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.PerformanceBarItems!);
        Assert.Equal(["cpu", "ram"], _settings.Current.PerformanceBarLastItems);
        Assert.Equal("gauge", _settings.Current.PerformanceBarLook);
        Assert.Contains(SettingsMenu.ShowBarButton(false), Output);
        PaneMessage.AssertOnRule(Output, "Performance bar: " + NeonSidekick.Perf.PerfText.NoMeters, whole: false);
        string hiddenPage = Output[Output.LastIndexOf(SettingsMenu.ShowBarButton(false), StringComparison.Ordinal)..];
        Assert.Contains("[x] " + PerfBarItems.Title(PerfBarItems.Cpu), hiddenPage);
        Assert.Contains("[x] " + PerfBarItems.Title(PerfBarItems.Ram), hiddenPage);
        pane.Dispose();

        (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ShowPerformanceBar));
        Push(Keys.Enter);
        Push(Keys.Alt(SettingsMenu.ShowBarKey));
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["cpu", "ram"], _settings.Current.PerformanceBarItems);
        Assert.Equal("gauge", _settings.Current.PerformanceBarLook);
        pane.Dispose();

        _settings.Update(d => { d.PerformanceBarItems = []; d.PerformanceBarLastItems = null; });
        (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ShowPerformanceBar));
        Push(Keys.Enter);
        Push(Keys.Alt(SettingsMenu.ShowBarKey));
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(PerfBarItems.Resolve(null), PerfBarItems.Resolve(_settings.Current.PerformanceBarItems));
        pane.Dispose();
    }

    /// <summary>Opens the Toolbars tab's <paramref name="field"/> page (2026-11-21, the hidden-bar tests).</summary>
    private (SettingsMenu Menu, ScreenPane Pane) OpenBarPage(SettingsField field)
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(field));
        Push(Keys.Enter);
        return (menu, pane);
    }

    /// <summary>
    /// Hidden, the Performance bar page keeps the kept meters checked (2026-11-21, the user's ask, the home bar's shape): Space on GPU adds it
    /// to them, the bar staying hidden, and <c>h</c> shows all three.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowPerformanceBar_WhileHidden_ACheckJoinsTheKeptMeters_AndHShowsThem()
    {
        _settings.Update(d => { d.PerformanceBarItems = []; d.PerformanceBarLastItems = ["cpu", "ram"]; });
        var (menu, pane) = OpenBarPage(SettingsField.ShowPerformanceBar);
        Push(Keys.Down, Keys.Down, Keys.Char(' '));   // GPU
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("[x] " + PerfBarItems.Title(PerfBarItems.Cpu), Output);   // kept, checked (dim)
        Assert.Empty(_settings.Current.PerformanceBarItems!);
        Assert.Equal(["cpu", "ram", "gpu"], _settings.Current.PerformanceBarLastItems);
        pane.Dispose();

        (menu, pane) = OpenBarPage(SettingsField.ShowPerformanceBar);
        Push(Keys.Alt(SettingsMenu.ShowBarKey), Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Equal(["cpu", "ram", "gpu"], _settings.Current.PerformanceBarItems);
        pane.Dispose();
    }

    /// <summary>Hidden, select none empties the kept meters (2026-11-21): the rows go unchecked, and the next check shows the bar with it.</summary>
    [Fact]
    public async Task OnThePane_ShowPerformanceBar_WhileHidden_NoneEmptiesTheKept_ThenACheckShowsTheBar()
    {
        _settings.Update(d => { d.PerformanceBarItems = []; d.PerformanceBarLastItems = ["cpu", "ram"]; });
        var (menu, pane) = OpenBarPage(SettingsField.ShowPerformanceBar);
        Push(Keys.Alt(SettingsMenu.SelectNoneKey));
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.PerformanceBarItems!);
        Assert.Empty(_settings.Current.PerformanceBarLastItems!);
        pane.Dispose();

        (menu, pane) = OpenBarPage(SettingsField.ShowPerformanceBar);
        Push(Keys.Char(' '), Keys.Escape, Keys.Escape);   // CPU
        await menu.ShowAsync(CancellationToken.None);
        Assert.Equal(["cpu"], _settings.Current.PerformanceBarItems);
        Assert.Empty(_settings.Current.PerformanceBarLastItems!);
        pane.Dispose();
    }

    /// <summary>Hidden, <c>d</c> sets the kept meters, order and sides to the defaults and leaves the bar hidden; again, it saves nothing (2026-11-21).</summary>
    [Fact]
    public async Task OnThePane_ShowPerformanceBar_WhileHidden_DefaultsResetTheKept_AndLeaveTheBarHidden()
    {
        _settings.Update(d => { d.PerformanceBarItems = []; d.PerformanceBarLastItems = ["net"]; d.PerformanceBarLeft = ["cpu"]; });
        var (menu, pane) = OpenBarPage(SettingsField.ShowPerformanceBar);
        Push(Keys.Alt(SettingsMenu.DefaultsKey));
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.PerformanceBarItems!);
        Assert.Equal(PerfBarItems.Defaults, _settings.Current.PerformanceBarLastItems);
        Assert.Null(_settings.Current.PerformanceBarLeft);
        Assert.Null(_settings.Current.PerformanceBarOrder);
        pane.Dispose();

        (menu, pane) = OpenBarPage(SettingsField.ShowPerformanceBar);
        Push(Keys.Alt(SettingsMenu.DefaultsKey), Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Empty(_settings.Current.PerformanceBarItems!);   // still hidden: the kept list was the defaults already
        Assert.Equal(PerfBarItems.Defaults, _settings.Current.PerformanceBarLastItems);
        pane.Dispose();
    }

    /// <summary>
    /// A tool bar hidden with no kept list (2026-11-21) reads hidden with the default items checked, as <c>h</c> then brings them back.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_HiddenWithNoKeptList_ChecksTheDefaults_AndHShowsThem()
    {
        _settings.Update(d => { d.ToolbarItems = []; d.ToolbarLastItems = null; });
        var (menu, pane) = OpenBarPage(SettingsField.ToolbarItems);
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        string row = Spectre.Console.Markup.Remove(ToolbarItems.Label(ToolbarItems.Settings, true));
        string title = ToolbarItems.Title(ToolbarItems.Settings);
        Assert.Contains(row[..(row.IndexOf(title, StringComparison.Ordinal) + title.Length)], Output);
        Assert.Contains(SettingsMenu.ShowBarButton(false), Output);
        pane.Dispose();

        (menu, pane) = OpenBarPage(SettingsField.ToolbarItems);
        Push(Keys.Alt(SettingsMenu.ShowBarKey), Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Equal(ToolbarItems.Resolve(null), ToolbarItems.Resolve(_settings.Current.ToolbarItems));
        pane.Dispose();
    }

    /// <summary>
    /// Hidden, the Tool bar page's Delete, Space and + divider edit the kept items (2026-11-21), the bar staying hidden; <c>h</c> shows the
    /// edited set.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_WhileHidden_DeleteSpaceAndADivider_EditTheKeptItems()
    {
        _settings.Update(d => { d.ToolbarItems = []; d.ToolbarLastItems = ["settings", "usage"]; });
        var (menu, pane) = OpenBarPage(SettingsField.ToolbarItems);
        var delete = new ConsoleKeyInfo('\0', ConsoleKey.Delete, shift: false, alt: false, control: false);
        Push(delete);                                   // settings (the first row) off
        Push(Keys.Down, Keys.Char(' '));                // tools on (the default order's second since 2026-11-23)
        Push(Keys.Alt(SettingsMenu.DividerKey));       // a divider after it
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.ToolbarItems!);
        Assert.Equal(["tools", "usage"], _settings.Current.ToolbarLastItems);
        Assert.NotNull(_settings.Current.ToolbarOrder);   // the divider made the order its own
        pane.Dispose();

        (menu, pane) = OpenBarPage(SettingsField.ToolbarItems);
        Push(Keys.Alt(SettingsMenu.ShowBarKey), Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Equal(["tools", "usage"], _settings.Current.ToolbarItems);
        Assert.NotNull(_settings.Current.ToolbarOrder);
        pane.Dispose();
    }

    /// <summary>Shown, unchecking the only checked item empties the kept items too (2026-11-21): no stale list to read as hidden.</summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_UncheckingTheLastItemWhileShown_EmptiesTheKeptItemsToo()
    {
        _settings.Update(d => { d.ToolbarItems = ["settings"]; d.ToolbarLastItems = ["settings"]; });   // settings, the first row
        var (menu, pane) = OpenBarPage(SettingsField.ToolbarItems);
        Push(Keys.Char(' '), Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.ToolbarItems!);
        Assert.Empty(_settings.Current.ToolbarLastItems!);
        pane.Dispose();
    }

    /// <summary>The Status bar page has no <c>bar:</c> button (2026-11-07): its spinner is always on, so the bar never hides; <c>h</c> does nothing.</summary>
    [Fact]
    public async Task OnThePane_StatusBarItems_HasNoBarButton()
    {
        var before = _settings.Current.StatusBarItems;
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.StatusBarItems));
        Push(Keys.Enter);
        Push(Keys.Char(SettingsMenu.ShowBarKey));
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(before, _settings.Current.StatusBarItems);
        Assert.DoesNotContain(SettingsMenu.ShowBarButton(true), Output);
        Assert.DoesNotContain(SettingsMenu.ShowBarButton(false), Output);
        pane.Dispose();
    }

    /// <summary>
    /// Checked back to exactly the defaults (later on 2026-09-29): saved as null, so the profile follows them; every item was
    /// null until the defaults narrowed that day.
    /// </summary>
    [Fact]
    public async Task OnThePane_ShowToolbar_TheDefaultsAgain_SaveNull()
    {
        _settings.Update(d => d.ToolbarItems = [.. ToolbarItems.Defaults.Where(id => id != ToolbarItems.Path)]);   // from the defaults since 2026-11-07: a hand copy fell behind them
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Layout);
        Down(SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList().IndexOf(SettingsField.ToolbarItems));
        Push(Keys.Enter);
        Down(ToolbarItems.DefaultOrder.Length - 3);
        Push(Keys.Char(' '));                   // the path back (third from the end since 2026-12-05, before the KV cache and the name; the last but the name since 2026-10-12): the defaults
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Null(_settings.Current.ToolbarItems);
        PaneMessage.AssertOnRule(Output, "Tool bar: 20 of 52", whole: false);   // of 52 until 📥 (2026-12-08); of 51 since the KV cache (2026-12-05); 19 of 50 until 🐚 went (2026-12-01); of 49 until 💖 (2026-11-29); 17 of 49 until 2026-11-23; 14 of 49 until 🪄, 📊 and 🙋 became defaults and 🎭 went (2026-11-07); of 48 until 🪄 (2026-11-01)
        pane.Dispose();
    }

    [Fact]
    public async Task QueueMode_IsRow68_APicker_AutomaticByDefault_PersistsAndNeedsNoReconnect()
    {
        // 2026-09-18: the General tab's row under Working directory (the user's place); read at each Enter. A picker of three since
        // 2026-10-09 (the toggle Queue messages before, the user's call).
        Assert.Equal("automatic", _settings.Current.QueueMode);
        Down(67);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // the picker opens on automatic (the first row)
        Push(Keys.Down, Keys.Enter);                // manual
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("manual", _settings.Current.QueueMode);
        Assert.Contains(Breadcrumb("Queue mode"), Output);
        Assert.Contains("  · Queue mode: manual", Output);
        Assert.Contains("messages sent during a reply are queued and sent when it ends", Output);
        Assert.Contains("messages are always queued and sent one at a time with ➤ send on /queue", Output);
        Assert.Contains("no queue: a line sent during a reply goes when it ends, unlisted", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public async Task QueueCancelMode_IsRow69_TheLast_APicker_HoldByDefault_PersistsAndNeedsNoReconnect()
    {
        // 2026-09-18: the enum's last member, the General tab's row under Queue mode; read when a turn ends. Hold by default (empty from 2026-09-20
        // until 2026-12-12, the user's calls).
        Assert.Equal("hold", _settings.Current.QueueCancelMode);
        Down(68);   // one up: the scan setting went, 2026-12-11
        Push(Keys.Enter);                           // the picker opens on hold (the first row)
        Push(Keys.Down, Keys.Down, Keys.Enter);     // empty
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("empty", _settings.Current.QueueCancelMode);
        Assert.Contains(Breadcrumb("Queue cancel mode"), Output);
        Assert.Contains("  · Queue cancel mode: empty", Output);
        Assert.Contains("a canceled reply holds the queue; your next message runs first, then it resumes", Output);
        Assert.Contains("a canceled reply sends the next queued message at once", Output);
        Assert.Contains("a canceled reply drops every queued message", Output);
        Assert.Equal(0, _synth.ListCalls);
    }

    [Fact]
    public void IsOn_ReadsEveryToggle_AndAgreesWithFieldValue()
    {
        var data = new AppSettingsData();
        foreach (var field in Enum.GetValues<SettingsField>())
        {
            if (SettingsMenu.IsToggle(field))
            {
                Assert.Equal(field == SettingsField.ShellIsolation ? NeonSidekick.Shell.ShellText.IsolationState(SettingsMenu.IsOn(field, data))   // its own words (2026-12-04)
                    : SettingsMenu.IsOn(field, data) ? "on" : "off", SettingsMenu.FieldValue(field, data, _settings.ProfileDirectory, null));
            }
            else
            {
                Assert.False(SettingsMenu.IsOn(field, data));
            }
        }

        Assert.False(SettingsMenu.IsOn(SettingsField.LlmUseFunVerbs, data));
        Assert.False(SettingsMenu.IsOn(SettingsField.LlmShowThinking, data));   // off by default since 2026-12-06
    }

    [Fact]
    public async Task Toggle_TheSavedValuePickedAgain_IsUnchanged_AndEscapeKeeps()
    {
        _settings.Update(d => d.MemoryMode = MemoryMode.ReadWrite);   // the walk counts from read-write (read-only the default since 2026-11-20)
        Down(1);
        Push(Keys.Enter, Keys.Enter);           // Memory mode: the page opens on read-write, read-write picked again (a picker since 2026-10-04)
        Push(Keys.Enter, Keys.Escape);          // the page again, ESC
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));

        Assert.Equal("read-write", _settings.Current.MemoryMode);
        Assert.Single(Output.Split(SettingsMenu.UnchangedNotice).Skip(1));   // the value picked again alone: Esc says nothing (2026-12-20)
        Assert.DoesNotContain("Memory mode: read-write", Output);
        Assert.Contains(SettingsMenu.PromptTitle(Breadcrumb("Memory mode"), SettingsMenu.PickKeys), Output);
        Assert.Contains(MemoryMode.Describe("off"), Output);
    }

    [Fact]
    public async Task Toggle_LlmTools_TheSavedValuePickedAgain_ClearsNothing()
    {
        Down(29);
        Push(Keys.Enter, Keys.Enter, Keys.Escape);   // Model › Offer tools: on picked again

        Assert.Equal(SettingsChanges.None, await _menu.ShowAsync(CancellationToken.None));
        Assert.True(_settings.Current.LlmOfferTools);
    }

    [Fact]
    public async Task OnThePane_TheSttInputRow_IsAPicker_AVoiceChange()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice, SettingsField.SttInput);
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Escape);   // off under the cursor, on picked

        Assert.Equal(SettingsChanges.Voice, await menu.ShowAsync(CancellationToken.None));

        Assert.True(_settings.Current.SttInput);
        Assert.Contains("\n" + Titled(GroupBreadcrumb(SettingsTab.Voice, "STT input")) + "\n \n  on  " + SettingsMenu.ToggleDescribe(SettingsField.SttInput, true) + "\n▸ off " + SettingsMenu.ToggleDescribe(SettingsField.SttInput, false) + "\n", Output);
        PaneMessage.AssertOnRule(Output, "STT input: on", "\n" + Head(SettingsTab.Voice) + "\n \n");
        Assert.Contains("\n" + MenuLayout.Heading("Speech-to-text", 120) + "\n▸ Input                        on\n", Output);
        pane.Dispose();
    }

    /// <summary>STT destination (2026-10-02, the user's ask): the STT tab's second row, a picker over chat and draft — no reconnect.</summary>
    [Fact]
    public async Task OnThePane_TheSttDestinationRow_IsAPicker_NoReconnect()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice, SettingsField.SttDestination);
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // chat under the cursor, draft picked

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("draft", _settings.Current.SttDestination);
        Assert.Contains("chat   " + SttDestinationMode.Describe("chat"), Output);
        Assert.Contains("draft  " + SttDestinationMode.Describe("draft"), Output);
        pane.Dispose();
    }

    /// <summary>Space on a settings row (2026-10-04, the UI review: a flip took Enter, an arrow and Enter): a switch flips and saves at once, no page; any other row does nothing.</summary>
    [Fact]
    public async Task OnThePane_SpaceFlipsASwitch_AndIsNothingOnAnotherRow()
    {
        var (menu, pane) = PaneMenu();
        Down(Array.IndexOf(SettingsMenu.TabFields[(int)SettingsTab.Interface].ToArray(), SettingsField.KeepMessageHistory));
        Push(Keys.Char(' '));                    // Interface › Message history: off at once (/copy user prompt until it retired, 2026-12-05)
        Push(Keys.Up, Keys.Char(' '));           // Queue cancel mode: a picker, nothing
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.KeepMessageHistory);
        Assert.Equal("hold", _settings.Current.QueueCancelMode);   // the default since 2026-12-12, untouched
        PaneMessage.AssertOnRule(Output, "Message history: off");
        Assert.DoesNotContain(Breadcrumb("Interface › Message history"), Output);   // no page
        Assert.DoesNotContain(Breadcrumb("Queue cancel mode"), Output);
        pane.Dispose();
    }

    /// <summary>Space keeps a toggle page's rules: the interrupt needs the wake word (refused with its notice), the wake word going off takes the interrupt with it.</summary>
    [Fact]
    public async Task OnThePane_SpaceKeepsTheTogglesRules()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Voice, SettingsField.SttInterrupt);
        Push(Keys.Char(' '));                    // the interrupt without the wake word: refused
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.SttInterrupt);
        PaneMessage.AssertOnRule(Output, ChatScreen.InterruptNeedsWakeNotice, whole: false);
        pane.Dispose();
    }

    /// <summary>The long tabs' sections and the rows' names on a /settings tab (2026-10-04, the UI review), pinned.</summary>
    [Fact]
    public void Sections_RowNames_AndTheFooter_ArePinned()
    {
        Assert.Equal(["Workspace", "Theme", "Input", "Queue", "Transcript", "Folding", "Diffs", "Updates"], SettingsMenu.TabSections[SettingsTab.Interface].Select(s => s.Title));   // eight since 2026-12-28 (Folding and Diffs off /tools › Core › Options); six since later on 2026-12-05 (a message's way: Input, Queue, Transcript; Workspace was Profile); eight from 2026-12-05 (Thumbnails folded into Replies, Layout the Layout tab's); ten from 2026-12-04 (the user's picks); Who and where, Input line, Transcript, Screen and Outside apps until then   // Tool bars the Toolbars tab since 2026-11-21
        Assert.Equal(["Header", "Menus", "Bars", "Order"], SettingsMenu.TabSections[SettingsTab.Layout].Select(s => s.Title));   // screen order since 2026-12-05 (the user's pick); Bars and Order from 2026-11-21, the user's headings
        Assert.Equal([SettingsField.ShowHeader, SettingsField.MenuMaxHeight, SettingsField.HintsBar, SettingsField.BarOrder], SettingsMenu.TabSections[SettingsTab.Layout].Select(s => s.First));
        Assert.Equal(["Connection", "Tools and limits", "Context", "Pictures and verbs"], SettingsMenu.TabSections[SettingsTab.Llm].Select(s => s.Title));   // Plan mode, Ralph loop and Code audit on Automation since 2026-10-21
        Assert.Equal(["Plan", "Gap review", "Code audit", "Gap reviews and code audits", "Ralph loop"], SettingsMenu.TabSections[SettingsTab.Plans].Select(s => s.Title));   // Plan mode and no fourth until 2026-11-23; Plan first since 2026-12-08
        Assert.Equal(SettingsField.PlanSizeLimit, SettingsMenu.TabSections[SettingsTab.Plans][0].First);   // Plan over the tab's first row (Gap review until 2026-12-08)   // the Model tab's runs, on Common since 2026-10-10; Plan mode since 2026-10-17; Ralph loop since 2026-10-18
        Assert.Equal(["OpenAI-compatible servers"], SettingsMenu.TabSections[SettingsTab.SelfHosted].Select(s => s.Title));   // 2026-12-18, the user's pick
        Assert.Equal(["All local servers"], SettingsMenu.TabSections[SettingsTab.LocalSampling].Select(s => s.Title));   // one heading, the user's ask
        Assert.Equal(SettingsField.LlmOneLocalModel, SettingsMenu.TabSections[SettingsTab.Llm][0].First);   // Connection over One local model since 2026-12-12 (over the URL until then; the scan mode until 2026-10-10)
        Assert.Equal(SettingsField.LlmServers, SettingsMenu.TabSections[SettingsTab.SelfHosted][0].First);   // the scan setting's until 2026-12-11
        Assert.Equal(["Threads and servers", "Pace", "Pictures", "Tools and skills", "Memory", "Seeing", "Context"], SettingsMenu.TabSections[SettingsTab.BotChat].Select(s => s.Title));
        // Every other tab's, later on 2026-10-10 (the user's ask: the same look everywhere, and the Anthropic tab saying whose row is whose).
        Assert.Equal(["Server and models", "Loading", "Context", "GPU", "Vision and drafting"], SettingsMenu.TabSections[SettingsTab.Embedded].Select(s => s.Title));   // five since 2026-12-04 (the user's picks); GPU and memory held the middle three until then
        Assert.Equal(["Containers", "Starting and stopping"], SettingsMenu.TabSections[SettingsTab.Docker].Select(s => s.Title));
        Assert.Equal(["Anthropic API", "Claude Code", "/claude command"], SettingsMenu.TabSections[SettingsTab.Anthropic].Select(s => s.Title));   // the API first and one Claude Code section since 2026-12-12
        Assert.Equal(["Connection"], SettingsMenu.TabSections[SettingsTab.OpenAI].Select(s => s.Title));   // one section since 2026-12-12 (Requests until then)
        Assert.Equal(["Text-to-speech", "Voices", "Speech-to-text", "Wake word", "Interruptions"], SettingsMenu.TabSections[SettingsTab.Voice].Select(s => s.Title));   // two tabs, TTS and STT, until 2026-12-29
        Assert.Equal(["Saving", "Titles", "Private"], SettingsMenu.TabSections[SettingsTab.Sessions].Select(s => s.Title));   // Private 2026-11-25   // Search tool /tools › Core › Sessions since 2026-11-21
        Assert.Equal(["Server", "Guardrails", "Page"], SettingsMenu.TabSections[SettingsTab.WebUi].Select(s => s.Title));   // 2026-10-16, the user's ask
        Assert.Equal(["Advisors", "Asking", "Threads and servers"], SettingsMenu.TabSections[SettingsTab.Advisors].Select(s => s.Title));
        Assert.Equal(Enum.GetValues<SettingsTab>(), SettingsMenu.TabSections.Keys.Order());   // every tab headed
        Assert.All(SettingsMenu.TabSections, tab => Assert.Equal(SettingsMenu.TabFields[(int)tab.Key][0], tab.Value[0].First));   // each opens on a heading
        Assert.All(SettingsMenu.TabSections, tab => Assert.All(tab.Value, s => Assert.Contains(s.First, SettingsMenu.TabFields[(int)tab.Key])));
        // The rows: a heading is null, every field once and in the tab's order.
        var general = SettingsMenu.TabRows((int)SettingsTab.Interface);
        Assert.Null(general[0]);
        Assert.Equal(SettingsField.Profile, general[1]);
        Assert.Equal(SettingsMenu.TabFields[(int)SettingsTab.Interface], general.OfType<SettingsField>());
        Assert.Equal(15, general.Count(r => r is null));   // eight headings and seven gaps since 2026-12-28 (Folding and Diffs before Updates, off /tools › Core › Options); six headings and five gaps since later on 2026-12-05 (Workspace, Theme, Input, Queue, Transcript, Updates); eight and seven earlier that day; ten headings and nine gaps from 2026-12-04 (the user's picks); five headings since Tool bars became the Toolbars tab, 2026-11-21 (the sixth from later on 2026-10-12), and a gap before each but the first (2026-12-02)
        Assert.Equal(SettingsMenu.TabFields[(int)SettingsTab.Voice].Count + 9, SettingsMenu.TabRows((int)SettingsTab.Voice).Count);   // five headings and the four gaps between them since 2026-12-29
        Assert.Equal(SettingsMenu.TabFields[(int)SettingsTab.Voice], SettingsMenu.TabRows((int)SettingsTab.Voice).OfType<SettingsField>());
        Assert.Equal(1, SettingsMenu.RowOf((int)SettingsTab.Interface, SettingsField.Profile));
        Assert.Equal(-1, SettingsMenu.RowOf((int)SettingsTab.Interface, SettingsField.LlmUrl));
        // The names: the tab's title off the front, the first letter raised; anything else whole.
        Assert.Equal("Servers", SettingsMenu.RowName(SettingsField.BotChatLlmMode, "Botchat"));   // "LLM mode" until 2026-12-05
        // The Voice tab (2026-12-29): "TTS " or "STT " goes, never the tab's own word, and no two rows read alike.
        Assert.Equal("Output", SettingsMenu.RowName(SettingsField.TtsOutput, SettingsMenu.VoiceTabTitle));
        Assert.Equal("Voice preview", SettingsMenu.RowName(SettingsField.TtsVoicePreview, SettingsMenu.VoiceTabTitle));
        var voiceRows = SettingsMenu.TabFields[(int)SettingsTab.Voice].Select(f => SettingsMenu.RowName(f, SettingsMenu.VoiceTabTitle)).ToList();
        Assert.Equal(voiceRows.Count, voiceRows.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(voiceRows, r => Assert.False(r.StartsWith("TTS ", StringComparison.Ordinal) || r.StartsWith("STT ", StringComparison.Ordinal), r));
        Assert.Equal("Servers enabled", SettingsMenu.RowName(SettingsField.DockerServers, "Docker"));
        Assert.Equal("Saved servers", SettingsMenu.RowName(SettingsField.LlmServers, SettingsMenu.SelfHostedTabTitle));   // whole on the Http tab (2026-10-10)
        Assert.Equal("Session logging", SettingsMenu.RowName(SettingsField.SessionLogging, "Sessions"));
        Assert.Equal("Theme", SettingsMenu.RowName(SettingsField.Theme, SettingsMenu.InterfaceTabTitle));
        // The footer: the brief without its Markdown, the default on its own line.
        var footer = SettingsMenu.FieldFooter(SettingsField.MemoryMode);
        Assert.DoesNotContain("`", footer.Text);
        Assert.StartsWith("The model's long-term memory. read-write", footer.Text);   // the brief, not the manual's text, since 2026-11-08
        Assert.Equal("Default: read-only", footer.Last);   // read-write until 2026-11-20
        Assert.Equal("a b c", SettingsMenu.PlainHelp("`a` *b* c"));
    }

    /// <summary>
    /// The other panes' menus are headed as /settings' tabs are (2026-10-10, the user's ask): every /tools, /skills and /mcp menu, each
    /// opening on a heading over a field of its own; the rows map back to the fields with a null for each heading. Pinned.
    /// </summary>
    [Fact]
    public void ThePanesMenus_AreHeaded_AsTheSettingsTabsAre()
    {
        Assert.Equal(SettingsMenu.ToolsTabFields.Count, SettingsMenu.ToolsMenuSections.Count);
        Assert.Equal(SettingsMenu.SkillsTabFields.Count, SettingsMenu.SkillsMenuSections.Count);
        Assert.Equal(SettingsMenu.McpTabFields.Count, SettingsMenu.McpMenuSections.Count);
        Assert.Equal(SettingsMenu.CommandsTabFields.Count, SettingsMenu.CommandsMenuSections.Count);
        var menus = SettingsMenu.ToolsTabFields.Zip(SettingsMenu.ToolsMenuSections)
            .Concat(SettingsMenu.SkillsTabFields.Zip(SettingsMenu.SkillsMenuSections))
            .Concat(SettingsMenu.McpTabFields.Zip(SettingsMenu.McpMenuSections))
            .Concat(SettingsMenu.CommandsTabFields.Zip(SettingsMenu.CommandsMenuSections));
        Assert.All(menus, menu =>
        {
            var (fields, sections) = menu;
            Assert.Equal(fields[0], sections[0].First);   // each opens on a heading
            Assert.All(sections, s => Assert.Contains(s.First, fields));
            var rows = SettingsMenu.SectionedRows(fields, sections);
            Assert.Equal(fields, rows.OfType<SettingsField>());
            Assert.Equal((2 * sections.Count) - 1, rows.Count(r => r is null));   // each heading, and a gap before each but the first (2026-12-02)
        });

        // A few by name.
        Assert.Equal(["Questions", "Limits"], SettingsMenu.ToolsMenuSections[0].Select(s => s.Title));
        Assert.Equal(["Web", "Browser", "Search", "Metasearch", "SearXNG (external)", "Downloads"], SettingsMenu.ToolsMenuSections[ToolsText.MenuIndex(ToolsText.WebTabTitle)].Select(s => s.Title));
        Assert.Equal(["Policy", "Police", "Isolation", "Commands", "Scripts"], SettingsMenu.ToolsMenuSections[2].Select(s => s.Title));
        Assert.Equal(["Access", "Connections", "Queries"], SettingsMenu.ToolsMenuSections[ToolsText.MenuIndex(ToolsText.SqlTabTitle)].Select(s => s.Title));
        Assert.Equal(["Connection", "Search", "Playing"], SettingsMenu.ToolsMenuSections[ToolsText.MenuIndex(ToolsText.YouTubeTabTitle)].Select(s => s.Title));
        Assert.Equal(["Sources", "Project notes", "Prompt"], SettingsMenu.SkillsMenuSections[0].Select(s => s.Title));   // Project notes since 2026-11-30 (Project file no skill source)
        Assert.Equal(["Skills", "Commands"], SettingsMenu.ToolsMenuSections[ToolsText.MenuIndex(ToolsText.SkillsMenuTitle)].Select(s => s.Title));   // Core › Skills, 2026-11-30; Commands since 2026-12-20
        Assert.Equal([SettingsField.AgentSkills, SettingsField.SkillEditor, SettingsField.CommandEditor], SettingsMenu.ToolsTabFields[ToolsText.MenuIndex(ToolsText.SkillsMenuTitle)]);   // Command editor since 2026-12-13   // Reflection › Auto-run back on /skills › Reflection since 2026-12-02
        Assert.Equal(["When it runs", "What it reads", "Where it runs", "Effort", "What it may change"], SettingsMenu.SkillsMenuSections[1].Select(s => s.Title));   // Where it runs since 2026-12-11 (Reflection › Profile)   // 2026-11-28 (Learning, What it reads, Pace, What it may change from 2026-10-10)
        Assert.Equal(["Servers", "Pictures"], SettingsMenu.McpMenuSections[0].Select(s => s.Title));
        Assert.Equal(["Sources"], SettingsMenu.CommandsMenuSections[0].Select(s => s.Title));   // /commands' Options (2026-11-29)

        // The rows moved to sit under their headings: YouTube's playing pair after the search rows, the reflection's sessions switch under What it reads.
        Assert.Equal([SettingsField.YouTubeOpenLinksIn, SettingsField.YouTubeAutoplay, SettingsField.YouTubeVoice], SettingsMenu.ToolsTabFields[ToolsText.MenuIndex(ToolsText.YouTubeTabTitle)].TakeLast(3));
        Assert.Equal([SettingsField.ReflectionWindow, SettingsField.ReflectionIncludesSessions], SettingsMenu.SkillsTabFields[1].Skip(5).Take(2));   // Reflection › Auto-run back first on 2026-12-02 (to Core › Skills from 2026-11-30); What it reads since 2026-11-28 (after the max requests from 2026-10-10)

        // A row back to its field: a heading and past the rows are null.
        var ask = SettingsMenu.ToolsTabFields[0];
        var askSections = SettingsMenu.ToolsMenuSections[0];
        Assert.Null(SettingsMenu.SectionedField(ask, askSections, 0));
        Assert.Equal(SettingsField.AskUser, SettingsMenu.SectionedField(ask, askSections, 1));
        Assert.Equal(SettingsField.AskRepeatGuard, SettingsMenu.SectionedField(ask, askSections, 2));
        Assert.Null(SettingsMenu.SectionedField(ask, askSections, 3));   // the gap (2026-12-02)
        Assert.Null(SettingsMenu.SectionedField(ask, askSections, 4));   // the Limits heading
        Assert.Equal(SettingsField.AskMaxQuestions, SettingsMenu.SectionedField(ask, askSections, 5));
        Assert.Equal(SettingsField.AskMaxChoices, SettingsMenu.SectionedField(ask, askSections, 6));
        Assert.Null(SettingsMenu.SectionedField(ask, askSections, 7));
        Assert.Null(SettingsMenu.SectionedField(ask, askSections, -1));
        Assert.Equal(ask.Cast<SettingsField?>(), SettingsMenu.SectionedRows(ask, null));
    }

    /// <summary>
    /// /settings &lt;words&gt; (2026-10-04, the UI review): every pane's settings searched, each found row with its value and where it
    /// lives; Enter edits it there as its tab would; the first ESC clears the words, the next closes.
    /// </summary>
    [Fact]
    public async Task OnThePane_Words_SearchEverySetting_AndEnterEditsTheRowFound()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter, Keys.Down, Keys.Enter);   // Interface › Message history: its page, off picked (/copy user prompt until 2026-12-05)
        Push(Keys.Escape, Keys.Escape);            // the words cleared, then closed

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None, midTurn: false, words: "keep message history"));

        Assert.False(_settings.Current.KeepMessageHistory);
        Assert.Contains(Titled(Breadcrumb(SettingsMenu.SearchCrumbLabel("keep message history"))), Output);
        Assert.Matches(@"▸ Message history +on +/settings › Client › Interface", Output);   // the value column aligned (2026-11-24)
        PaneMessage.AssertOnRule(Output, "Message history: off", whole: false);
        Assert.Contains(SettingsMenu.SearchEmptyLine, Output);   // the words cleared
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    /// <summary>A letter typed on a settings tab starts the search with it (2026-10-04); ESC twice comes back to the tab.</summary>
    [Fact]
    public async Task OnThePane_ALetterTypedOnATab_StartsTheSearch_AndTheTabComesBack()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('w'), Keys.Char('a'), Keys.Char('k'), Keys.Char('e'));   // the search, refined as typed
        Push(Keys.Escape, Keys.Escape);   // the words cleared, then the search closed: the tab again
        Push(Keys.Escape);                // the menu closed

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Contains(Titled(Breadcrumb(SettingsMenu.SearchCrumbLabel(""))), Output);   // the first ESC: the words gone (the four letters arrived as one run)
        Assert.Contains(Titled(Breadcrumb(SettingsMenu.SearchCrumbLabel("wake"))), Output);
        Assert.Matches(@"▸ STT wake +off +/settings › Client › Voice", Output);   // the value column aligned (2026-11-24)
        Assert.True(Output.LastIndexOf(SettingsMenu.SettingsTabKeys, StringComparison.Ordinal) > Output.LastIndexOf(SettingsMenu.SearchKeys, StringComparison.Ordinal));   // the tab came back after the search
        pane.Dispose();
    }

    /// <summary>
    /// The changed settings (2026-10-04): a value is changed when the menu shows it unlike a fresh profile's; put back to its default,
    /// the properties that move its row return to a fresh profile's, with the row's notice; the profile row is never changed.
    /// </summary>
    [Fact]
    public async Task Changed_IsAgainstAFreshProfile_AndAResetPutsTheDefaultBack()
    {
        var (menu, pane) = PaneMenu();
        _settings.Update(d => d.TtsSpeed = 1.5);
        string dir = _settings.ProfileDirectory;

        Assert.True(SettingsMenu.IsChanged(SettingsField.TtsSpeed, _settings.Current, dir));
        Assert.False(SettingsMenu.IsChanged(SettingsField.Profile, _settings.Current, dir));
        Assert.False(SettingsMenu.IsChanged(SettingsField.WorkingDirectory, new AppSettingsData(), dir));
        Assert.Equal(["TtsSpeed"], SettingsMenu.DefaultingProperties(SettingsField.TtsSpeed, _settings.Current, dir).Select(p => p.Name));
        Assert.Empty(SettingsMenu.DefaultingProperties(SettingsField.KeepMessageHistory, new AppSettingsData(), dir));

        Assert.True(menu.ResetToDefault(SettingsField.TtsSpeed));
        Assert.Equal(new AppSettingsData().TtsSpeed, _settings.Current.TtsSpeed);
        Assert.False(menu.ResetToDefault(SettingsField.TtsSpeed));   // already there: unchanged
        Assert.Equal(SettingsMenu.FieldFooter(SettingsField.TtsSpeed).Last + SettingsMenu.ChangedNote, menu.FieldFooter(SettingsField.TtsSpeed, new AppSettingsData { TtsSpeed = 1.5 }).Last);
        Assert.Equal(SettingsMenu.FieldFooter(SettingsField.TtsSpeed), menu.FieldFooter(SettingsField.TtsSpeed, new AppSettingsData()));
        pane.Dispose();
    }

    /// <summary>
    /// <c>Profile monitor setup</c> (2026-11-30): its value is the setup's name or none, never the setups list, so a saved setup doesn't mark it
    /// changed, and R puts back only the pick, the setups kept.
    /// </summary>
    [Fact]
    public void ProfileMonitorSetup_IsChangedOnlyByThePick_AndRKeepsTheSetups()
    {
        var (menu, pane) = PaneMenu();
        string dir = _settings.ProfileDirectory;
        _settings.Update(d => d.MonitorSetups = [new("desk", null, [])]);
        Assert.Equal("none", SettingsMenu.FieldValue(SettingsField.MonitorProfileSetup, _settings.Current, dir));
        Assert.False(SettingsMenu.IsChanged(SettingsField.MonitorProfileSetup, _settings.Current, dir));

        _settings.Update(d => d.MonitorProfileSetup = " desk ");
        Assert.Equal("desk", SettingsMenu.FieldValue(SettingsField.MonitorProfileSetup, _settings.Current, dir));
        Assert.True(SettingsMenu.IsChanged(SettingsField.MonitorProfileSetup, _settings.Current, dir));
        Assert.Equal(["MonitorProfileSetup"], SettingsMenu.DefaultingProperties(SettingsField.MonitorProfileSetup, _settings.Current, dir).Select(p => p.Name));

        Assert.True(menu.ResetToDefault(SettingsField.MonitorProfileSetup));
        Assert.Null(_settings.Current.MonitorProfileSetup);
        Assert.Equal("desk", Assert.Single(_settings.Current.MonitorSetups!).Name);
        pane.Dispose();
    }

    /// <summary>
    /// Skill editor (2026-11-30) is a row over <c>ToolsDisabled</c>, no property of its own: R takes only <c>skill_editor</c> off the list,
    /// every other switched-off tool staying off.
    /// </summary>
    [Fact]
    public void ResetSkillEditor_LeavesTheOtherSwitchedOffTools()
    {
        var (menu, pane) = PaneMenu();
        string dir = _settings.ProfileDirectory;
        _settings.Update(d => d.ToolsDisabled = [NeonSidekick.Llm.Tools.SkillEditorTool.ToolName, "web_fetch"]);
        Assert.False(SettingsMenu.IsOn(SettingsField.SkillEditor, _settings.Current));
        Assert.True(SettingsMenu.IsChanged(SettingsField.SkillEditor, _settings.Current, dir));

        Assert.True(menu.ResetToDefault(SettingsField.SkillEditor));
        Assert.Equal(["web_fetch"], _settings.Current.ToolsDisabled);
        Assert.True(SettingsMenu.IsOn(SettingsField.SkillEditor, _settings.Current));
        Assert.False(menu.ResetToDefault(SettingsField.SkillEditor));   // already on: unchanged
        Assert.Equal(["web_fetch"], _settings.Current.ToolsDisabled);
        pane.Dispose();
    }

    /// <summary>The screen's allow list over this fixture's store, as ChatScreen builds it, set on <paramref name="menu"/>.</summary>
    private NeonSidekick.Shell.CommandAllowList SessionAllows(SettingsMenu menu)
    {
        var list = new NeonSidekick.Shell.CommandAllowList(() => _settings.Current.ShellCommandAllowed, merged => _settings.Update(d => d.ShellCommandAllowed = [.. merged]));
        menu.SessionAllows = list;
        return list;
    }

    /// <summary>
    /// 2026-11-23: a prefix Allow always saved this run, then reset in /settings › Changed (or overwritten by a pull, a bare update), asks
    /// again and never shows under This session; a prefix allowed only for the session survives.
    /// </summary>
    [Fact]
    public void ADropFromTheSavedList_ForgetsTheSessionsCopy_ResetOrBareUpdate()
    {
        var (menu, pane) = PaneMenu();
        var list = SessionAllows(menu);
        list.AllowSession(["zip"]);
        list.AllowPermanently(["python"]);

        Assert.True(menu.ResetToDefault(SettingsField.ShellCommandAllowed));
        Assert.Empty(_settings.Current.ShellCommandAllowed);
        Assert.False(list.IsAllowed("python"));
        Assert.Equal(["zip"], list.SessionOnly());

        list.AllowPermanently(["python"]);
        _settings.Update(d => d.ShellCommandAllowed = []);   // as a section pull's overwrite does
        Assert.False(list.IsAllowed("python"));
        Assert.True(list.IsAllowed("zip"));
        pane.Dispose();
    }

    /// <summary>
    /// Without the pane (2026-12-01): the empty list's one choice is the add row, and Enter on it opens the prompt line instead of
    /// leaving (the empty list's pick was "back" until then); a typed command saves the reader's prefix, and the list comes back.
    /// </summary>
    [Fact]
    public async Task EditAllowedCommands_WithoutThePane_TheAddRow_SavesThePrefix_AndTheListComesBack()
    {
        _settings.Update(d => d.ShellDefault = "powershell");
        Push(Keys.Enter);                                                  // the add row, the only choice
        Push([.. "git push origin main".Select(Keys.Char), Keys.Enter]);   // the prompt line
        Push(Keys.Escape);                                                 // the list again: Esc

        Assert.True(await _menu.EditAllowedCommandsAsync(CancellationToken.None));

        Assert.Equal(["git push"], _settings.Current.ShellCommandAllowed);
        Assert.Contains(SettingsMenu.AddAllowedCommandRow, Output);
        Assert.DoesNotContain(SettingsMenu.NoAllowedCommandsRow, Output);
        Assert.Contains(SettingsMenu.AllowedAddedNotice(["git push"], []), Output);
    }

    /// <summary>Without the pane the headings are no choices (2026-11-23), so a session row says what it is.</summary>
    [Fact]
    public async Task EditAllowedCommands_WithoutThePane_ASessionRow_CarriesItsTag()
    {
        _settings.Update(d => d.ShellCommandAllowed = ["git log"]);
        SessionAllows(_menu).AllowSession(["dotnet test"]);
        Push(Keys.Escape);

        Assert.False(await _menu.EditAllowedCommandsAsync(CancellationToken.None));

        Assert.Contains("dotnet test" + SettingsMenu.SessionRowTag, Output);
        Assert.Contains("git log", Output);
        Assert.DoesNotContain("git log" + SettingsMenu.SessionRowTag, Output);
        Assert.DoesNotContain(SettingsMenu.SessionAllowsHeading, Output);
    }

    /// <summary>A tab's badge (2026-10-07): how many of its rows differ from the default, in superscript digits; none while none does.</summary>
    [Fact]
    public void FieldsTab_Badge_CountsTheRowsThatDiffer()
    {
        var (menu, pane) = PaneMenu();
        Assert.Null(SettingsMenu.ChangedBadge(0));
        Assert.Equal("³", SettingsMenu.ChangedBadge(3));
        Assert.Equal("¹²", SettingsMenu.ChangedBadge(12));

        SettingsField[] fields = [SettingsField.TtsOutput, SettingsField.TtsSpeed];
        Assert.Null(menu.FieldsTab("TTS", fields, new AppSettingsData()).Badge);
        Assert.Equal("¹", menu.FieldsTab("TTS", fields, new AppSettingsData { TtsSpeed = 1.5 }).Badge);
        pane.Dispose();
    }

    /// <summary>/settings changed lists the changed rows with their defaults; R on one puts it back.</summary>
    [Fact]
    public async Task OnThePane_ChangedWord_ListsTheChangedRows_AndRResetsOne()
    {
        var (menu, pane) = PaneMenu();
        var fresh = new AppSettingsData();
        _settings.Update(d => { foreach (var p in Settings.SettingsJsonContext.Default.AppSettingsData.Properties) { if (p.Get is not null && p.Set is not null) { p.Set(d, p.Get(fresh)); } } d.KeepMessageHistory = false; });
        Push(Keys.Char('r'));   // the one changed row back to its default
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None, midTurn: false, words: "changed");

        Assert.True(_settings.Current.KeepMessageHistory);
        Assert.Contains(Titled(Breadcrumb(SettingsMenu.ChangedLabel) + " │ " + SettingsMenu.ResetButton + " "), Output);
        // Under the pane's heading (2026-11-24, the user's pick), so the tail drops the pane.
        Assert.Contains(SettingsMenu.PaneLabel("/settings") + SectionRule.CountSeparator + "1", Output);
        Assert.Matches(@"▸ Message history +off  Default: on  Client › Interface", Output);
        PaneMessage.AssertOnRule(Output, "Message history: on", whole: false);
        Assert.Contains(SettingsMenu.NothingChangedLine, Output);
        pane.Dispose();
    }

    /// <summary>
    /// /settings changed groups its rows under each pane's heading, in the panes' order, and lines up the value, Default and place columns
    /// across the whole list (2026-11-24, the user's pick).
    /// </summary>
    [Fact]
    public async Task OnThePane_ChangedWord_HeadsEachPane_AndLinesUpTheColumns()
    {
        var (menu, pane) = PaneMenu();
        var fresh = new AppSettingsData();
        _settings.Update(d => { foreach (var p in Settings.SettingsJsonContext.Default.AppSettingsData.Properties) { if (p.Get is not null && p.Set is not null) { p.Set(d, p.Get(fresh)); } } d.KeepMessageHistory = false; d.TtsSpeed = 1.5; d.ShellPreferNative = false; });
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None, midTurn: false, words: "changed");

        int settingsAt = Output.IndexOf(SettingsMenu.PaneLabel("/settings") + SectionRule.CountSeparator + "3", StringComparison.Ordinal);   // the speed makes the preset (custom) too
        int toolsAt = Output.IndexOf(SettingsMenu.PaneLabel("/tools") + SectionRule.CountSeparator + "1", StringComparison.Ordinal);
        Assert.True(settingsAt >= 0 && toolsAt > settingsAt, Output);
        var lines = Output[settingsAt..].Split('\n').Where(l => l.Contains("Default: ", StringComparison.Ordinal)).Take(4).ToList();
        Assert.Equal(4, lines.Count);
        Assert.Single(lines.Select(l => l.IndexOf("Default: ", StringComparison.Ordinal)).Distinct());
        Assert.Single(lines.Select(l => l.IndexOf(" off ", StringComparison.Ordinal) is >= 0 and var at ? at : l.IndexOf(" 1.5 ", StringComparison.Ordinal) is >= 0 and var speed ? speed : l.IndexOf(" (custom)", StringComparison.Ordinal)).Distinct());   // the values too
        Assert.DoesNotContain(lines, l => l.Contains("/settings › ", StringComparison.Ordinal));
        pane.Dispose();
    }

    /// <summary>
    /// A value wider than the cap: cut to it with an ellipsis, its Default: in line with every other row's (2026-12-07, the user's call; drawn whole
    /// from 2026-11-24, the last-7 review's #37), and whole at the top of its band.
    /// </summary>
    [Fact]
    public async Task OnThePane_ChangedWord_ALongValue_IsCut_InLine_AndWholeInTheBand()
    {
        var (menu, pane) = PaneMenu();
        _console.Profile.Width = 240;
        var fresh = new AppSettingsData();
        string url = "http://a-very-long-host-name.example.internal:30000/v1/with/a/long/path";
        _settings.Update(d => { foreach (var p in Settings.SettingsJsonContext.Default.AppSettingsData.Properties) { if (p.Get is not null && p.Set is not null) { p.Set(d, p.Get(fresh)); } } d.KeepMessageHistory = false; d.ShellPreferNative = false; d.LlmUrl = url; });
        Push(Keys.Down, Keys.Escape);   // the URL's row, under Interface › Message history

        await menu.ShowAsync(CancellationToken.None, midTurn: false, words: "changed");

        Assert.True(url.Length > SettingsMenu.ChangedValueCap);
        // The row reads the endpoint form (2026-12-09, Item #6): the URL with its /v1, in endpoint ( … ).
        string cutUrl = ScreenPane.Fit(SettingsMenu.FieldValue(SettingsField.LlmUrl, _settings.Current, _settings.ProfileDirectory), SettingsMenu.ChangedValueCap);
        Assert.EndsWith("…", cutUrl, StringComparison.Ordinal);
        Assert.Equal(SettingsMenu.ChangedValueCap, TextCells.Width(cutUrl));
        var lines = Output.Split('\n');
        string urlRow = lines.First(l => l.Contains(cutUrl + "  Default: ", StringComparison.Ordinal));   // cut, its own tail after it
        var shorts = lines.Where(l => l.Contains(" off ", StringComparison.Ordinal) && l.Contains("Default: ", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(shorts);
        int label = shorts[0].IndexOf(" off ", StringComparison.Ordinal);
        Assert.All(shorts, l => Assert.Equal(label + 1 + SettingsMenu.ChangedValueCap + 2, l.IndexOf("Default: ", StringComparison.Ordinal)));
        Assert.Equal(label + 1 + SettingsMenu.ChangedValueCap + 2, urlRow.IndexOf("Default: ", StringComparison.Ordinal));   // in line with them
        Assert.Contains(lines, l => l.Contains(url, StringComparison.Ordinal));   // whole in its band
        pane.Dispose();
    }

    /// <summary>
    /// A Default: lead the row cut shows whole at the top of the band, in place of the band's last line (2026-12-08, review fix #16): under the
    /// whole value when that was cut too; a band whose value and lead both fit is left as it was.
    /// </summary>
    [Fact]
    public void WithWholeValue_ACutLead_GoesWholeOnTheBand()
    {
        var footer = new MenuFooter("brief", SettingsMenu.DefaultLabel + "short");
        string longValue = new('v', SettingsMenu.FoundValueCap + 1);
        string longLead = SettingsMenu.DefaultLabel + new string('d', SettingsMenu.FoundValueCap);

        Assert.Same(footer, SettingsMenu.WithWholeValue(footer, "on", SettingsMenu.DefaultLabel + "off"));
        Assert.Equal(footer with { First = longValue }, SettingsMenu.WithWholeValue(footer, longValue, SettingsMenu.DefaultLabel + "off"));
        Assert.Equal(footer with { Lead = longLead, Last = null }, SettingsMenu.WithWholeValue(footer, "on", longLead));
        Assert.Equal(footer with { First = longValue, Lead = longLead, Last = null }, SettingsMenu.WithWholeValue(footer, longValue, longLead));
        Assert.Equal(footer with { First = longValue }, SettingsMenu.WithWholeValue(footer, longValue));   // the search: no lead
        var kept = footer with { KeepLines = true };
        Assert.Same(kept, SettingsMenu.WithWholeValue(kept, longValue, longLead));   // a band that lists the value itself
    }

    /// <summary>Without the pane on an interactive console, /settings changed and a search print their rows as lines (2026-11-24, the plan's check).</summary>
    [Fact]
    public async Task WithoutThePane_ChangedAndSearch_PrintTheirRows()
    {
        var fresh = new AppSettingsData();
        string url = "http://a-very-long-host-name.example.internal:30000/v1/with/a/long/path";
        _settings.Update(d => { foreach (var p in Settings.SettingsJsonContext.Default.AppSettingsData.Properties) { if (p.Get is not null && p.Set is not null) { p.Set(d, p.Get(fresh)); } } d.KeepMessageHistory = false; d.LlmUrl = url; });

        await _menu.ShowAsync(CancellationToken.None, midTurn: false, words: "changed");
        await _menu.ShowAsync(CancellationToken.None, midTurn: false, words: "keep message history");

        Assert.Contains(SettingsMenu.PaneLabel("/settings") + SectionRule.CountSeparator + "2", Output);
        // No pane: the value whole (2026-12-07); the self-hosted form (2026-12-09) is long enough that its Default wraps to the next line.
        Assert.Contains(SettingsMenu.FieldValue(SettingsField.LlmUrl, _settings.Current, _settings.ProfileDirectory) + "  Default: ", Output.Replace("\n      ", "", StringComparison.Ordinal));
        Assert.Matches(@"  Message history +off +Default: on +Client ›\s+Interface", Output);   // the place may wrap: the URL's Default, (not set; your saved servers), is wide (2026-12-11)
        Assert.Matches(@"· Message history +off +/settings › Client › Interface", Output);
    }
}

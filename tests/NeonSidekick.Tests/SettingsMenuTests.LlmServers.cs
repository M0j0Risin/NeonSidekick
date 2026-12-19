using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>Settings › Local › Saved servers</c> driven as the user drives it (2026-12-11): a server's page, its key slot (an empty line clears the key,
/// the user's report), and the list's scan rows.
/// </summary>
public partial class SettingsMenuTests
{
    private const string SglangUrl = "http://127.0.0.1:30000/v1";

    private void SaveSglang(bool inUse = false) => _settings.Update(d =>
    {
        d.LlmServers = [new SelfHostedServer(SglangUrl, "SGLang (local)", ApiKey: "sk-local")];
        if (inUse)
        {
            d.LlmUrl = SglangUrl;
        }
    });

    /// <summary>From the list's first row: down to the server, its page, down to the key slot, into it.</summary>
    private void OpenSglangKeySlot() => Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Down, Keys.Enter);

    [Fact]
    public async Task ServerPage_EnterOnAnEmptyKeySlot_ClearsTheKey_WhenSaved()
    {
        SaveSglang();
        OpenSglangKeySlot();
        Push(Keys.Enter);                        // an empty line: the key goes from the draft
        Push(Keys.Escape, Keys.Down, Keys.Enter);   // leave: Save
        Push(Keys.Escape);                       // the list

        Assert.True(await _menu.EditLlmServersAsync(CancellationToken.None));
        Assert.Null(Assert.Single(_settings.Current.LlmServers!).ApiKey);
        Assert.Contains(LlmServerText.KeyRow + "  " + LlmServerText.NoneValue, Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ServerPage_AnEmptyKeyDiscarded_KeepsTheKey()
    {
        SaveSglang();
        OpenSglangKeySlot();
        Push(Keys.Enter);
        Push(Keys.Escape, Keys.Down, Keys.Down, Keys.Enter);   // leave: Discard
        Push(Keys.Escape);

        await _menu.EditLlmServersAsync(CancellationToken.None);
        Assert.Equal("sk-local", Assert.Single(_settings.Current.LlmServers!).ApiKey);
    }

    [Fact]
    public async Task ServerPage_EscOnTheKeySlot_KeepsTheKey_AndAsksNothing()
    {
        SaveSglang();
        OpenSglangKeySlot();
        Push(Keys.Escape);                       // the slot: nothing typed, nothing changes
        Push(Keys.Escape);                       // the page: unchanged, so no question
        Push(Keys.Escape);                       // the list

        Assert.False(await _menu.EditLlmServersAsync(CancellationToken.None));
        Assert.Equal("sk-local", Assert.Single(_settings.Current.LlmServers!).ApiKey);
        Assert.DoesNotContain(SettingsMenu.LeaveRows[0], Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ServerPage_ClearingTheKeyOfTheServerInUse_ChangesWhatAConnectReads()
    {
        SaveSglang(inUse: true);
        var before = _menu.ServerInUse();
        OpenSglangKeySlot();
        Push(Keys.Enter);
        Push(Keys.Escape, Keys.Down, Keys.Enter);   // Save
        Push(Keys.Escape);

        Assert.True(await _menu.EditLlmServersAsync(CancellationToken.None));
        var after = _menu.ServerInUse();
        Assert.Equal(before.Url, after.Url);
        Assert.NotEqual(before.Key, after.Key);   // the reconnect's trigger
    }

    // ── The scan rows (2026-12-11, the user's ask) ─────────────────────────

    private static LlmServer Found(string url, string name, bool needsKey = false) =>
        new(new Uri(url), name, new ProbeResult(true, needsKey ? [] : ["m"], needsKey ? "needs a key" : "1 chat model") { NeedsKey = needsKey });

    /// <summary>The menu's scan answers <paramref name="found"/>, recording each scope it was asked for.</summary>
    private List<ScanScope> ScanAnswers(params LlmServer[] found)
    {
        var asked = new List<ScanScope>();
        _menu.LlmServerScan = (scope, _) =>
        {
            asked.Add(scope);
            return Task.FromResult<IReadOnlyList<LlmServer>>(found);
        };
        return asked;
    }

    /// <summary>
    /// <c>🔍 Scan localhost</c> adds what answered and isn't saved, a 401 one too (keyless), unnamed, in scan order, in one save; the saved
    /// <c>localhost</c> stands for the scan's <c>127.0.0.1</c> on its port; one notice; the cursor on the first added; nothing reconnects.
    /// </summary>
    [Fact]
    public async Task ScanLocalhost_AddsTheNewFinds_SkipsTheSavedAndTheirLoopbackTwins()
    {
        _settings.Update(d =>
        {
            d.LlmServers = [new SelfHostedServer("http://localhost:1234/v1", "studio"), new SelfHostedServer("http://10.0.0.5:8000/v1", "box")];
            d.LlmUrl = "http://localhost:1234/v1";
        });
        var asked = ScanAnswers(
            Found("http://127.0.0.1:1234/v1", "LM Studio"),
            Found("http://127.0.0.1:8000/v1", "vLLM"),
            Found("http://127.0.0.1:11434/v1", "Ollama", needsKey: true));
        var before = _menu.ServerInUse();
        Push(Keys.Down, Keys.Enter);             // 🔍 Scan localhost
        Push(Keys.Enter, Keys.Escape);           // Enter on the cursor's row, the first added: its page; out of it, unchanged
        Push(Keys.Escape);                       // the list

        Assert.True(await _menu.EditLlmServersAsync(CancellationToken.None));

        Assert.Equal([ScanScope.Local], asked);
        Assert.Equal(
            [("http://localhost:1234/v1", "studio", (string?)null), ("http://10.0.0.5:8000/v1", "box", null), ("http://127.0.0.1:8000/v1", null, null), ("http://127.0.0.1:11434/v1", null, null)],
            _settings.Current.LlmServers!.Select(e => (e.Url, e.Name, e.ApiKey)));
        Assert.Contains(LlmServerText.ScanAdded(ScanScope.Local, ["vLLM", "Ollama"], 1), Output, StringComparison.Ordinal);
        Assert.Contains(LlmServerText.ListName + " › vLLM", Output, StringComparison.Ordinal);   // the page the cursor's row opened
        Assert.Equal(before, _menu.ServerInUse());
    }

    [Fact]
    public async Task AScanThatFindsNothingNew_SaysSo_AndChangesNothing()
    {
        _settings.Update(d => d.LlmServers = [new SelfHostedServer("http://127.0.0.1:1234/v1")]);
        ScanAnswers(Found("http://127.0.0.1:1234/v1", "LM Studio"));
        Push(Keys.Down, Keys.Enter, Keys.Escape);

        Assert.False(await _menu.EditLlmServersAsync(CancellationToken.None));

        Assert.Single(_settings.Current.LlmServers!);
        Assert.Contains(LlmServerText.ScanNothingNew(ScanScope.Local), Output, StringComparison.Ordinal);
        Assert.Equal("Saved servers: nothing new on localhost (ports 1234, 8000, 30000, 8080, 11434, 8888)", LlmServerText.ScanNothingNew(ScanScope.Local));
    }

    [Fact]
    public async Task TheScanRows_AskTheirScopes_InTheListsOrder()
    {
        _settings.Update(d => d.LlmServers = []);
        var asked = ScanAnswers();
        Push(Keys.Down, Keys.Down, Keys.Enter);   // 🔍 Scan local network
        Push(Keys.Down, Keys.Enter);              // 🔍 Scan both (the cursor stays on the row picked)
        Push(Keys.Escape);

        await _menu.EditLlmServersAsync(CancellationToken.None);

        Assert.Equal([ScanScope.Remote, ScanScope.Both], asked);
        Assert.Contains(LlmServerText.Scanning(ScanScope.Remote), Output, StringComparison.Ordinal);
        Assert.Equal(["🔍 Scan localhost", "🔍 Scan local network", "🔍 Scan both"], [LlmServerText.ScanLocalRow, LlmServerText.ScanNetworkRow, LlmServerText.ScanBothRow]);
        Assert.Equal("Saved servers: 2 added from localhost (LM Studio, vLLM); 1 already saved", LlmServerText.ScanAdded(ScanScope.Local, ["LM Studio", "vLLM"], 1));
        Assert.Equal("Scanning localhost and the local network for LLM servers…", LlmServerText.Scanning(ScanScope.Both));
    }

    [Fact]
    public async Task WithoutAScan_TheRowsAreNotShown()
    {
        SaveSglang();
        Push(Keys.Escape);

        await _menu.EditLlmServersAsync(CancellationToken.None);

        Assert.DoesNotContain(LlmServerText.ScanLocalRow, Output, StringComparison.Ordinal);
    }
}

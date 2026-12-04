using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <i>Show KV on tool bars</i> (2026-12-04, the user's ask): the running embedded server's KV cache precision after the model's reasoning mark on
/// the status bar and the toolbar, <c>gemma-4-e2b ◕ · 8-bit</c>, never while switched off; a double-click on it runs <c>/server kv</c>, which
/// opens <c>/settings</c> on the Embedded tab's KV cache row.
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public void KvMark_FollowsTheReasoningMark_AndItsLineIsPinned()
    {
        Assert.Equal(ChatScreen.ModelMark("m", "medium") + " · 8-bit", ChatScreen.ModelMark("m", "medium", kv: "8-bit"));
        Assert.Equal(ChatScreen.ModelMark("m", "medium", unloaded: true) + " · 4-bit", ChatScreen.ModelMark("m", "medium", unloaded: true, kv: "4-bit"));
        Assert.Equal(ChatScreen.ModelMark("m", "medium"), ChatScreen.ModelMark("m", "medium", kv: null));
        Assert.Equal("", ChatScreen.ModelMark(null, "medium", kv: "8-bit"));
        Assert.Equal("/server kv", ChatScreen.ServerKvLine);
        Assert.Equal(ChatScreen.ServerKvLine, ChatScreen.OffPaneLine(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Kv, "", 30), null)));
        Assert.Equal("Embedded KV cache: 8-bit · " + ToolbarItems.DoubleClickNote, ToolbarItems.KvNote("8-bit"));
    }

    [Fact]
    public async Task OnTheEmbeddedServer_TheStatusBar_ShowsTheKvPrecision()
    {
        var embedded = OnTheEmbeddedE2b();
        embedded.Kv = new KvChoice(KvPrecision.Eight, null);
        LoadOnThePane();
        StepsWhenIdle(Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ScreenPane.TrailerText("gemma-4-e2b", ChatScreen.ModelMark("gemma-4-e2b", _settings.Current.LlmReasoning, kv: "8-bit")), output);
    }

    [Fact]
    public async Task SwitchedOff_TheStatusBar_ShowsNoKvPrecision()
    {
        var embedded = OnTheEmbeddedE2b();
        embedded.Kv = new KvChoice(KvPrecision.Eight, null);
        _settings.Update(d => d.EmbeddedKvOnToolbars = false);
        LoadOnThePane();
        StepsWhenIdle(Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ScreenPane.TrailerText("gemma-4-e2b", ChatScreen.ModelMark("gemma-4-e2b", _settings.Current.LlmReasoning)), output);
        Assert.DoesNotContain(ScreenPane.KvSeparator + "8-bit", output);
    }

    [Fact]
    public async Task ADoubleClickOnTheKvPrecision_OpensTheSettings_OnTheEmbeddedTab()
    {
        var embedded = OnTheEmbeddedE2b();
        embedded.Kv = new KvChoice(KvPrecision.Eight, null);
        LoadOnThePane();
        StepsWhenIdle(
            input => { input.PushClick(236, 102); input.PushClick(236, 102); },   // "8-bit" on 234–238 at the status bar's right edge
            input => input.Push(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(SettingsMenu.RowName(SettingsField.EmbeddedKvOnToolbars, "Embedded"), output);
        Assert.DoesNotContain("› " + ChatScreen.ServerKvLine, output);   // run as the click's line, not typed
    }
}

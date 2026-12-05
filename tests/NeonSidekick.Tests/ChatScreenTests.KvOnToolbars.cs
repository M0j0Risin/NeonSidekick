using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The KV cache item (2026-12-05, the user's ask: <c>KV cache</c> on the Status bar's and the Tool bar's checklists, in place of
/// <i>Embedded show KV on tool bars</i>, which led the model's name with it from 2026-12-04): the running embedded server's precision,
/// <c>8-bit</c>, checked by default on the status bar and not on the toolbar, pinned right before the model on both, nothing on any other
/// server. One click flashes its note; a double-click runs <c>/server kv</c>, which opens <c>/settings</c> on the Embedded tab's KV cache row.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>The status bar without the KV cache and the model (2026-12-05): the toolbar's own items alone carry them.</summary>
    private static readonly List<string> StatusBarWithoutTheModel = [StatusBarItems.Status, StatusBarItems.Spinner, StatusBarItems.Usage];

    [Fact]
    public void TheKvItem_ItsNamesAndLines_ArePinned()
    {
        Assert.Equal("/server kv", ChatScreen.ServerKvLine);
        Assert.Equal(ChatScreen.ServerKvLine, ChatScreen.OffPaneLine(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Kv, "", 30), null)));
        Assert.Equal(ChatScreen.ServerKvLine, ChatScreen.OffPaneLine(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Kv, "", 30))));
        Assert.Equal("Embedded KV cache: 8-bit · " + ToolbarItems.DoubleClickNote, ToolbarItems.KvNote("8-bit"));
        Assert.Equal("KV cache", StatusBarItems.Title(StatusBarItems.Kv));
        Assert.Equal("KV cache", ToolbarItems.Title(ToolbarItems.Kv));
        Assert.Equal(ChatScreen.ServerKvLine, ToolbarItems.Describe(ToolbarItems.Kv));
        Assert.Equal("", ToolbarItems.Glyph(ToolbarItems.Kv));   // blank, as the model's name
    }

    [Fact]
    public void ToolbarPartsFor_PutsTheKvItem_BeforeTheName_OnlyWithAWord()
    {
        var shown = new AppSettingsData { ToolbarItems = [ToolbarItems.Kv, ToolbarItems.Model] };
        var items = ToolbarItems.Resolve(shown.ToolbarItems);

        var parts = ChatScreen.ToolbarPartsFor(items, shown, "", "llama", "◕", kv: "8-bit");
        var none = ChatScreen.ToolbarPartsFor(items, shown, "", "llama", "◕");

        Assert.Empty(parts.Left);
        Assert.Equal([ScreenPane.ToolbarItem.KvOf("8-bit"), ScreenPane.ToolbarItem.ModelOf("llama", "◕")], parts.Right);
        Assert.Equal([ScreenPane.ToolbarItem.ModelOf("llama", "◕")], none.Right);   // no word, no item and nothing kept for it
    }

    [Fact]
    public async Task OnTheEmbeddedServer_TheStatusBar_ShowsTheKvItem_BeforeTheName()
    {
        var embedded = OnTheEmbeddedE2b();
        embedded.Kv = new KvChoice(KvPrecision.Eight, null);
        LoadOnThePane();
        StepsWhenIdle(Line("/exit"));

        string output = await RunAsync();

        // Two items now, the row's own separator between them: the model's item carries no precision.
        Assert.Contains(ScreenPane.TrailerText("8-bit" + ScreenPane.HintSeparator + "gemma-4-e2b", ChatScreen.ModelMark("gemma-4-e2b", _settings.Current.LlmReasoning)), output);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnTheToolbar_TheKvItem_ShowsOnlyOnceChecked(bool checkedThere)
    {
        var embedded = OnTheEmbeddedE2b();
        embedded.Kv = new KvChoice(KvPrecision.Eight, null);
        _settings.Update(d =>
        {
            d.StatusBarItems = StatusBarWithoutTheModel;
            d.ToolbarItems = checkedThere ? [ToolbarItems.Kv, ToolbarItems.Model] : [ToolbarItems.Model];
        });
        LoadOnThePane();
        StepsWhenIdle(Line("/exit"));

        string output = await RunAsync();

        string mark = ChatScreen.ModelMark("gemma-4-e2b", _settings.Current.LlmReasoning);
        Assert.Contains(ScreenPane.TrailerText("gemma-4-e2b", mark), output);
        if (checkedThere)
        {
            Assert.Contains(ScreenPane.TrailerText("8-bit" + ScreenPane.ToolbarModelSeparator + "gemma-4-e2b", mark), output);
        }
        else
        {
            Assert.DoesNotContain("8-bit", output);
        }
    }

    [Fact]
    public async Task OffTheEmbeddedServer_TheKvItem_DrawsNothing_OnEitherBar()
    {
        var embedded = UseEmbedded(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));   // installed, but the profile is on another server
        embedded.Kv = new KvChoice(KvPrecision.Eight, null);
        _settings.Update(d => { d.TtsOutput = false; d.ToolbarItems = [ToolbarItems.Settings, ToolbarItems.Kv, ToolbarItems.Model]; });   // a glyph keeps the row there before the model shows
        LoadOnThePane();
        StepsWhenIdle(Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain("8-bit", output);
        Assert.DoesNotContain(ScreenPane.HintSeparator + ScreenPane.HintSeparator.TrimStart(), output);   // no separator kept for it
    }

    /// <summary>One click on the toolbar's KV cache flashes its note, as a glyph's or the name's does (the status bar's sections have no note).</summary>
    [Fact]
    public async Task OneClickOnTheToolbarsKvItem_FlashesItsNote()
    {
        var embedded = OnTheEmbeddedE2b();
        embedded.Kv = new KvChoice(KvPrecision.Eight, null);
        _settings.Update(d => { d.StatusBarItems = StatusBarWithoutTheModel; d.ToolbarItems = [ToolbarItems.Settings, ToolbarItems.Kv, ToolbarItems.Model]; });   // a glyph keeps the row there before the model shows
        LoadOnThePane();
        StepsWhenIdle(
            input =>
            {
                _time.Advance(ScreenPane.Tick);   // the toolbar follows the server's start on the tick
                input.PushClick(220, 103);   // the toolbar's "8-bit" on 218–222 ("8-bit · gemma-4-e2b ◕" ends on 238)
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ToolbarItems.KvNote("8-bit"), output);
    }

    [Theory]
    [InlineData(102)]   // the status bar
    [InlineData(103)]   // the toolbar, its KV cache checked
    public async Task ADoubleClickOnTheKvItem_OpensTheSettings_OnTheKvCacheRow(int row)
    {
        var embedded = OnTheEmbeddedE2b();
        embedded.Kv = new KvChoice(KvPrecision.Eight, null);
        if (row == 103)
        {
            _settings.Update(d => { d.StatusBarItems = StatusBarWithoutTheModel; d.ToolbarItems = [ToolbarItems.Settings, ToolbarItems.Kv, ToolbarItems.Model]; });   // a glyph keeps the row there before the model shows
        }

        LoadOnThePane();
        StepsWhenIdle(
            input =>
            {
                _time.Advance(ScreenPane.Tick);   // the toolbar follows the server's start on the tick
                input.PushClick(220, row);   // "8-bit" on 218–222 on either bar
                input.PushClick(220, row);
            },
            input => input.Push(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("▸ " + SettingsMenu.RowName(SettingsField.EmbeddedKvCache, "Embedded"), output);
        Assert.DoesNotContain("› " + ChatScreen.ServerKvLine, output);   // run as the click's line, not typed
    }
}

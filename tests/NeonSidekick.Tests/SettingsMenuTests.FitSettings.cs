using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The fit panes' settings row (2026-12-09, Items #2, #4 and #15, the user's asks): on <c>/server</c> and the catalog, Alt+K and Alt+B open
/// <i>Embedded KV cache</i>'s picker and <i>Embedded VRAM budget</i>'s typed slot, saving through the row's own step; a save is reported for the
/// reload. <i>Embedded VRAM only</i> left the row on 2026-12-10 (the user's asks): Alt+V does nothing there; the budget left <c>/server</c>'s on 2026-12-29,
/// so Alt+B does nothing there either and the catalog types it. The startup picker has no settings
/// row. The catalog types to filter.
/// </summary>
public partial class SettingsMenuTests
{
    [Fact]
    public async Task Server_AltK_PicksTheKvCache_SavesIt_AndTheButtonReadsIt()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };

        Push(Keys.Alt('k'), Keys.End, Keys.Enter);   // the KV picker over the pane: 4-bit, its last row
        Push(Keys.Escape);                           // /server again, then Esc
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));

        Assert.Equal(EmbeddedKvCache.Four, _settings.Current.EmbeddedKvCache);
        Assert.Contains(EmbeddedLlmText.KvButton(EmbeddedKvCache.Four, _settings.Current.EmbeddedFitContext), Output);
        Assert.True(menu.TakeEmbeddedChangedOnServer());
        Assert.False(menu.TakeEmbeddedChangedOnServer());   // taken once
        pane.Dispose();
    }

    [Fact]
    public async Task Server_AltV_AndAltB_DoNothing_AndNoBudgetIsDrawn()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };
        int budget = _settings.Current.EmbeddedVramBudget;
        bool vramOnly = _settings.Current.EmbeddedVramOnly;

        Push(Keys.Alt('v'), Keys.Alt('b'));          // no VRAM only button since 2026-12-10, no budget since 2026-12-29: nothing opens, nothing is typed
        Push(Keys.Enter);                            // so Enter still picks the row the pane opened on
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));

        Assert.Equal(vramOnly, _settings.Current.EmbeddedVramOnly);
        Assert.Equal(budget, _settings.Current.EmbeddedVramBudget);
        Assert.DoesNotContain("🕳️", Output);
        Assert.DoesNotContain(EmbeddedLlmText.VramBudgetButtonGlyph, Output);
        Assert.DoesNotContain("b budget", Output);
        Assert.Contains(EmbeddedLlmText.KvButtonGlyph + " KV: ", Output);
        Assert.False(menu.TakeEmbeddedChangedOnServer());
        pane.Dispose();
    }

    /// <summary>With one settings button on <c>/server</c> (2026-12-29) each filter key still presses its own, and Alt+C still opens the catalog.</summary>
    [Fact]
    public async Task Server_TheFilterKeys_StillPressTheirOwnButtons()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm { Gpu = TwelveGiB };
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };

        Push(Keys.Alt('s'), Keys.Alt('o'));          // size: fits, then sort (size)
        Push(Keys.Alt('c'), Keys.Escape);            // the catalog and back
        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None, embeddedRows: () => [EmbeddedRow("gemma-4-e2b")]));

        Assert.Contains("📏 size: fits · ⇅ sort (name)", Output);
        Assert.Contains("📏 size: fits · ⇅ sort (size)", Output);
        Assert.Contains(SettingsMenu.EmbeddedCatalogCrumb, Output);
        Assert.Contains(EmbeddedLlmText.VramBudgetButtonGlyph, Output[Output.IndexOf(SettingsMenu.EmbeddedCatalogCrumb, StringComparison.Ordinal)..]);   // the catalog keeps it
        pane.Dispose();
    }

    [Fact]
    public async Task TheCatalog_AltB_TypesTheBudget_ABadOneSavesNothing()
    {
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [EmbeddedModelCatalog.Find("gemma-4-e2b")!] });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);                 // the catalog
        Push(Keys.Alt('b'), Keys.Backspace, Keys.Backspace, Keys.Backspace);   // "fit", the default since 2026-12-11
        _console.Input.PushText("85");
        Push(Keys.Enter);
        Push(Keys.Alt('b'), Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("9");                // under the minimum, 10 since 2026-12-11
        Push(Keys.Enter, Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(85, _settings.Current.EmbeddedVramBudget);
        Assert.Contains(EmbeddedLlmText.VramBudgetButton(85), Output);
        Assert.Contains(EmbeddedVramBudget.Error, Output);   // 9: its usual error, 85 kept
        pane.Dispose();
    }

    [Fact]
    public async Task TheStartupPicker_HasNoSettingsRow_AndAltKDoesNothing()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };
        string saved = _settings.Current.EmbeddedKvCache;

        Push(Keys.Alt('k'), Keys.Enter);
        Assert.NotNull(await menu.PickServerAsync(servers, null, SettingsMenu.StartupServerTitle, CancellationToken.None));

        Assert.DoesNotContain(EmbeddedLlmText.KvButtonGlyph + " KV: ", Output);
        Assert.Contains("📏 size: ", Output);
        Assert.Equal(saved, _settings.Current.EmbeddedKvCache);
        Assert.False(menu.TakeEmbeddedChangedOnServer());
        pane.Dispose();
    }

    [Fact]
    public async Task TheCatalog_TypingFilters_ThePickOpensTheModelShown()
    {
        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var e4b = EmbeddedModelCatalog.Find("gemma-4-e4b-qat")!;
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [e2b, e4b] });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, on E2B
        _console.Input.PushText("e4b");         // typed: E4B alone
        Push(Keys.Enter);                       // its page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(e4b.Id, menu.TakePendingEmbeddedModel()!.Id);
        Assert.Contains(MenuFilter.Caption("e4b", 1, 2), Output);
        Assert.Contains(EmbeddedLlmText.KvButtonGlyph + " KV: ", Output);   // the settings row (Item #15)
        pane.Dispose();
    }

    [Theory]
    [InlineData("gemma-4-e4b-qat", true)]
    [InlineData("E4B", true)]
    [InlineData("installed", true)]
    [InlineData("download", false)]
    [InlineData("31b", false)]
    public void EmbeddedModelMatches_ReadsTheNameQuantIdAndState(string filter, bool matches) =>
        Assert.Equal(matches, SettingsMenu.EmbeddedModelMatches(filter, EmbeddedModelCatalog.Find("gemma-4-e4b-qat")!, new EmbeddedModelState(EmbeddedModelStateKind.Installed)));
}

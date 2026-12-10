using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/server</c>'s way into the catalog (2026-12-09, Item #19, the user's picks): <c>📦 catalog</c> leads the filter row, Alt+C, and opens the
/// catalog over the pane; back from it the embedded rows are read again. With the embedded server offered and nothing installed, the Embedded
/// heading keeps one row that says so and opens the catalog. Neither without the screen's fresh-rows read (the startup picker, a lead row).
/// </summary>
public partial class SettingsMenuTests
{
    [Fact]
    public async Task Server_AltC_OpensTheCatalog_AndBackReadsTheEmbeddedRowsAgain()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };
        int reads = 0;

        Push(Keys.Alt('c'), Keys.Escape);   // the catalog, then back
        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None,
            embeddedRows: () => { reads++; return [EmbeddedRow("gemma-4-e2b")]; }));

        Assert.Contains(EmbeddedModelFilter.CatalogButton, Output);
        Assert.Contains(MenuFilter.HintBeforeEsc(SettingsMenu.EmbeddedModelsKeys, ""), Output);   // the catalog's hint: it opened
        Assert.Contains("c catalog", Output);
        Assert.Equal(1, reads);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_WithoutTheFreshRead_HasNoCatalogButton()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };

        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));

        Assert.DoesNotContain(EmbeddedModelFilter.CatalogButton, Output);
        Assert.DoesNotContain("c catalog", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_NothingInstalled_TheEmptyRowHeadsEmbedded_AndEnterOpensTheCatalog()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm") };
        int reads = 0;

        Push(Keys.Up, Keys.Enter, Keys.Escape);   // up from LM Studio: the empty row, the catalog, back (Down is + Type a URL… since 2026-12-09)
        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None,
            embeddedRows: () => { reads++; return []; }, embeddedEmpty: true));

        Assert.Contains(SettingsMenu.EmptyEmbeddedLabel, Output);
        Assert.Contains(MenuFilter.HintBeforeEsc(SettingsMenu.EmbeddedModelsKeys, ""), Output);
        Assert.Equal(1, reads);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_NothingInstalled_EnterOnTheOpeningRow_StillPicksTheServer()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm") };

        Push(Keys.Enter);   // the cursor opens on a server, never the empty row
        var chosen = await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None, embeddedRows: () => [], embeddedEmpty: true);

        Assert.Same(servers[0], chosen);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_NothingInstalled_ATypedFilterDropsTheEmptyRow()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm") };

        _console.Input.PushText("lm");
        Push(Keys.Escape, Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None, embeddedRows: () => [], embeddedEmpty: true));

        // The typed frame: after the first frame's hint, up to its own caption. The empty row shows before it and after Esc clears the filter.
        int typedFrom = Output.IndexOf("Esc = keep", StringComparison.Ordinal);
        string typed = Output[typedFrom..Output.IndexOf("Filter: lm", typedFrom, StringComparison.Ordinal)];
        Assert.DoesNotContain(SettingsMenu.EmptyEmbeddedLabel, typed);
        Assert.Contains(SettingsMenu.EmptyEmbeddedLabel, Output[..typedFrom]);
        pane.Dispose();
    }
}

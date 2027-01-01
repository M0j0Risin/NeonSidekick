using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/server</c>'s way into the catalog (2026-12-09, Item #19, the user's picks; since 2026-12-10 the user's ask): <c>📦 Manage catalog…</c> ends the
/// Embedded section, as <c>⚙️ Manage servers…</c> ends Self-hosted, and Alt+C still opens the catalog over the pane; back from it the embedded rows are
/// read again and the Manage rows keep their labels. With the embedded server offered and nothing installed, the Embedded heading keeps a dim note
/// and the row. Neither without the screen's fresh-rows read (the startup picker, a lead row).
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

        Assert.Contains(EmbeddedLlmText.ManageCatalogRow, Output);
        Assert.DoesNotContain("📦 catalog", Output);   // off the filter row (2026-12-10)
        string catalogHint = MenuFilter.HintBeforeEsc(SettingsMenu.EmbeddedModelsKeys, "");
        Assert.Contains(catalogHint, Output);   // the catalog's hint: it opened
        Assert.Equal("⚙️ Settings › Local › Catalog", SettingsMenu.EmbeddedCatalogCrumb);
        Assert.Contains(SettingsMenu.EmbeddedCatalogCrumb, Output);   // its title from /server too (2026-12-23)
        Assert.Contains("c catalog", Output);
        Assert.Equal(1, reads);
        // Back from the catalog (2026-12-10, the user's screenshot): the Manage rows keep their labels, no sentinel URL shows.
        string back = Output[(Output.LastIndexOf(catalogHint, StringComparison.Ordinal) + catalogHint.Length)..];
        Assert.Contains(EmbeddedLlmText.ManageCatalogRow, back);
        Assert.Contains(LlmServerText.ManageRow, back);
        Assert.DoesNotContain(".invalid", Output);
        pane.Dispose();
    }

    /// <summary>The last uncensored model removed in the catalog with the filter on uncensored (2026-12-31): back, the filter is judged again, so the list isn't empty and the button goes.</summary>
    [Fact]
    public async Task Server_TheLastUncensoredModelRemovedInTheCatalog_ClearsTheFilter()
    {
        using var yours = FixtureCatalog.AsYours();
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b"), EmbeddedRow("gemma-4-12b-qat-uncensored") };

        Push(Keys.Alt('x'), Keys.Alt('x'), Keys.Alt('c'), Keys.Escape);   // aligned, all, uncensored; the catalog, then back
        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None, embeddedRows: () => [EmbeddedRow("gemma-4-e2b")]));

        string last = Output[Output.LastIndexOf("── Embedded", StringComparison.Ordinal)..];
        Assert.Contains("Gemma 4 E2B", last);
        Assert.DoesNotContain(EmbeddedLlmText.NoFilterMatch, last);
        Assert.DoesNotContain("uncensored", last);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_EnterOnManageCatalog_OpensTheCatalog_TheRowLastInEmbedded()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };
        int reads = 0;

        Push(Keys.Up, Keys.Enter, Keys.Escape);   // up from LM Studio: 📦 Manage catalog…, the catalog, back
        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None,
            embeddedRows: () => { reads++; return [EmbeddedRow("gemma-4-e2b")]; }));

        Assert.Equal(1, reads);
        Assert.Contains(MenuFilter.HintBeforeEsc(SettingsMenu.EmbeddedModelsKeys, ""), Output);
        string first = Output[..Output.IndexOf("── Endpoints", StringComparison.Ordinal)];
        int model = first.LastIndexOf("Gemma 4 E2B", StringComparison.Ordinal);
        int row = first.LastIndexOf(EmbeddedLlmText.ManageCatalogRow, StringComparison.Ordinal);
        Assert.True(model >= 0 && row > model, "the row after the models");
        Assert.Contains(EmbeddedLlmText.ManageCatalogBand, Output);   // its band under the cursor
        pane.Dispose();
    }

    [Fact]
    public async Task Server_WithoutTheFreshRead_HasNoManageCatalogRow()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };

        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.StartupServerTitle, CancellationToken.None, embeddedRows: () => []));

        Assert.DoesNotContain(EmbeddedLlmText.ManageCatalogRow, Output);
        Assert.DoesNotContain("c catalog", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_NothingInstalled_TheNoteAndTheRowHeadEmbedded_AndEnterOpensTheCatalog()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm") };
        int reads = 0;

        Push(Keys.Up, Keys.Enter, Keys.Escape);   // up from LM Studio: 📦 Manage catalog… (the note is no stop), the catalog, back
        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None,
            embeddedRows: () => { reads++; return []; }, embeddedEmpty: true));

        Assert.Contains("── Embedded", Output);
        Assert.Contains(SettingsMenu.EmptyEmbeddedLabel, Output);
        int note = Output.IndexOf(SettingsMenu.EmptyEmbeddedLabel, StringComparison.Ordinal);
        Assert.True(Output.IndexOf(EmbeddedLlmText.ManageCatalogRow, note, StringComparison.Ordinal) > note, "the row under the note");
        Assert.Contains(MenuFilter.HintBeforeEsc(SettingsMenu.EmbeddedModelsKeys, ""), Output);
        Assert.Contains("Enter = choose · Alt + c catalog · ", Output);   // Alt+C with nothing installed too (the user's "keep Alt+C")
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

        Push(Keys.Enter);   // the cursor opens on a server, never the catalog's row
        var chosen = await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None, embeddedRows: () => [], embeddedEmpty: true);

        Assert.Same(servers[0], chosen);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_NothingInstalled_ATypedFilterDropsTheNoteAndTheRow()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        var servers = new[] { Server(1234, "LM Studio", "lm") };

        _console.Input.PushText("lm");
        Push(Keys.Escape, Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None, embeddedRows: () => [], embeddedEmpty: true));

        // The typed frame: after the first frame's hint, up to its own caption. The note and the row show before it and after Esc clears the filter.
        int typedFrom = Output.IndexOf("Esc = keep", StringComparison.Ordinal);
        string typed = Output[typedFrom..Output.IndexOf("Filter: lm", typedFrom, StringComparison.Ordinal)];
        Assert.DoesNotContain(SettingsMenu.EmptyEmbeddedLabel, typed);
        Assert.DoesNotContain(EmbeddedLlmText.ManageCatalogRow, typed);
        Assert.Contains(SettingsMenu.EmptyEmbeddedLabel, Output[..typedFrom]);
        Assert.Contains(EmbeddedLlmText.ManageCatalogRow, Output[..typedFrom]);
        pane.Dispose();
    }

    /// <summary>The Manage rows labelled by reference wherever they sit (2026-12-10, Item #2), never measured into the real rows' columns.</summary>
    [Fact]
    public void ServerLabels_TheManageRowsMidList_KeepTheirLabels_AndNoColumnWidens()
    {
        var lm = Server(1234, "LM Studio", "lm");
        var labels = SettingsMenu.ServerLabels([SettingsMenu.ManageServersRow, lm, SettingsMenu.ManageCatalogRow, EmbeddedRow("gemma-4-e2b")]);

        Assert.Equal(LlmServerText.ManageRow, Spectre.Console.Markup.Remove(labels[0]));
        Assert.Equal(EmbeddedLlmText.ManageCatalogRow, Spectre.Console.Markup.Remove(labels[2]));
        Assert.Equal(Spectre.Console.Markup.Remove(SettingsMenu.ServerLabels([lm, EmbeddedRow("gemma-4-e2b")])[0]), Spectre.Console.Markup.Remove(labels[1]));
        Assert.DoesNotContain(labels, l => l.Contains(".invalid", StringComparison.Ordinal));
    }
}

using NeonSidekick.App;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>The built-in metasearch's two rows on <c>/tools</c>' Web tab (2026-11-06).</summary>
public partial class ToolsMenuTests
{
    private const int MetasearchEnginesRow = 10;

    /// <summary>The Web tab's sections (2026-11-07, the user's ask): the switch alone under Web, the SearXNG URL alone under SearXNG (external), and its row still typed.</summary>
    [Fact]
    public async Task TheSwitchAndTheSearxngUrl_EachHaveASectionOfTheirOwn()
    {
        var rows = TabFields(ToolsText.WebTabTitle).ToList();
        var sections = SettingsMenu.ToolsMenuSections[ToolsText.MenuIndex(ToolsText.WebTabTitle)];
        (int From, int To) Span(string title)
        {
            int at = sections.ToList().FindIndex(s => s.Title == title);
            return (rows.IndexOf(sections[at].First), at + 1 < sections.Count ? rows.IndexOf(sections[at + 1].First) : rows.Count);
        }

        Assert.Equal((0, 1), Span("Web"));
        var (from, to) = Span("SearXNG (external)");
        Assert.Equal(1, to - from);
        Assert.Equal(SettingsField.WebSearxngUrl, rows[from]);

        var (menu, pane, _) = PaneMenu();
        OpenWebRow(from);
        _console.Input.PushText("http://localhost:8888");
        Push(Keys.Enter, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("http://localhost:8888", _settings.Current.WebSearxngUrl);
        Assert.Contains(Heading("── SearXNG (external)"), Output);
        pane.Dispose();
    }

    /// <summary>The Web tab (<see cref="ToTab"/>), then the row and Enter.</summary>
    private void OpenWebRow(int row) => Push([.. ToTab(ToolsText.WebTabTitle), .. Enumerable.Repeat(Keys.Down, row), Keys.Enter]);

    [Fact]
    public void TheEngineRows_AreTheirOwnSection_BetweenSearchAndDownloads()
    {
        var rows = TabFields(ToolsText.WebTabTitle).ToList();

        Assert.Equal(MetasearchEnginesRow, rows.IndexOf(SettingsField.WebMetasearchEngines));
        Assert.Equal(rows.IndexOf(SettingsField.WebSearchMaxResults) + 1, rows.IndexOf(SettingsField.WebMetasearchEngines));
        Assert.Equal(rows.IndexOf(SettingsField.WebMetasearchSafeSearch) + 1, rows.IndexOf(SettingsField.WebMetasearchBraveApiKey));   // the Brave API key last in the section (2026-11-07)
        Assert.Equal(rows.IndexOf(SettingsField.WebSearxngUrl) - 1, rows.IndexOf(SettingsField.WebMetasearchBraveApiKey));
        Assert.Equal("Metasearch", SettingsMenu.ToolsMenuSections[ToolsText.MenuIndex(ToolsText.WebTabTitle)].Single(s => s.First == SettingsField.WebMetasearchEngines).Title);
        Assert.Equal("Metasearch engines", SettingsMenu.FieldName(SettingsField.WebMetasearchEngines));
        Assert.Equal("Metasearch safe search", SettingsMenu.FieldName(SettingsField.WebMetasearchSafeSearch));
        Assert.Equal("Metasearch Brave API key", SettingsMenu.FieldName(SettingsField.WebMetasearchBraveApiKey));   // the user's name (2026-11-07): "Web Brave Search API key" until then
        Assert.Equal("Web › Metasearch Brave API key saved unencrypted: no DPAPI.", SettingsMenu.BraveApiKeyPlainWarning("no DPAPI"));   // pinned, as its siblings (2026-11-08, the review)
    }

    [Theory]
    [InlineData(null, "all")]
    [InlineData(new string[0], "none")]
    [InlineData(new[] { "google" }, "none")]
    [InlineData(new[] { "wikipedia", " BING " }, "bing, wikipedia")]
    [InlineData(new[] { "bing", "brave", "startpage" }, "bing, brave, startpage")]
    [InlineData(new[] { "bing", "brave", "startpage", "wikipedia" }, "4 of 5")]
    [InlineData(new[] { "bing", "brave", "duckduckgo", "startpage", "wikipedia" }, "all")]
    public void TheEnginesValue_ReadsTheSavedList(string[]? saved, string expected) =>
        Assert.Equal(expected, SettingsMenu.MetasearchEnginesValue(saved));

    [Fact]
    public async Task OnThePane_TheEngines_TurningOneOff_SavesTheOthers()
    {
        var (menu, pane, _) = PaneMenu();
        OpenWebRow(MetasearchEnginesRow);
        Push(Keys.Enter);    // bing, under the cursor
        Push(Keys.Escape);   // out of the checklist
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["brave", "duckduckgo", "startpage", "wikipedia"], _settings.Current.WebMetasearchEngines);
        PaneMessage.AssertOnRule(Output, "Metasearch engines: 4 of 5", whole: false);
        Assert.Contains(SettingsMenu.DefaultToggleKeys, Output);
        pane.Dispose();
    }

    /// <summary>Null rather than five names, so an engine added later starts on.</summary>
    [Fact]
    public async Task OnThePane_TheEngines_TickingTheLastOne_SavesNull()
    {
        _settings.Update(d => d.WebMetasearchEngines = ["brave", "duckduckgo", "startpage", "wikipedia"]);
        var (menu, pane, _) = PaneMenu();
        OpenWebRow(MetasearchEnginesRow);
        Push(Keys.Enter);
        Push(Keys.Escape);
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Null(_settings.Current.WebMetasearchEngines);
        pane.Dispose();
    }

    [Theory]
    [InlineData('a')]
    [InlineData('d')]
    public async Task OnThePane_TheEngines_AllAndDefault_SaveNull(char key)
    {
        _settings.Update(d => d.WebMetasearchEngines = ["bing"]);
        var (menu, pane, _) = PaneMenu();
        OpenWebRow(MetasearchEnginesRow);
        Push(Keys.Alt(key));
        Push(Keys.Escape);
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Null(_settings.Current.WebMetasearchEngines);
        pane.Dispose();
    }

    /// <summary>None is allowed, unlike a null, and a search then says so.</summary>
    [Fact]
    public async Task OnThePane_TheEngines_None_SavesAnEmptyList()
    {
        var (menu, pane, _) = PaneMenu();
        OpenWebRow(MetasearchEnginesRow);
        Push(Keys.Alt('n'));
        Push(Keys.Escape);
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.WebMetasearchEngines!);
        PaneMessage.AssertOnRule(Output, "Metasearch engines: none", whole: false);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheSafeSearch_IsAPicker()
    {
        Assert.Equal(BuiltInMetaSearch.DefaultSafeSearch, _settings.Current.WebMetasearchSafeSearch);
        var (menu, pane, _) = PaneMenu();
        OpenWebRow(MetasearchEnginesRow + 1);
        Push(Keys.Down, Keys.Enter);   // moderate, under off
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));   // read at the next search: nothing to reconnect

        Assert.Equal("moderate", _settings.Current.WebMetasearchSafeSearch);
        PaneMessage.AssertOnRule(Output, "Metasearch safe search: moderate", whole: false);
        Assert.Contains(BuiltInMetaSearch.DescribeSafeSearch("off"), Output);
        pane.Dispose();
    }

    [Fact]
    public void TheSearchMethodHint_LeavesTheEnginesToTheirRow() =>
        Assert.Equal("built-in SearXNG port, no setup", SearchMethod.Describe("metasearch"));
}

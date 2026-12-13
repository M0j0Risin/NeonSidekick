using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>OpenRouter's model picker with its filter buttons (2026-12-13, Item #1): the buttons thin the list, the maker list, the run's memory.</summary>
public sealed partial class SettingsMenuTests
{
    private const string RouterList = """
        { "data": [
          { "id": "anthropic/claude-haiku-5.5", "created": 1790000000, "context_length": 200000, "pricing": { "prompt": "0.000001", "completion": "0.000005" },
            "architecture": { "input_modalities": ["text", "image"] }, "reasoning": { "supported_efforts": ["high"] } },
          { "id": "anthropic/claude-sonnet-5.5", "created": 1795000000, "context_length": 1000000, "pricing": { "prompt": "0.000003", "completion": "0.000015" },
            "architecture": { "input_modalities": ["text", "image"] }, "reasoning": { "supported_efforts": ["high"] } },
          { "id": "meta/muse-ember-1.1:free", "created": 1780000000, "context_length": 65536, "pricing": { "prompt": "0", "completion": "0" },
            "architecture": { "input_modalities": ["text"] } },
          { "id": "openai/gpt-6", "created": 1792000000, "context_length": 400000, "pricing": { "prompt": "0.00001", "completion": "0.00004" },
            "architecture": { "input_modalities": ["text", "image"] }, "reasoning": { "supported_efforts": ["high"] } }
        ] }
        """;

    private static readonly Uri RouterUrl = new("https://openrouter.ai/api/v1");

    private static ProbeResult RouterListed(params string[] ids) =>
        new(true, ids.Length > 0 ? ids : ["anthropic/claude-haiku-5.5", "anthropic/claude-sonnet-5.5", "meta/muse-ember-1.1:free", "openai/gpt-6"], "4 chat models", ModelsJson: RouterList);

    /// <summary>Alt+P steps the price and lights it, the caption counts, the model in use stays; Esc keeps the model and a second open keeps the buttons.</summary>
    [Fact]
    public async Task OpenRouterPicker_APriceStop_ThinsTheList_TheCaptionCounts_AndASecondOpenKeepsIt()
    {
        _console.Profile.Width = 140;
        var (menu, pane) = PaneMenu();
        var listed = RouterListed();
        Push(Keys.Alt('p'), Keys.Escape);   // any → free; Esc keeps the model
        Assert.Null(await menu.ChooseModelFromListAsync(listed.ModelIds, 3, CancellationToken.None, notes: SettingsMenu.ModelNotes(listed, RouterUrl), openRouter: SettingsMenu.OpenRouterFacts(listed, RouterUrl)));

        string drawn = Output;
        Assert.Contains("🏢 maker: all", drawn, StringComparison.Ordinal);
        Assert.Contains("💲 price: free", drawn, StringComparison.Ordinal);
        Assert.Contains("2 of 4", drawn, StringComparison.Ordinal);   // the free one and the model in use
        Assert.Contains(HostedText.OpenRouterAltKeys, drawn, StringComparison.Ordinal);

        int mark = Output.Length;
        Push(Keys.Enter);   // the second open: free still set, the cursor on the model in use
        Assert.Equal("openai/gpt-6", await menu.ChooseModelFromListAsync(listed.ModelIds, 3, CancellationToken.None, openRouter: SettingsMenu.OpenRouterFacts(listed, RouterUrl)));
        Assert.Contains("💲 price: free", Output[mark..], StringComparison.Ordinal);
        Assert.Contains("2 of 4", Output[mark..], StringComparison.Ordinal);
        pane.Dispose();
    }

    /// <summary>Alt+M opens the maker list with counts; Enter on a maker sets it and the list narrows; Esc in the maker list keeps the one set.</summary>
    [Fact]
    public async Task OpenRouterPicker_TheMakerList_SetsTheMaker_EscKeepsIt()
    {
        _console.Profile.Width = 140;
        var (menu, pane) = PaneMenu();
        var listed = RouterListed();
        var facts = SettingsMenu.OpenRouterFacts(listed, RouterUrl);
        // The maker list: (all makers), anthropic, meta, openai; Down picks anthropic. Back on the models, Enter picks the first shown.
        Push(Keys.Alt('m'), Keys.Down, Keys.Enter, Keys.Enter);
        Assert.Equal("anthropic/claude-haiku-5.5", await menu.ChooseModelFromListAsync(listed.ModelIds, -1, CancellationToken.None, openRouter: facts));
        string drawn = Output;
        Assert.Contains(HostedText.AllMakers, drawn, StringComparison.Ordinal);
        Assert.Matches(@"anthropic\s+2", drawn);
        Assert.Contains("🏢 anthropic", drawn, StringComparison.Ordinal);
        Assert.Contains("2 of 4", drawn, StringComparison.Ordinal);

        int mark = Output.Length;
        // Esc keeps anthropic; sort newest puts sonnet first, the cursor staying on haiku (now second), so Up reaches sonnet.
        Push(Keys.Alt('m'), Keys.Escape, Keys.Alt('o'), Keys.Up, Keys.Enter);
        Assert.Equal("anthropic/claude-sonnet-5.5", await menu.ChooseModelFromListAsync(listed.ModelIds, -1, CancellationToken.None, openRouter: facts));
        Assert.Contains("🏢 anthropic", Output[mark..], StringComparison.Ordinal);
        Assert.Contains("⇅ sort (newest)", Output[mark..], StringComparison.Ordinal);
        pane.Dispose();
    }

    /// <summary>Filters that pass nothing leave the dim placeholder; the model in use is still listed when one would hide it.</summary>
    [Fact]
    public async Task OpenRouterPicker_NothingPasses_ShowsThePlaceholder_ButTheModelInUseStays()
    {
        _console.Profile.Width = 140;
        var (menu, pane) = PaneMenu();
        var listed = RouterListed();
        var facts = SettingsMenu.OpenRouterFacts(listed, RouterUrl);
        Push(Keys.Alt('p'), Keys.Alt('i'), Keys.Escape);   // free + pictures: nothing (the free one takes text only)
        Assert.Null(await menu.ChooseModelFromListAsync(listed.ModelIds, -1, CancellationToken.None, openRouter: facts));
        Assert.Contains(HostedText.NoFilterMatch, Output, StringComparison.Ordinal);

        int mark = Output.Length;
        Push(Keys.Enter);   // the same filters with gpt-6 in use: it stays listed and is picked
        Assert.Equal("openai/gpt-6", await menu.ChooseModelFromListAsync(listed.ModelIds, 3, CancellationToken.None, openRouter: facts));
        Assert.DoesNotContain(HostedText.NoFilterMatch, Output[mark..], StringComparison.Ordinal);
        pane.Dispose();
    }

    /// <summary>At 80 columns the buttons take two rows, the split before 🧠; at 140, one.</summary>
    [Fact]
    public async Task OpenRouterPicker_ANarrowWindow_TakesTwoButtonRows()
    {
        foreach (int width in new[] { 140, 80 })
        {
            _console.Profile.Width = width;
            int mark = Output.Length;
            var (menu, pane) = PaneMenu();
            var listed = RouterListed();
            Push(Keys.Escape);
            await menu.ChooseModelFromListAsync(listed.ModelIds, -1, CancellationToken.None, openRouter: SettingsMenu.OpenRouterFacts(listed, RouterUrl));
            var lines = Output[mark..].Split('\n');
            Assert.Equal(width > 100, lines.First(l => l.Contains("🏢 maker: all", StringComparison.Ordinal)).Contains("🧠 reasoning", StringComparison.Ordinal));
            Assert.Equal(width <= 100, lines.Any(l => l.TrimStart().StartsWith("🧠 reasoning", StringComparison.Ordinal)));
            pane.Dispose();
        }
    }

    /// <summary>Gemini's list and a self-hosted one keep the plain picker: no facts, no buttons.</summary>
    [Fact]
    public async Task OpenRouterPicker_OtherServers_DrawNoButtons()
    {
        Assert.Null(SettingsMenu.OpenRouterFacts(RouterListed(), new Uri("https://generativelanguage.googleapis.com/v1beta/openai")));
        Assert.Null(SettingsMenu.OpenRouterFacts(RouterListed(), new Uri("http://10.0.0.5:8000/v1")));
        Assert.Null(SettingsMenu.OpenRouterFacts(new ProbeResult(true, ["a"], "1"), RouterUrl));   // no list body
        _console.Profile.Width = 140;
        var (menu, pane) = PaneMenu();
        Push(Keys.Escape);
        await menu.ChooseModelFromListAsync(["a", "b"], 0, CancellationToken.None);
        Assert.DoesNotContain("🏢", Output, StringComparison.Ordinal);
        pane.Dispose();
    }
}

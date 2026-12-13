using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The OpenRouter picker's buttons (2026-12-13, Item #1): each stop's match, each order, the presses, the hint and the row's width.</summary>
public sealed class OpenRouterModelFilterTests
{
    private static HostedModelFacts F(decimal? prompt = null, decimal? completion = null, int window = 131_072, bool reasons = false, bool? pictures = null,
        long? created = null) => new()
    {
        Window = new ContextLength(window, "test"),
        PromptPrice = prompt,
        CompletionPrice = completion,
        Reasons = reasons,
        Pictures = pictures,
        Created = created is { } c ? DateTimeOffset.FromUnixTimeSeconds(c) : null,
    };

    [Fact]
    public void Matches_EachStop()
    {
        var none = OpenRouterModelFilter.None;
        Assert.True(none.Matches("a/x", null));
        Assert.False(none.Active);

        var free = none with { Price = 1 };
        Assert.True(free.Matches("a/x", F(0, 0)));
        Assert.False(free.Matches("a/x", F(0, 0.000001m)));
        Assert.False(free.Matches("a/x", F(0, null)));        // an unknown price passes only any
        Assert.False(free.Matches("openrouter/auto", F(-1, -1)));   // a router's

        var dollar = none with { Price = 2 };
        Assert.True(dollar.Matches("a/x", F(0.000001m, 0.000005m)));    // exactly $1 per M
        Assert.False(dollar.Matches("a/x", F(0.0000011m, 0.000005m)));
        Assert.False(dollar.Matches("a/x", null));
        Assert.True((none with { Price = 3 }).Matches("a/x", F(0.000003m, 0.000015m)));

        Assert.True((none with { Window = 1 }).Matches("a/x", F(window: 128_000)));
        Assert.False((none with { Window = 1 }).Matches("a/x", F(window: 127_999)));
        Assert.False((none with { Window = 3 }).Matches("a/x", F(window: 999_999)));
        Assert.False((none with { Window = 2 }).Matches("a/x", null));

        Assert.True((none with { Reasons = true }).Matches("a/x", F(reasons: true)));
        Assert.False((none with { Reasons = true }).Matches("a/x", F()));
        Assert.True((none with { Pictures = true }).Matches("a/x", F(pictures: true)));
        Assert.False((none with { Pictures = true }).Matches("a/x", F(pictures: null)));   // a known yes only

        var anthropic = none with { Maker = "Anthropic" };
        Assert.True(anthropic.Matches("anthropic/claude-haiku-5.5", null));
        Assert.False(anthropic.Matches("openai/gpt-6", null));
        Assert.Equal("openrouter", OpenRouterModelFilter.MakerOf("openrouter/auto"));
        Assert.Equal("solo", OpenRouterModelFilter.MakerOf("solo"));
        Assert.True(anthropic.Active);
    }

    [Fact]
    public void Arrange_EachOrder_UnknownsLast_TiesByName()
    {
        var facts = new Dictionary<string, HostedModelFacts>
        {
            ["b/cheap"] = F(0.0000001m, 0.0000002m, window: 32_000, created: 300),
            ["a/free"] = F(0, 0, window: 1_000_000, created: 100),
            ["c/dear"] = F(0.00001m, 0.00003m, window: 200_000, created: 200),
            ["d/router"] = F(-1, -1, window: 2_000_000),
        };
        string[] ids = ["d/router", "c/dear", "e/unknown", "b/cheap", "a/free", "B/cheap"];
        HostedModelFacts? Of(string id) => facts.TryGetValue(id, out var f) ? f : null;

        Assert.Equal(["a/free", "B/cheap", "b/cheap", "c/dear", "d/router", "e/unknown"], OpenRouterModelFilter.None.Arrange(ids, Of));   // the exact spelling breaks a tie, as ModelOrder
        var sorts = OpenRouterModelFilter.None with { Sort = OpenRouterModelSort.Newest };
        Assert.Equal(["b/cheap", "c/dear", "a/free", "B/cheap", "d/router", "e/unknown"], sorts.Arrange(ids, Of));
        Assert.Equal(["a/free", "b/cheap", "c/dear", "B/cheap", "d/router", "e/unknown"], (sorts with { Sort = OpenRouterModelSort.Price }).Arrange(ids, Of));
        Assert.Equal(["d/router", "a/free", "c/dear", "b/cheap", "B/cheap", "e/unknown"], (sorts with { Sort = OpenRouterModelSort.Context }).Arrange(ids, Of));
    }

    [Fact]
    public void Press_CyclesEachStop_AndTheTitlesFollow()
    {
        var f = OpenRouterModelFilter.None;
        Assert.Equal(["🏢 maker: all", "💲 price: any", "📐 context: any", "🧠 reasoning", "🖼️ pictures", "⇅ sort (name)"], f.Buttons().Select(b => b.Title));
        Assert.All(f.Buttons(), b => Assert.False(b.On));
        Assert.Equal(['m', 'p', 'c', 'r', 'i', 'o'], f.Buttons().Select(b => b.Key!.Value));

        var priced = f.Press(OpenRouterModelFilter.PriceIndex).Press(OpenRouterModelFilter.PriceIndex).Press(OpenRouterModelFilter.PriceIndex);
        Assert.Equal("💲 price: ≤ $5", priced.Buttons()[OpenRouterModelFilter.PriceIndex].Title);
        Assert.True(priced.Buttons()[OpenRouterModelFilter.PriceIndex].On);
        Assert.Equal(0, priced.Press(OpenRouterModelFilter.PriceIndex).Price);   // wraps to any
        Assert.Equal("📐 context: 1M+", f.Press(2).Press(2).Press(2).Buttons()[2].Title);
        Assert.True(f.Press(OpenRouterModelFilter.ReasonsIndex).Reasons);
        Assert.True(f.Press(OpenRouterModelFilter.PicturesIndex).Pictures);
        Assert.Equal(OpenRouterModelSort.Newest, f.Press(OpenRouterModelFilter.SortIndex).Sort);
        Assert.Equal(OpenRouterModelSort.Name, f.Press(5).Press(5).Press(5).Press(5).Sort);
        Assert.False(f.Press(OpenRouterModelFilter.SortIndex).Buttons()[OpenRouterModelFilter.SortIndex].On);   // never lit
        Assert.Same(f, f.Press(OpenRouterModelFilter.MakerIndex));   // the maker's list is the picker's
        Assert.Equal("🏢 anthropic", (f with { Maker = "anthropic" }).Buttons()[0].Title);
        Assert.Equal(16 + 3, TextCells.Width((f with { Maker = "cognitivecomputations" }).Buttons()[0].Title));   // cut at 16 cells
    }

    [Fact]
    public void TheHint_Fits_AndTheRow_IsOneAt120Columns_TwoAt80()
    {
        string hint = MenuFilter.HintBeforeEsc(HostedText.OpenRouterPickerKeys, "");
        Assert.Equal("Enter = choose · Alt + m maker · p price · c context · r reasons · i pictures · o sort · type = filter · Esc = keep", hint);
        Assert.True(TextCells.Width(hint) <= 119);
        Assert.Contains(HostedText.OpenRouterAltKeys, MenuFilter.HintBeforeEsc(HostedText.OpenRouterPickerKeys, "son"), StringComparison.Ordinal);

        var widest = OpenRouterModelFilter.WidestButtons(["anthropic", "cognitivecomputations"]);
        int width = TextCells.Width(MenuPane.ButtonRowLead + MenuPane.ButtonRowText(widest));
        Assert.InRange(width, 81, 118);
        Assert.Equal(width, TextCells.Width(MenuPane.ButtonRowLead + MenuPane.ButtonRowText(OpenRouterModelFilter.WidestButtons(["a", "cognitivecomputations-xl-long"]))));   // the cap never widens

        Assert.Null(HostedText.FilterCaption("", 304, 304, buttons: false));
        Assert.Equal("6 of 304", HostedText.FilterCaption("", 6, 304, buttons: true));
        Assert.Equal("Filter: sonnet · 3 of 304", HostedText.FilterCaption("sonnet", 3, 304, buttons: true));
    }
}

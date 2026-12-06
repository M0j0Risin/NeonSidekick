using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/hf</c>'s list page, built pure from a view (2026-12-05): the caption's rows and note, the placeholder rows, the counts with a reading or
/// an offer, the hints, the ghost, the strip's tabs and sorts, and a typed <c>[</c> shown as typed.
/// </summary>
public sealed class HfMenuTests
{
    private static readonly IReadOnlyList<HfRepo> Loaded =
    [
        HfTestData.Repo("unsloth/Qwen3-8B-GGUF", parameters: 8_000_000_000, context: 40960),
        HfTestData.Repo("bartowski/gemma-3-12b-GGUF", parameters: 12_000_000_000, license: "gemma"),
    ];

    private static HfListView View(string text = "", IReadOnlyList<HfRepo>? loaded = null, string? failure = null, bool pending = false, int hidden = 0,
        HfFit? fit = null, HfOffer? offer = null, string? ghost = null, int tab = 0, int sort = 0) =>
        new(text, tab, sort, loaded, hidden, failure, pending, fit ?? HfTestData.Fit(), offer, ghost, 160);

    [Fact]
    public void TheStrip_GgufAndAll_EachWithTheFiveSorts()
    {
        var (page, _) = HfMenu.ListPage(View(loaded: Loaded, tab: 1, sort: 3));
        Assert.Equal([HfText.GgufTab, HfText.AllTab], page.Tabs!.Select(t => t.Title));
        Assert.All(page.Tabs!, t => Assert.Equal(["trending", "downloads", "likes", "new", "updated"], t.SubTabs!.Select(s => s.Title)));
        Assert.Equal(1, page.Tab);
        Assert.Equal(3, page.Sub);
        Assert.Equal(HfMenu.FilterMaxLength, page.FilterMaxLength);
        Assert.True(page.TabButtons);
        var f5 = page.Buttons![HfMenu.F5Index];
        Assert.True(f5.Hidden && f5.OnAnyPage);
        Assert.Equal(ConsoleKey.F5, f5.NamedKey);
        Assert.Null(page.Buttons[HfMenu.RefreshIndex].Key);   // no letters on the list
    }

    [Fact]
    public void TheCaption_SearchCountsLegend_TheFitLegendAsTheNote()
    {
        var (page, shown) = HfMenu.ListPage(View(text: "qwen", loaded: Loaded, hidden: 6));
        Assert.Single(shown);
        Assert.Equal(HfText.SearchRow("qwen") + "\n" + HfText.Counts(1, 2, false, 6, "trending") + "\n" + HfText.ListLegendTail, page.Caption);
        Assert.Equal(EmbeddedLlmText.FitMarksLegend, page.CaptionNote);
        Assert.True(page.CaptionKeepLines && page.CaptionGrows);
        Assert.Equal("qwen", page.Filter);
    }

    [Fact]
    public void TheCaption_FiveRowsAtThirtyRows_TheNoteCutFirstAtTheFloor()
    {
        var (page, _) = HfMenu.ListPage(View(text: "qwen", loaded: Loaded));
        var rows = MenuPane.CaptionLines(page, 120, MenuPane.CaptionRoom(30, 2, 1, 3, 50));
        Assert.Equal(5, rows.Count);
        Assert.True(rows[0].Dim && rows[0].Text.Length == 0);
        Assert.True(rows[1].Dim);
        Assert.StartsWith("Search: qwen", rows[2].Text);
        var floor = MenuPane.CaptionLines(page, 120, 3);
        Assert.Equal(3, floor.Count);
        Assert.All(floor, r => Assert.False(r.Dim));
    }

    [Fact]
    public void TheReadingLine_FollowsTheCounts_AndAnOfferTakesItsPlace()
    {
        var (read, _) = HfMenu.ListPage(View(text: "qwen fits", loaded: Loaded));
        Assert.Contains(" · words qwen · ", read.Caption);
        var offer = HfComplete.For("qwen vi", Loaded, "31.5 GiB usable")!;
        var (offered, _) = HfMenu.ListPage(View(text: "qwen vi", loaded: Loaded, offer: offer, ghost: offer.Ghost));
        Assert.Contains(HfComplete.Line(offer), offered.Caption);
        Assert.Equal("sion", offered.CaptionGhost);
        Assert.Equal(HfText.HintOffer, offered.Hint);
    }

    [Fact]
    public void TheHint_IdleTypedOffered()
    {
        Assert.Equal(HfText.HintIdle, HfMenu.ListPage(View(loaded: Loaded)).Page.Hint);
        Assert.Equal(HfText.HintTyped, HfMenu.ListPage(View(text: "q", loaded: Loaded)).Page.Hint);
        Assert.Null(HfMenu.ListPage(View(text: "q", loaded: Loaded)).Page.CaptionGhost);
    }

    [Theory]
    [InlineData(null, false, HfText.Searching)]
    [InlineData("Hugging Face didn't answer in time; F5 tries again.", false, HfText.TimedOut)]
    public void APlaceholder_BeforeAnAnswer_OrAfterAFailure(string? failure, bool pending, string line)
    {
        var (page, shown) = HfMenu.ListPage(View(failure: failure, pending: pending));
        Assert.Empty(shown);
        Assert.True(page.Placeholder);
        Assert.Equal([Theme.DimMarkup(line)], page.Rows);
    }

    [Fact]
    public void APlaceholder_WhileASearchWaits_AndNothingMatches()
    {
        var (waiting, _) = HfMenu.ListPage(View(text: "zzz", loaded: Loaded, pending: true));
        Assert.Equal([Theme.DimMarkup(HfText.NoLoadedMatch)], waiting.Rows);
        var (none, _) = HfMenu.ListPage(View(text: "zzz", loaded: Loaded, hidden: 6));
        Assert.Equal([Theme.DimMarkup(HfText.NothingMatches("zzz", 6))], none.Rows);
        var (allTab, _) = HfMenu.ListPage(View(text: "zzz", loaded: Loaded, hidden: 6, tab: 1));
        Assert.Equal([Theme.DimMarkup(HfText.NothingMatches("zzz", 0))], allTab.Rows);
    }

    [Fact]
    public void ATypedBracket_ShowsAsTyped()
    {
        var (page, _) = HfMenu.ListPage(View(text: "[q4]", loaded: Loaded));
        _ = new Spectre.Console.Markup(page.Rows[0]);   // valid markup
        Assert.Contains("[[q4]]", page.Rows[0]);
    }

    [Fact]
    public void NoEmbeddedService_NoNote_NoMarks()
    {
        var (page, _) = HfMenu.ListPage(View(loaded: Loaded, fit: HfTestData.NoService()));
        Assert.Null(page.CaptionNote);
        Assert.DoesNotContain("✅", page.Rows[0]);
    }

    [Fact]
    public void ARow_TheLicenseMark_AndTheCutOrderOnANarrowWindow()
    {
        var fit = HfTestData.Fit();
        string wide = HfMenu.RowMarkup(Loaded[1], fit, 160);
        Assert.Contains(HfText.LicenseGlyph, wide);
        Assert.Contains("♥", wide);
        string narrow = HfMenu.RowMarkup(Loaded[1], fit, 90);
        Assert.DoesNotContain("♥", narrow);
        Assert.Contains("bartowski/gemma", narrow);
    }

    [Fact]
    public void TheFooter_IsTheRowsRepo()
    {
        var (page, shown) = HfMenu.ListPage(View(loaded: Loaded));
        var footer = page.Footer!(0, 1)!;
        Assert.StartsWith(shown[1].Id, footer.Text);
        Assert.Null(page.Footer(0, 5));
    }
}

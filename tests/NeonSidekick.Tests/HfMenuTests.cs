using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/hf</c>'s list page, built pure from a view (2026-12-05): the caption's rows and note, the placeholder rows, the counts with a reading or
/// an offer, the hints, the ghost, the strip's one tab and its sorts, a typed <c>[</c> shown as typed; since 2026-12-06 the columns set to
/// their widths, the legends as buttons, and the Files tab's table.
/// </summary>
public sealed class HfMenuTests
{
    private static readonly IReadOnlyList<HfRepo> Loaded =
    [
        HfTestData.Repo("unsloth/Qwen3-8B-GGUF", parameters: 8_000_000_000, context: 40960),
        HfTestData.Repo("bartowski/gemma-3-12b-GGUF", parameters: 12_000_000_000, license: "gemma"),
    ];

    private static HfListView View(string text = "", IReadOnlyList<HfRepo>? loaded = null, string? failure = null, bool pending = false,
        HfFit? fit = null, HfOffer? offer = null, string? ghost = null, int sort = 0) =>
        new(text, sort, loaded, failure, pending, fit ?? HfTestData.Fit(), offer, ghost, 160);

    [Fact]
    public void TheStrip_OneTab_WithTheFiveSorts()
    {
        // 2026-12-06 (the user's call): GGUF chat models only, the tab's title left off the strip, ←/→ still sorting.
        var (page, _) = HfMenu.ListPage(View(loaded: Loaded, sort: 3));
        var tab = Assert.Single(page.Tabs!);
        Assert.Equal(["trending", "downloads", "likes", "new", "updated"], tab.SubTabs!.Select(s => s.Title));
        Assert.Equal(3, page.Sub);
        Assert.True(page.TabButtons && page.HideLoneTab);
        Assert.Equal(HfMenu.FilterMaxLength, page.FilterMaxLength);
        var f5 = page.Buttons![HfMenu.F5Index];
        Assert.True(f5.Hidden && f5.OnAnyPage);
        Assert.Equal(ConsoleKey.F5, f5.NamedKey);
        Assert.Null(page.Buttons[HfMenu.RefreshIndex].Key);   // no letters on the list
        Assert.Single(MenuPane.TopRows(page, 160));
        Assert.DoesNotContain(HfText.ListTab, MenuPane.TopMarkup(page));
        Assert.Contains(HfText.RefreshButton, MenuPane.TopMarkup(page));
        Assert.Empty(MenuPane.SubStripRows(page, 160));
    }

    [Fact]
    public void TheCaption_SearchAndCounts_BothLegendsAsTheNote()
    {
        var (page, shown) = HfMenu.ListPage(View(text: "qwen", loaded: Loaded));
        Assert.Single(shown);
        Assert.Equal("\n" + HfText.SearchRow("qwen") + "\n\n" + HfText.Counts(1, 2, false, "trending"), page.Caption);
        Assert.Equal(EmbeddedLlmText.FitMarksLegend + "\n" + HfText.ListLegendTail, page.CaptionNote);
        Assert.Equal(2, page.CaptionButtons!.Count);
        Assert.Equal(HfText.FitLegendItems.Select(i => i.Title), page.CaptionButtons[0]!.Select(b => b.Title));
        Assert.Equal(HfText.CapabilityLegendItems.Select(i => i.Title), page.CaptionButtons[1]!.Select(b => b.Title));
        Assert.True(page.CaptionKeepLines && page.CaptionGrows);
        Assert.Equal("qwen", page.Filter);
        Assert.Equal("14 of 100 · sorted by likes", HfText.Counts(14, 100, true, "likes"));
    }

    [Fact]
    public void TheCaption_SevenRowsAtThirtyRows_TheLegendsCutFirst_ThenTheBlanks()
    {
        var (page, _) = HfMenu.ListPage(View(text: "qwen", loaded: Loaded));
        var rows = MenuPane.CaptionLines(page, 120, MenuPane.CaptionRoom(30, 2, 1, 3, 50));
        Assert.Equal(7, rows.Count);
        Assert.True(rows[0].Dim && rows[0].Text.Length == 0);
        Assert.True(rows[1].Dim && rows[2].Dim);
        Assert.Equal("", rows[3].Text);
        Assert.StartsWith("Search: qwen", rows[4].Text);
        Assert.Equal("", rows[5].Text);
        Assert.StartsWith("2 found", rows[6].Text);

        Assert.Equal(6, MenuPane.CaptionLines(page, 120, 5).Count);   // the note's blank, the fit legend, the caption
        Assert.Equal(4, MenuPane.CaptionLines(page, 120, 4).Count);   // the caption alone
        var floor = MenuPane.CaptionLines(page, 120, 3);
        Assert.Equal(2, floor.Count);
        Assert.StartsWith("Search: qwen", floor[0].Text);
        Assert.StartsWith("2 found", floor[1].Text);
        Assert.All(floor, r => Assert.False(r.Dim));
    }

    [Fact]
    public void TheLegendButtons_AreLitByTheSearch_AndTheirWordsAreInButtonOrder()
    {
        var (page, _) = HfMenu.ListPage(View(text: "qwen vision fits", loaded: Loaded));
        Assert.True(page.CaptionButtons![0]![0].On);    // ✅ fits
        Assert.False(page.CaptionButtons[0]![1].On);
        Assert.True(page.CaptionButtons[1]![1].On);     // 👁️ vision
        Assert.Equal(["fits", "smallctx", "nofit", "cpu", "drafter", "vision", "tools", "uncensored", "terms", "gated"], HfMenu.LegendWords(HfTestData.Fit()));
        Assert.Equal(["drafter", "vision", "tools", "uncensored", "terms", "gated"], HfMenu.LegendWords(HfTestData.NoService()));
        Assert.Equal("The search is at its 120 characters: take a word out first.", HfText.SearchFull(120));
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
        Assert.Equal("Enter = open · type = search · ←/→ sort · F5 = refresh · Esc = close", HfText.HintIdle);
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
        var (none, _) = HfMenu.ListPage(View(text: "zzz", loaded: Loaded));
        Assert.Equal([Theme.DimMarkup(HfText.NothingMatches("zzz"))], none.Rows);
        Assert.Equal("Nothing on Hugging Face matches \"zzz\".", HfText.NothingMatches("zzz"));
    }

    [Fact]
    public void ATypedBracket_ShowsAsTyped()
    {
        var (page, _) = HfMenu.ListPage(View(text: "[q4]", loaded: Loaded));
        _ = new Spectre.Console.Markup(page.Rows[0]);   // valid markup
        Assert.Contains("[[q4]]", page.Rows[0]);
    }

    [Fact]
    public void NoEmbeddedService_TheCapabilityLegendAlone_NoMarks()
    {
        var (page, _) = HfMenu.ListPage(View(loaded: Loaded, fit: HfTestData.NoService()));
        Assert.Equal(HfText.ListLegendTail, page.CaptionNote);
        Assert.Single(page.CaptionButtons!);
        Assert.DoesNotContain("✅", page.Rows[0]);
    }

    [Fact]
    public void ARow_TheLicenseMark_AndTheCutOrderOnANarrowWindow()
    {
        var fit = HfTestData.Fit();
        var columns = HfColumns.Of(Loaded, fit);
        string wide = HfMenu.RowMarkup(Loaded[1], fit, 160, columns);
        Assert.Contains(HfText.LicenseGlyph, wide);
        Assert.Contains("♥", wide);
        string narrow = HfMenu.RowMarkup(Loaded[1], fit, 90, columns);
        Assert.DoesNotContain("♥", narrow);
        Assert.Contains("bartowski/gemma", narrow);
    }

    [Fact]
    public void TheColumns_StartOnTheSameCell_CutIdOrNot_AndEveryRowIsAsWide()
    {
        // 2026-12-06 (the user's ask): a cut id pushed every later column a cell right.
        var fit = HfTestData.Fit();
        var repos = new List<HfRepo>
        {
            HfTestData.Repo("unsloth/Qwen4-35B-A3B-GGUF", parameters: 35_000_000_000, context: 262_144),
            HfTestData.Repo("AtomicChat/Qwen4-35B-A3B-Uncensored-Heretic-GGUF-with-a-long-name", parameters: 35_000_000_000, license: "other", tools: null),
            HfTestData.Repo("a/tiny", parameters: 500_000_000),
        };
        var columns = HfColumns.Of(repos, fit);
        var rows = repos.Select(r => Plain(HfMenu.RowMarkup(r, fit, 140, columns))).ToList();
        int sizesAt = rows[0].LastIndexOf(HfReport.Sizes(repos[0]), StringComparison.Ordinal);
        Assert.All(rows.Zip(repos), pair => Assert.Equal(TextCells.Width(rows[0][..sizesAt]), TextCells.Width(pair.First[..pair.First.LastIndexOf(HfReport.Sizes(pair.Second), StringComparison.Ordinal)])));
        Assert.All(rows, row => Assert.Equal(TextCells.Width(rows[0]), TextCells.Width(row)));
        Assert.True(columns.Sizes >= HfColumns.SizesFloor && columns.Best >= HfColumns.BestFloor);
    }

    [Fact]
    public void TheFilesTab_QuantRows_LineUpWithTheHeading_InEveryShape()
    {
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("a/b-GGUF", files: [new HfFile("b-Q4_K_M.gguf", 5_000_000_000), new HfFile("b-UD-IQ1_S.gguf", 2_000_000_000)]);
        var quants = fit.Quants(repo);
        foreach (bool running in new[] { false, true })
        {
            var columns = new HfQuantColumns(10, 0, running);
            string heading = HfMenu.HeadingRow(columns, null);
            int fileAt = TextCells.Width(heading[..heading.IndexOf("File", StringComparison.Ordinal)]);
            foreach (var q in quants)
            {
                string row = Plain(HfMenu.QuantRow(repo, q, fit, null, null, columns));
                int at = row.IndexOf(q.Quant.Shown, StringComparison.Ordinal);
                Assert.Equal(fileAt, TextCells.Width(row[..at]));
                Assert.StartsWith("  ", row);   // the pointer's room, never a ▸
            }

            Assert.Equal(running, heading.Contains("vs running", StringComparison.Ordinal));
        }

        string named = HfMenu.QuantRow(repo, quants[0], fit, null, null, new HfQuantColumns(10, 0, false), named: true);
        Assert.Contains(Theme.AccentMarkup(TextCells.Cell(quants[0].Quant.Label, 10)), named);
        Assert.DoesNotContain(HfText.DynamicNote, Plain(HfMenu.QuantRow(repo, quants[1], fit, null, null, new HfQuantColumns(10, 0, false))));
        Assert.Equal(["Quant", "Size", "Context (8-bit KV)", "", "vs running", "File"], HfText.QuantHeading("Context (8-bit KV)", vsRunning: true));
        Assert.Equal("4 files", HfText.FileCount(4));
        Assert.Equal("1 file", HfText.FileCount(1));
        Assert.Equal("Enter/q = copy quant · a = ask", HfText.FileStopKeys);
        Assert.Equal(("⧉  id", "copy id", "⧉  quant"), (HfText.CopyIdAction, HfText.CopyIdWord, HfText.CopyQuantButton));
    }

    [Fact]
    public void TheFooter_IsTheRowsRepo()
    {
        var (page, shown) = HfMenu.ListPage(View(loaded: Loaded));
        var footer = page.Footer!(0, 1)!;
        Assert.StartsWith(shown[1].Id, footer.Text);
        Assert.Null(page.Footer(0, 5));
    }

    /// <summary>A row's markup as the text it draws.</summary>
    private static string Plain(string markup) => Spectre.Console.Markup.Remove(markup);
}

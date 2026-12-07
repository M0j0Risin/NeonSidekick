using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console.Testing;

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
        HfFit? fit = null, HfOffer? offer = null, string? ghost = null, int sort = 0, HfFitChoice choice = HfFitChoice.Any, int? caret = null) =>
        new(text, sort, loaded, failure, pending, fit ?? HfTestData.Fit(), offer, ghost, 160, choice, caret);

    [Fact]
    public void TheStrip_OneTab_NoSorts_F6TheSortButton_TheLinkSortedBy()
    {
        // 2026-12-06 (the user's asks): GGUF chat models only, the tab's title left off the strip; the sort on F6 and the "sorted by …" link.
        var (page, _) = HfMenu.ListPage(View(loaded: Loaded, sort: 3));
        var tab = Assert.Single(page.Tabs!);
        Assert.Null(tab.SubTabs);
        Assert.Equal(["trending", "downloads", "likes", "new", "updated"], HfText.Sorts.Select(s => s.Title));
        var sort = page.Buttons![HfMenu.SortIndex];
        Assert.True(sort.Hidden && sort.OnAnyPage);
        Assert.Equal(ConsoleKey.F6, sort.NamedKey);
        Assert.Equal(("sorted by new", HfMenu.SortIndex), page.CaptionLink);
        Assert.Equal(("sorted by trending", HfMenu.SortIndex), HfMenu.ListPage(View(loaded: Loaded)).Page.CaptionLink);
        Assert.Equal(HfMenu.SortIndex + 1, HfMenu.LegendIndex);
        Assert.True(page.CaptionBlanksRuled);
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
    public void TheCaption_SearchAndCounts_TheFiltersAsTheNote_TheFitLegendUnderTheList()
    {
        var (page, shown) = HfMenu.ListPage(View(text: "qwen", loaded: Loaded));
        Assert.Single(shown);
        Assert.Equal("\n" + HfText.SearchRow("qwen") + "\n\n" + HfText.Counts(1, 2, false, "trending"), page.Caption);
        // 2026-12-06: the "this PC" row (the cycle, 📦, ✓), the capability row; the fit legend under the list since 2026-12-07 (the user's ask).
        string cycle = HfText.FitCycleTitle(HfFitChoice.Any);
        Assert.Equal(HfText.HereLegend(cycle) + "\n" + HfText.ListLegendTail, page.CaptionNote);
        Assert.Equal(HfTestData.Fit().MarksLegend, page.ListNote);
        Assert.Equal(2, page.CaptionButtons!.Count);
        Assert.Equal([cycle, "📦 catalog", "✓ installed"], page.CaptionButtons[0]!.Select(b => b.Title));
        Assert.Equal(HfText.CapabilityLegendItems.Select(i => i.Title), page.CaptionButtons[1]!.Select(b => b.Title));
        Assert.Equal("⚡ drafter · 👁️ vision · 🛠️ tools · ⛓️‍💥 uncensored · 🔒 gated", HfText.ListLegendTail);
        Assert.Equal(["✅ fits", "🚫 won't fit", "✅/🚫 any fit"], new[] { HfFitChoice.Fits, HfFitChoice.NoFit, HfFitChoice.Any }.Select(HfText.FitCycleTitle));
        Assert.True(page.CaptionKeepLines && page.CaptionGrows);
        Assert.Equal("qwen", page.Filter);
        Assert.Equal("14 of 100 · sorted by likes", HfText.Counts(14, 100, true, "likes"));
    }

    [Fact]
    public void TheFitLegend_NoTortoiseUnderVramOnly_InTheList_TheFilesRow_AndTheTools()
    {
        // 2026-12-07 (the user's ask, as /server since 2026-12-06): no 🐢 where none can show, in every /hf place the legend is.
        var only = HfTestData.Fit(effective: HfTestData.Effective(d => d.EmbeddedVramOnly = true));
        var off = HfTestData.Fit(effective: HfTestData.Effective(d => d.EmbeddedVramOnly = false));
        Assert.Equal(EmbeddedLlmText.FitMarksLegendFor(partlyCpu: false), only.MarksLegend);
        foreach (var text in new[] { HfMenu.ListPage(View(loaded: Loaded, fit: only)).Page.ListNote!, HfReport.LegendRow(only), HfReport.Legend(only) })
        {
            Assert.StartsWith(EmbeddedLlmText.FitMarksLegendFor(partlyCpu: false), text);
            Assert.DoesNotContain("🐢", text);
        }

        foreach (var text in new[] { HfMenu.ListPage(View(loaded: Loaded, fit: off)).Page.ListNote!, HfReport.LegendRow(off), HfReport.Legend(off) })
        {
            Assert.Contains("🐢 partly on the CPU", text);
        }
    }

    [Fact]
    public async Task TheFitLegend_DrawsUnderTheList_NeverOverSearch()
    {
        // 2026-12-07 (the user's ask): on the pane, the legend comes after the list's rows, never in the caption over Search:.
        using var console = new Spectre.Console.Testing.TestConsole().Interactive();
        console.Profile.Width = 160;
        console.Profile.Height = 40;
        using var pane = new ScreenPane(console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        pane.Show();
        console.Input.PushKey(ConsoleKey.Escape);
        var menu = new MenuPane(pane, new KeySource(console.Input, TimeSpan.FromMilliseconds(1)));
        var (page, _) = HfMenu.ListPage(View(loaded: Loaded));
        Assert.Null(await menu.PickAsync(page, 0, CancellationToken.None));
        menu.Close();
        string output = console.Output;
        int legend = output.IndexOf(HfTestData.Fit().MarksLegend, StringComparison.Ordinal);
        Assert.True(legend > output.IndexOf("Search:", StringComparison.Ordinal));
        Assert.True(legend > output.IndexOf("Qwen3-8B", StringComparison.Ordinal));
    }

    [Fact]
    public void TheCaption_SevenRowsAtThirtyRows_TheLegendsCutFirst_ThenTheBlanks()
    {
        // 2026-12-06: the legend rows (this PC's filters, the model's); the fit legend went under the list on 2026-12-07 (MenuPage.ListNote).
        var (page, _) = HfMenu.ListPage(View(text: "qwen", loaded: Loaded));
        var rows = MenuPane.CaptionLines(page, 120, MenuPane.CaptionRoom(30, 2, 1, 3, 50));
        Assert.Equal(7, rows.Count);
        Assert.True(rows[0].Dim && rows[0].Text.Length == 0);
        Assert.True(rows[1].Dim && rows[2].Dim);
        Assert.Equal("", rows[3].Text);
        Assert.StartsWith("Search: qwen", rows[4].Text);
        Assert.Equal("", rows[5].Text);
        Assert.StartsWith("2 found", rows[6].Text);

        Assert.Equal(6, MenuPane.CaptionLines(page, 120, 5).Count);   // the note's blank, this PC's filters, the caption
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
        var (page, _) = HfMenu.ListPage(View(text: "qwen vision catalog", loaded: Loaded, choice: HfFitChoice.Fits));
        Assert.True(page.CaptionButtons![0]![0].On);    // the cycle, on fits
        Assert.Equal("✅ fits", page.CaptionButtons[0]![0].Title);
        Assert.True(page.CaptionButtons[0]![1].On);     // 📦 catalog
        Assert.False(page.CaptionButtons[0]![2].On);
        Assert.True(page.CaptionButtons[1]![1].On);     // 👁️ vision
        Assert.False(HfMenu.ListPage(View(loaded: Loaded)).Page.CaptionButtons![0]![0].On);   // any: unlit
        Assert.Equal(["fits", "catalog", "installed", "drafter", "vision", "tools", "uncensored", "gated"], HfMenu.LegendWords(HfTestData.Fit()));
        var noMarks = new HfFit(HfTestData.Effective(), null, LlamaBackend.Cuda, service: true);
        Assert.Equal(["catalog", "installed", "drafter", "vision", "tools", "uncensored", "gated"], HfMenu.LegendWords(noMarks));
        Assert.Equal(["drafter", "vision", "tools", "uncensored", "gated"], HfMenu.LegendWords(HfTestData.NoService()));
        var (why, _) = HfMenu.ListPage(View(loaded: Loaded, fit: noMarks));
        Assert.Equal(2, why.CaptionButtons!.Count);
        Assert.Equal(["📦 catalog", "✓ installed"], why.CaptionButtons[0]!.Select(b => b.Title));
        Assert.Equal(EmbeddedLlmText.FitNoneCaption(noMarks.WhyNone!.Value), why.ListNote);   // the reason under the list, in the legend's place
        Assert.Equal([HfFitChoice.NoFit, HfFitChoice.Any, HfFitChoice.Fits], new[] { HfFitChoice.Fits, HfFitChoice.NoFit, HfFitChoice.Any }.Select(HfMenu.NextFit));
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
        Assert.Equal("Enter = open · type = search · F6 = sort · F5 = refresh · Esc = close", HfText.HintIdle);
        Assert.DoesNotContain("←/→", HfText.HintTyped + HfText.HintOffer);
    }

    [Fact]
    public void TheSearchRow_DrawsTheCaret_WhereItIs()
    {
        // 2026-12-06 (the user's ask: ←/→ move in the search).
        Assert.Equal("Search: qwen▏ 27b", HfText.SearchRow("qwen 27b", 4));
        Assert.Equal(HfText.SearchRow("qwen"), HfText.SearchRow("qwen", 99));
        var (page, _) = HfMenu.ListPage(View(text: "qwen 27b", loaded: Loaded, caret: 4));
        Assert.Equal(4, page.FilterCaret);
        Assert.Contains("Search: qwen▏ 27b", page.Caption);
        Assert.Equal(8, HfMenu.ListPage(View(text: "qwen 27b", loaded: Loaded)).Page.FilterCaret);   // none given: the end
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
        Assert.Null(page.ListNote);   // no marks, no legend under the list (2026-12-07)
        Assert.DoesNotContain("✅", page.Rows[0]);
    }

    [Fact]
    public void TheFitChoice_KeepsItsRows_AndThePlaceholderNamesIt()
    {
        // 2026-12-06, the user's ask: fits, won't fit, any; ⚠️ rows only under any.
        var fit = HfTestData.Fit();
        long usable = fit.Usable!.Value;
        var fits = HfTestData.Repo("a/fits-GGUF", files: [new HfFile("x-Q4_K_M.gguf", 5_000_000_000)]);
        var small = HfTestData.Repo("a/small-GGUF", files: [new HfFile("x-Q4_K_M.gguf", usable - EmbeddedFit.ComputeBytes(LlamaBackend.Cuda) - (200L << 20))]);
        var wont = HfTestData.Repo("a/wont-GGUF", files: [new HfFile("x-Q4_K_M.gguf", 60_000_000_000)]);
        IReadOnlyList<HfRepo> rows = [fits, small, wont];
        Assert.Equal([FitMark.Fits, FitMark.SmallContext, FitMark.WontFit], rows.Select(r => fit.BestMark(r)));
        Assert.Equal([fits], HfMenu.ListPage(View(loaded: rows, choice: HfFitChoice.Fits)).Shown);
        Assert.Equal([wont], HfMenu.ListPage(View(loaded: rows, choice: HfFitChoice.NoFit)).Shown);
        Assert.Equal(rows, HfMenu.ListPage(View(loaded: rows, choice: HfFitChoice.Any)).Shown);
        Assert.Contains("✅ fits (", HfMenu.ListPage(View(loaded: rows, choice: HfFitChoice.Fits)).Page.Caption);
        var (none, _) = HfMenu.ListPage(View(loaded: [wont], choice: HfFitChoice.Fits));
        Assert.Equal([Theme.DimMarkup(HfText.NothingMatches("✅ fits"))], none.Rows);
    }

    /// <summary>
    /// A fit word typed overrides the cycle (2026-12-07, review #9): <c>qwen nofit</c> under fits keeps won't fit alone, the button reads won't
    /// fit, and a press takes the word out and steps on to any; the opening choice follows the marks (review #10).
    /// </summary>
    [Fact]
    public void ATypedFitWord_OverridesTheCycle_AndAPressTakesItOut()
    {
        var fit = HfTestData.Fit();
        var fits = HfTestData.Repo("a/fits-GGUF", files: [new HfFile("x-Q4_K_M.gguf", 5_000_000_000)]);
        var wont = HfTestData.Repo("a/wont-GGUF", files: [new HfFile("x-Q4_K_M.gguf", 60_000_000_000)]);
        var (page, shown) = HfMenu.ListPage(View(text: "gguf nofit", loaded: [fits, wont], choice: HfFitChoice.Fits));
        Assert.Equal([wont], shown);
        Assert.Contains(HfText.HereLegend(HfText.FitCycleTitle(HfFitChoice.NoFit)), page.CaptionNote);   // the cycle button reads won't fit
        Assert.DoesNotContain(HfText.HereLegend(HfText.FitCycleTitle(HfFitChoice.Fits)), page.CaptionNote);
        Assert.Equal(HfFitChoice.NoFit, HfMenu.ShownFit("qwen nofit", HfFitChoice.Fits));
        Assert.Equal(HfFitChoice.Fits, HfMenu.ShownFit("qwen", HfFitChoice.Fits));

        Assert.Equal(("qwen", 4, HfFitChoice.Any), HfMenu.CyclePress("qwen nofit", 10, HfFitChoice.Fits));
        Assert.Equal(("qwen", 2, HfFitChoice.NoFit), HfMenu.CyclePress("qwen", 2, HfFitChoice.Fits));

        Assert.Equal(HfFitChoice.Fits, HfMenu.OpeningChoice(HfFitChoice.Fits, hasMarks: true));
        Assert.Equal(HfFitChoice.Fits, HfMenu.OpeningChoice(null, hasMarks: true));
        Assert.Equal(HfFitChoice.NoFit, HfMenu.OpeningChoice(HfFitChoice.NoFit, hasMarks: true));
        Assert.Equal(HfFitChoice.Any, HfMenu.OpeningChoice(HfFitChoice.Fits, hasMarks: false));   // no marks: any, whatever was typed
    }

    /// <summary>Tab at the length cap: no space, or nothing at all, never a cut word (2026-12-07, review #75).</summary>
    [Fact]
    public void Completed_AtTheCap_DropsTheSpace_ThenGivesUp()
    {
        int cap = HfMenu.FilterMaxLength;
        Assert.Equal("ab word ", HfMenu.Completed("ab ", "word"));
        string near = new string('q', cap - 5) + " ";
        Assert.Equal(near + "word", HfMenu.Completed(near, "word"));   // cap − 4 + 4: no room for the space
        Assert.Null(HfMenu.Completed(near, "words"));
    }

    [Fact]
    public void Catalog_KeepsTheCatalogsRows()
    {
        var model = EmbeddedModelCatalog.Models[0];
        var fit = HfTestData.Fit(local: new HfLocal([model], _ => false));
        var ours = HfTestData.Repo(model.Repository);
        var (page, shown) = HfMenu.ListPage(View(text: "catalog", loaded: [ours, Loaded[0]], fit: fit));
        Assert.Equal([ours], shown);
        Assert.Contains("📦 catalog", page.Caption);
    }

    [Fact]
    public void ARow_NoLicenseMark_AGatedOneKeepsItsLock_AndTheCutOrderOnANarrowWindow()
    {
        var fit = HfTestData.Fit();
        var columns = HfColumns.Of(Loaded, fit);
        string wide = HfMenu.RowMarkup(Loaded[1], fit, 160, columns);
        Assert.DoesNotContain("⚖️", wide);   // ⚖️ went 2026-12-06
        Assert.Contains(HfText.GatedGlyph, HfMenu.RowMarkup(Loaded[1] with { Gated = true }, fit, 160, columns));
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
        // The parameters' right edge, the id cut or not (the id holds "35B" too: the part is the last one followed by its gap).
        static int ParamsEnd(string row, HfRepo repo)
        {
            string part = HfReport.SizeParts(repo).Params + "  ";
            return TextCells.Width(row[..(row.LastIndexOf(part, StringComparison.Ordinal) + part.Length - 2)]);
        }

        Assert.All(rows.Zip(repos), pair => Assert.Equal(ParamsEnd(rows[0], repos[0]), ParamsEnd(pair.First, pair.Second)));
        Assert.All(rows, row => Assert.Equal(TextCells.Width(rows[0]), TextCells.Width(row)));
        Assert.True(columns.Params >= HfColumns.ParamsFloor && columns.Active >= HfColumns.ActiveFloor && columns.Context >= HfColumns.ContextFloor);
        Assert.True(columns.BestQuant >= HfColumns.BestQuantFloor && columns.BestSize >= HfColumns.BestSizeFloor);
    }

    [Fact]
    public void TheSizes_ThreeRightAlignedParts_TheBestFit_QuantLeftSizeRight()
    {
        // 2026-12-06 (the user's asks): parameters, active and context each straight down on their right edges; the GB figures likewise.
        var fit = HfTestData.Fit();
        var repos = new List<HfRepo>
        {
            HfTestData.Repo("a/moe-GGUF", parameters: 56_000_000_000, active: 3_000_000_000, context: 1_048_576, files: [HfTestData.File("x-Q4_K_M.gguf", 24)]),
            HfTestData.Repo("a/dense-GGUF", parameters: 7_500_000_000, context: 131_072, files: [HfTestData.File("x-Q4_K_M.gguf", 5.4)]),
            HfTestData.Repo("a/huge-GGUF", parameters: 1_049_000_000_000, active: 52_000_000_000, context: 1_048_576, files: [HfTestData.File("x-UD-IQ1_S.gguf", 116)]),
            HfTestData.Repo("a/none-GGUF", files: []),
        };
        var columns = HfColumns.Of(repos, fit);
        Assert.Equal((5, 4, 4), (columns.Params, columns.Active, columns.Context));
        var rows = repos.Select(r => Plain(HfMenu.RowMarkup(r, fit, 160, columns))).ToList();
        int EndOf(string row, string part) => TextCells.Width(row[..(row.IndexOf(part, StringComparison.Ordinal) + part.Length)]);
        Assert.Equal(EndOf(rows[0], "56B"), EndOf(rows[1], "7.5B"));
        Assert.Equal(EndOf(rows[0], "56B"), EndOf(rows[2], "1049B"));
        Assert.Equal(EndOf(rows[0], "A3B"), EndOf(rows[2], "A52B"));
        Assert.Equal(EndOf(rows[0], "1M"), EndOf(rows[1], "128k"));
        Assert.Equal(EndOf(rows[0], "24 GB"), EndOf(rows[1], "5.4 GB"));
        Assert.Equal(EndOf(rows[0], "24 GB"), EndOf(rows[2], "116 GB"));
        Assert.Equal(TextCells.Width(rows[0][..rows[0].IndexOf("Q4_K_M", StringComparison.Ordinal)]), TextCells.Width(rows[2][..rows[2].IndexOf("UD-IQ1_S", StringComparison.Ordinal)]));
        Assert.All(rows, row => Assert.Equal(TextCells.Width(rows[0]), TextCells.Width(row)));   // nothing known: blanks of the same width
        Assert.Equal("56B · A3B · 1M", HfReport.Sizes(repos[0]));                                // the text lines keep the dots
        Assert.Equal("7.5B · 128k", HfReport.Sizes(repos[1]));
        Assert.Equal(("", ""), HfReport.BestParts(null));

        // A short list keeps the floors; no MoE row in view keeps the active place.
        var dense = HfColumns.Of([repos[1]], fit);
        Assert.Equal((HfColumns.ParamsFloor, HfColumns.ActiveFloor, HfColumns.BestQuantFloor, HfColumns.BestSizeFloor), (dense.Params, dense.Active, dense.BestQuant, dense.BestSize));
        var noMarks = HfColumns.Of([repos[1]], HfTestData.NoService());
        Assert.Equal(HfColumns.BestQuantFloor, noMarks.BestQuant);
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
        Assert.Equal("Enter = copy · a = ask", HfText.FileStopKeys);
        Assert.Equal("⧉  copy", HfText.CopyButton);
    }

    [Fact]
    public void TheFilesTab_AWontFitRow_ReadsADash_ThoughItsRoomHoldsSome()
    {
        // 2026-12-06, the user's report: IQ3_S marked 🚫 read "~1k ctx". The column follows the mark.
        var shape = new HfKvShape(4096, 0);
        var fit = HfTestData.Fit();
        long bytes = fit.Usable!.Value - EmbeddedFit.ComputeBytes(LlamaBackend.Cuda) - (100L << 20);
        var repo = HfTestData.Repo("a/b-GGUF", files: [new HfFile("b-Q8_0.gguf", bytes), new HfFile("b-Q2_K.gguf", bytes / 3)]);
        var quants = fit.Quants(repo);
        var columns = HfMenu.QuantColumnsOf(repo, quants, fit, shape, 262_144);
        string big = Plain(HfMenu.QuantRow(repo, quants.Single(q => q.Quant.Label == "Q8_0"), fit, shape, 262_144, columns));
        string small = Plain(HfMenu.QuantRow(repo, quants.Single(q => q.Quant.Label == "Q2_K"), fit, shape, 262_144, columns));
        Assert.Contains(" — ", big);
        Assert.DoesNotContain(" ctx", big);
        Assert.Contains(" ctx", small);
    }

    /// <summary>A ✅ quant whose real KV shape holds no context reads 🚫 and a dash, never ✅ beside — (2026-12-07, review #23).</summary>
    [Fact]
    public void TheFilesTab_AFitTheShapeContradicts_ReadsWontFit_AndADash()
    {
        var heavy = HfKv.FromHeader(HfTestData.HeavyKv().Header()).Shape!;
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("a/b-GGUF", files: [new HfFile("b-Q2_K.gguf", 2_000_000_000)]);
        var quants = fit.Quants(repo);
        Assert.Equal(FitMark.Fits, quants[0].Mark);
        var columns = HfMenu.QuantColumnsOf(repo, quants, fit, heavy, 262_144);
        string row = Plain(HfMenu.QuantRow(repo, quants[0], fit, heavy, 262_144, columns));
        Assert.Contains(EmbeddedLlmText.FitGlyph(FitMark.WontFit), row);
        Assert.DoesNotContain(EmbeddedLlmText.FitGlyph(FitMark.Fits), row);
        Assert.Contains(" — ", row);
    }

    [Fact]
    public void TheFilesTab_ATieredQuant_ReadsItsTier_AndTheColumnWidens()
    {
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("e/X-GGUF", files: HfQuantsTests.NvfpFiles());
        var quants = fit.Quants(repo);
        var columns = HfMenu.QuantColumnsOf(repo, quants, fit, null, null);
        Assert.Equal(TextCells.Width("NVFP4 COMPACT-LOW"), columns.Label);
        string heading = HfMenu.HeadingRow(columns, null);
        int fileAt = TextCells.Width(heading[..heading.IndexOf("File", StringComparison.Ordinal)]);
        foreach (var q in quants)
        {
            string row = Plain(HfMenu.QuantRow(repo, q, fit, null, null, columns));
            Assert.Contains(q.Quant.Title, row);
            Assert.Equal(fileAt, TextCells.Width(row[..row.IndexOf(q.Quant.Shown, StringComparison.Ordinal)]));
        }

        Assert.Contains("NVFP4 VERY-LOW ", Plain(HfMenu.QuantRow(repo, quants[0], fit, null, null, columns)));
    }

    [Fact]
    public void TheFilesTab_SideRows_LeadWithTheListsGlyphs_TheNamesUnderTheLabels_TheDrafterSaysWhenCounted()
    {
        // 2026-12-06, the user's asks: 👁️ a projector, ⚡ a drafter in the fit mark's place; the drafter's note as the projector's.
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("a/b-GGUF", files: [new HfFile("b-Q4_K_M.gguf", 5_000_000_000)]);
        var q = fit.Quants(repo)[0];
        var columns = new HfQuantColumns(10, 0, false);
        string quant = HfMenu.QuantRow(repo, q, fit, null, null, columns);
        string vision = HfMenu.SideRow(columns, EmbeddedLlmText.VisionGlyph, HfText.MmprojName, "902.8 MB", HfText.ProjectorCounted, "mmproj-BF16.gguf");
        string drafter = HfMenu.SideRow(columns, EmbeddedLlmText.DrafterGlyph, HfText.DrafterName, "2.0 GB", "", "MTP/mtp.gguf");
        string other = HfMenu.SideRow(columns, "", HfText.OtherName, "90.0 GB", "10 files", "");
        Assert.StartsWith("  👁️ mmproj", vision);
        Assert.StartsWith("  ⚡ drafter", drafter);
        Assert.StartsWith("     other", other);
        int labelAt = TextCells.Width(Plain(quant)[..Plain(quant).IndexOf("Q4_K_M", StringComparison.Ordinal)]);
        Assert.Equal(labelAt, TextCells.Width(vision[..vision.IndexOf(HfText.MmprojName, StringComparison.Ordinal)]));
        Assert.Equal(labelAt, TextCells.Width(drafter[..drafter.IndexOf(HfText.DrafterName, StringComparison.Ordinal)]));
        Assert.Equal(labelAt, TextCells.Width(other[..other.IndexOf(HfText.OtherName, StringComparison.Ordinal)]));

        var on = HfTestData.Effective();
        on.EmbeddedDrafter = true;
        var off = HfTestData.Effective();
        off.EmbeddedDrafter = false;
        off.EmbeddedVision = false;
        Assert.Equal(HfText.DrafterCounted, HfMenu.DrafterNote(on));
        Assert.Equal("", HfMenu.DrafterNote(off));
        Assert.Equal("", HfMenu.ProjectorNote(off));
        Assert.Equal("counted: Embedded drafter is on", HfText.DrafterCounted);
        Assert.Equal("counted: Embedded vision is on", HfText.ProjectorCounted);
    }

    [Fact]
    public void TheFilesTab_TheMarksAreTwo_AndTheRunningRowSaysRunning()
    {
        // 2026-12-06, the user's ask: ✓ (one cell everywhere) for installed, no ●; the running row's vs-running cell reads "running".
        var model = EmbeddedModelCatalog.Models[0];
        var local = new HfLocal([model], m => m.Id == model.Id, model, null, null, null);
        var fit = HfTestData.Fit(local: local);
        var repo = HfTestData.Repo(model.Repository, files: [new HfFile(model.Model.Name, model.Model.Bytes), new HfFile("other-Q2_K.gguf", 1_000_000_000)]);
        var quants = fit.Quants(repo);
        var columns = HfMenu.QuantColumnsOf(repo, quants, fit, null, null);
        Assert.True(columns.Running);
        Assert.Equal(4, HfQuantColumns.MarksCells);
        Assert.Equal("✓", HfText.InstalledGlyph);
        var ours = quants.Single(q => q.Quant.Paths[0] == model.Model.Name);
        string row = Plain(HfMenu.QuantRow(repo, ours, fit, null, null, columns));
        Assert.Contains(HfText.CatalogGlyph + " " + HfText.InstalledGlyph, row);
        Assert.Contains(HfText.RunningCell, row);
        Assert.DoesNotContain("●", row);
        string other = Plain(HfMenu.QuantRow(repo, quants.Single(q => q.Quant.Label == "Q2_K"), fit, null, null, columns));
        Assert.Contains("−", other);
        Assert.DoesNotContain(HfText.RunningCell, other);
        Assert.DoesNotContain("●", HfReport.Here(repo, local));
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

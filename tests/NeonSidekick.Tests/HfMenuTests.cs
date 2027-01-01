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
        HfFit? fit = null, HfOffer? offer = null, string? ghost = null, int? caret = null, int width = 160) =>
        new(text, loaded, failure, pending, fit ?? HfTestData.Fit(), offer, ghost, width, caret);

    [Fact]
    public void TheStrip_OneTab_NoSorts_AltOTheSortButton_TheLinkSortedBy()
    {
        // 2026-12-06 (the user's asks): GGUF chat models only, the tab's title left off the strip; the sort on Alt+O (F6 until 2026-12-13) and the "sorted by …" link.
        var (page, _) = HfMenu.ListPage(View(text: "sort:new", loaded: Loaded));   // the sort is the search's since 2026-12-30
        var tab = Assert.Single(page.Tabs!);
        Assert.Null(tab.SubTabs);
        // downloads first since 2026-12-07; repo and model last since 2026-12-08 (P8 Items #4 and #5)
        Assert.Equal(["downloads", "trending", "likes", "new", "updated", "repo", "model"], HfText.Sorts.Select(s => s.Title));
        var sort = page.Buttons![HfMenu.SortIndex];
        Assert.True(sort.Hidden);
        Assert.Equal('o', sort.Key);
        Assert.Null(sort.NamedKey);
        Assert.Equal(("sorted by new", HfMenu.SortIndex), page.CaptionLink);
        Assert.Equal(("sorted by downloads", HfMenu.SortIndex), HfMenu.ListPage(View(loaded: Loaded)).Page.CaptionLink);
        Assert.True(page.CaptionClear);   // the search row's ✕ (2026-12-10, the user's ask)
        Assert.Equal(HfMenu.SortIndex + 1, HfMenu.LegendIndex);
        Assert.True(page.CaptionBlanksRuled);
        Assert.True(page.TabButtons && page.HideLoneTab);
        Assert.Equal(HfMenu.FilterMaxLength, page.FilterMaxLength);
        Assert.Equal('r', page.Buttons![HfMenu.RefreshIndex].Key);   // Alt+R since 2026-12-13 (F5 until then, no alias)
        Assert.DoesNotContain(page.Buttons, b => b.NamedKey is not null);
        Assert.Single(MenuPane.TopRows(page, 160));
        Assert.DoesNotContain(HfText.ListTab, MenuPane.TopMarkup(page));
        Assert.Contains(HfText.RefreshButton, MenuPane.TopMarkup(page));
        Assert.Empty(MenuPane.SubStripRows(page, 160));
    }

    [Fact]
    public void TheCaption_SearchAndCounts_TheFiltersAsTheNote()
    {
        var (page, shown) = HfMenu.ListPage(View(text: "qwen", loaded: Loaded));
        Assert.Single(shown);
        Assert.Equal("\n" + HfText.SearchRow("qwen") + "\n\n" + HfText.Counts(1, 2, false, "downloads"), page.Caption);
        // 2026-12-07 (the user's asks): no fit cycle and no fit legend under the list; at 160 columns the two legends are one row, split by │.
        Assert.Equal(HfText.HereLegend() + " │ " + HfText.ListLegendTail(NoneLit), page.CaptionNote);
        var row = Assert.Single(page.CaptionButtons!);
        Assert.Equal(["📦 catalog", "✓ installed", .. HfText.CapabilityLegendItems(NoneLit).Select(i => i.Title)], row!.Select(b => b.Title));
        Assert.Equal([false, false, true, false, false, false, false], row!.Select(b => b.GroupStart));   // the capabilities start their group
        Assert.Equal("📦 catalog · ✓ installed", HfText.HereLegend());
        Assert.Equal("⚡ drafter · 👁️ vision · 🛠️ tools · 🌗 all · 🔒 gated", HfText.ListLegendTail(NoneLit));
        Assert.Equal(" 📦 catalog · ✓ installed │ ⚡ drafter · 👁️ vision · 🛠️ tools · 🌗 all · 🔒 gated ", MenuPane.ButtonRowText(row!));
        Assert.True(page.CaptionKeepLines && page.CaptionGrows);
        Assert.Equal("qwen", page.Filter);
        Assert.Equal("14 of 100 · sorted by likes", HfText.Counts(14, 100, true, "likes"));
    }

    private static readonly IReadOnlySet<string> NoneLit = new HashSet<string>();

    private static IReadOnlySet<string> LitBy(string text) => HfSearch.Lit(HfSearch.Parse(text));

    /// <summary>The three-step button (2026-12-30, the user's glyphs): its title and light by the search's word, its word and place the same.</summary>
    [Theory]
    [InlineData("qwen", "🌗 all", false)]
    [InlineData("uncensored", "⛓️‍💥 uncensored", true)]
    [InlineData("qwen -uncensored", "⛓️ aligned", true)]
    [InlineData("aligned", "⛓️ aligned", true)]
    public void TheUncensoredButton_WearsTheWordInForce(string text, string title, bool lit)
    {
        var (page, _) = HfMenu.ListPage(View(text: text, loaded: Loaded));
        var row = Assert.Single(page.CaptionButtons!)!;
        int at = HfMenu.LegendWords(HfTestData.Fit()).ToList().IndexOf(HfText.UncensoredWord);
        Assert.Equal((title, lit), (row[at].Title, row[at].On));
        Assert.Contains(title, page.CaptionNote);
    }

    /// <summary>One row or two goes by the button's widest title, so a press never makes the legend jump (2026-12-30).</summary>
    [Fact]
    public void TheUncensoredButton_NeverMovesTheLegendBetweenOneRowAndTwo()
    {
        foreach (int width in Enumerable.Range(70, 40))
        {
            var rows = new[] { "", "uncensored", "aligned" }.Select(t => HfMenu.ListPage(View(text: t, loaded: Loaded, width: width)).Page.CaptionButtons!.Count).Distinct();
            Assert.Single(rows);
        }
    }

    /// <summary>On a window too narrow for the one row, the two legends take two rows, the words in the same order (2026-12-07).</summary>
    [Fact]
    public void TheLegend_TwoRows_WhenTheOneRowWontFit()
    {
        var (page, _) = HfMenu.ListPage(View(text: "qwen", loaded: Loaded, width: 80));
        Assert.Equal(HfText.HereLegend() + "\n" + HfText.ListLegendTail(NoneLit), page.CaptionNote);
        Assert.Equal(2, page.CaptionButtons!.Count);
        Assert.Equal(["📦 catalog", "✓ installed"], page.CaptionButtons[0]!.Select(b => b.Title));
        Assert.Equal(HfText.CapabilityLegendItems(NoneLit).Select(i => i.Title), page.CaptionButtons[1]!.Select(b => b.Title));
        Assert.All(page.CaptionButtons.SelectMany(r => r!), b => Assert.False(b.GroupStart));
    }

    /// <summary>A click on 🔒 gated is the same legend word in either layout; the │ itself is no button (2026-12-07).</summary>
    [Fact]
    public void AClickOnGated_IsTheSameWord_OneRowOrTwo_AndTheBarIsNoButton()
    {
        var words = HfMenu.LegendWords(HfTestData.Fit());
        int gated = words.ToList().IndexOf("gated");
        foreach (var (width, text) in new[] { (160, ""), (80, ""), (160, "aligned"), (80, "uncensored") })   // under each title of the button before it (2026-12-30)
        {
            var (page, _) = HfMenu.ListPage(View(text: text, loaded: Loaded, width: width));
            var rows = MenuPane.CaptionLayout(page, width, 20).Where(r => r.Buttons is not null).ToList();
            var last = rows[^1];
            var titles = last.Buttons!.Select(b => b.Title).ToList();
            int x = last.Text.IndexOf("🔒 gated", StringComparison.Ordinal);
            Assert.True(x >= 0);
            int? press = InfoPane.ButtonRowAt(titles, TextCells.Width(last.Text[..x]));
            Assert.Equal(gated, last.FirstButton + press);
        }

        var (one, _) = HfMenu.ListPage(View(loaded: Loaded));
        var joined = MenuPane.CaptionLayout(one, 160, 20).Single(r => r.Buttons is not null);
        var joinedTitles = joined.Buttons!.Select(b => b.Title).ToList();
        int bar = TextCells.Width(joined.Text[..joined.Text.IndexOf('│')]);
        Assert.Null(InfoPane.ButtonRowAt(joinedTitles, bar));
        Assert.Equal(1, InfoPane.ButtonRowAt(joinedTitles, bar - 2));   // ✓ installed, left of the bar
        Assert.Equal(2, InfoPane.ButtonRowAt(joinedTitles, bar + 2));   // ⚡ drafter, right of it
    }

    /// <summary>The │ drawn where a group starts, dim as the ·, and the markup's text the row's text (2026-12-07).</summary>
    [Fact]
    public void AGroupBreak_DrawsTheBar_AndTheMarkupReadsAsTheRowText()
    {
        IReadOnlyList<MenuButton> buttons = [new("a", null), new("b", null) { GroupStart = true }, new("c", null)];
        Assert.Equal(" a │ b · c ", MenuPane.ButtonRowText(buttons));
        string markup = InfoPane.ButtonRowMarkup(["a", "b", "c"], new HashSet<int>(), new HashSet<int> { 1 });
        Assert.Equal(MenuPane.ButtonRowText(buttons), Spectre.Console.Markup.Remove(markup));
        Assert.Equal(" a · b · c ", Spectre.Console.Markup.Remove(InfoPane.ButtonRowMarkup(["a", "b", "c"], new HashSet<int>())));
    }

    [Fact]
    public void TheFitLegend_NoTortoiseUnderVramOnly_TheFilesRow_AndTheTools()
    {
        // 2026-12-07 (the user's ask, as /server since 2026-12-06): no 🐢 where none can show, in every /hf place the legend is (the list has none
        // since later that day).
        var only = HfTestData.Fit(effective: HfTestData.Effective(d => d.EmbeddedVramOnly = true));
        var off = HfTestData.Fit(effective: HfTestData.Effective(d => d.EmbeddedVramOnly = false));
        Assert.Equal(EmbeddedLlmText.FitMarksLegendFor(partlyCpu: false), only.MarksLegend);
        foreach (var text in new[] { HfReport.LegendRow(only), HfReport.Legend(only) })
        {
            Assert.StartsWith(EmbeddedLlmText.FitMarksLegendFor(partlyCpu: false), text);
            Assert.DoesNotContain("🐢", text);
        }

        foreach (var text in new[] { HfReport.LegendRow(off), HfReport.Legend(off) })
        {
            Assert.Contains("🐢 partly on the CPU", text);
        }
    }

    [Fact]
    public void TheCaption_SixRowsAtThirtyRows_TheLegendCutFirst_ThenTheBlanks()
    {
        // 2026-12-06: the legend rows; one row at 160 columns since 2026-12-07 (the user's ask), no fit legend under the list.
        var (page, _) = HfMenu.ListPage(View(text: "qwen", loaded: Loaded));
        var rows = MenuPane.CaptionLayout(page, 120, MenuPane.CaptionRoom(30, 2, 1, 3, 50));
        Assert.Equal(6, rows.Count);
        Assert.True(rows[0].Dim && rows[0].Text.Length == 0);
        Assert.True(rows[1].Dim && rows[1].Buttons is { Count: 7 });
        Assert.Equal("", rows[2].Text);
        Assert.StartsWith("Search: qwen", rows[3].Text);
        Assert.Equal("", rows[4].Text);
        Assert.StartsWith("2 found", rows[5].Text);

        Assert.Equal(6, MenuPane.CaptionLines(page, 120, 5).Count);   // the note's blank, the legend, the caption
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
        var (page, _) = HfMenu.ListPage(View(text: "qwen vision catalog", loaded: Loaded));
        var row = Assert.Single(page.CaptionButtons!)!;
        Assert.True(row[0].On);     // 📦 catalog
        Assert.False(row[1].On);    // ✓ installed
        Assert.True(row[3].On);     // 👁️ vision
        Assert.Equal(["catalog", "installed", "drafter", "vision", "tools", "uncensored", "gated"], HfMenu.LegendWords(HfTestData.Fit()));
        var noMarks = new HfFit(HfTestData.Effective(), null, LlamaBackend.Cuda, service: true);
        Assert.Equal(["catalog", "installed", "drafter", "vision", "tools", "uncensored", "gated"], HfMenu.LegendWords(noMarks));
        Assert.Equal(["drafter", "vision", "tools", "uncensored", "gated"], HfMenu.LegendWords(HfTestData.NoService()));
        // 🔒 gated leaves with no access token, and its word with it, so no click lands on another button (2026-12-31, the user's pick).
        Assert.Equal(["catalog", "installed", "drafter", "vision", "tools", "uncensored"], HfMenu.LegendWords(HfTestData.Fit(), keySet: false));
        foreach (int width in new[] { 160, 80 })
        {
            var (bare, _) = HfMenu.ListPage(View(text: "gated", loaded: Loaded, width: width) with { KeySet = false });
            Assert.DoesNotContain(bare.CaptionButtons!.SelectMany(r => r!), b => b.Title.Contains(HfText.GatedGlyph, StringComparison.Ordinal));
            Assert.DoesNotContain(HfText.GatedGlyph, bare.CaptionNote);
            Assert.Contains("🔒 gated", bare.Caption);   // typed, it still filters and is read back
        }

        var (why, _) = HfMenu.ListPage(View(loaded: Loaded, fit: noMarks));
        Assert.Equal(["📦 catalog", "✓ installed", .. HfText.CapabilityLegendItems(NoneLit).Select(i => i.Title)], Assert.Single(why.CaptionButtons!)!.Select(b => b.Title));
        Assert.Equal("The search is at its 120 characters: take a word out first.", HfText.SearchFull(120));
    }

    [Fact]
    public void TheReadingLine_FollowsTheCounts_AndAnOfferTakesItsPlace()
    {
        var (read, _) = HfMenu.ListPage(View(text: "qwen fits Q4_K_M", loaded: Loaded));
        Assert.Contains(" · words qwen fits · quant Q4_K_M", read.Caption);   // fits a plain word since 2026-12-07
        var offer = HfComplete.For("qwen vi", Loaded)!;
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
        Assert.Equal("Enter = open · type = search · Alt + o sort · r refresh · Esc = close", HfText.HintIdle);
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
    [InlineData("Hugging Face didn't answer in time; Alt+R tries again.", false, HfText.TimedOut)]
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
        // Two sentences since 2026-12-30: repos came and none passed the words applied here, or none came at all.
        Assert.Equal([Theme.DimMarkup(HfText.NoneOfListed(2, "zzz"))], none.Rows);
        Assert.Equal("None of the 2 repos Hugging Face listed matches \"zzz\".", HfText.NoneOfListed(2, "zzz"));
        Assert.Equal("The one repo Hugging Face listed doesn't match \"zzz\".", HfText.EmptyAnswer(1, "zzz"));
        var (empty, _) = HfMenu.ListPage(View(text: "zzz", loaded: []));
        Assert.Equal([Theme.DimMarkup(HfText.NothingMatches("zzz"))], empty.Rows);
        Assert.Equal("Nothing on Hugging Face matches \"zzz\".", HfText.EmptyAnswer(0, "zzz"));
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
        Assert.Equal(HfText.ListLegendTail(NoneLit), page.CaptionNote);
        Assert.Single(page.CaptionButtons!);
        Assert.DoesNotContain("✅", page.Rows[0]);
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
        var columns = HfColumns.Of(Loaded);
        string wide = HfMenu.RowMarkup(Loaded[1], fit, 160, columns);
        Assert.DoesNotContain("⚖️", wide);   // ⚖️ went 2026-12-06
        Assert.Contains(HfText.GatedGlyph, HfMenu.RowMarkup(Loaded[1] with { Gated = true }, fit, 160, columns));
        Assert.Contains("♥", wide);
        // The widest window that drops ♥ (measured: the best fit's 24 cells went 2026-12-07, so no fixed width holds) still keeps ⬇ and the id.
        int width = Enumerable.Range(20, 141).Reverse().First(w => !HfMenu.RowMarkup(Loaded[1], fit, w, columns).Contains('♥'));
        Assert.True(width < 160);
        string narrow = HfMenu.RowMarkup(Loaded[1], fit, width, columns);
        Assert.Contains("⬇", narrow);
        Assert.Contains("bartowski  gemma", narrow);   // the owner in its own column (2026-12-11)
    }

    /// <summary>A row has no quant, size or fit mark since 2026-12-07 (the user's call): the id, the sizes, the capabilities, the marks, ⬇ and ♥.</summary>
    [Fact]
    public void ARow_HasNoQuantSizeOrFitMark()
    {
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("a/b-GGUF", parameters: 8_000_000_000, files: [new HfFile("b-Q4_K_M.gguf", 5_000_000_000)]);
        string row = Plain(HfMenu.RowMarkup(repo, fit, 160, HfColumns.Of([repo])));
        Assert.DoesNotContain("Q4_K_M", row);
        Assert.DoesNotContain("GB", row);
        Assert.DoesNotContain("✅", row);
        Assert.DoesNotContain("🚫", row);
        Assert.Contains("8B", row);
        Assert.Contains("⬇", row);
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
        var columns = HfColumns.Of(repos);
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
    }

    [Fact]
    public void TheSizes_ThreeRightAlignedParts()
    {
        // 2026-12-06 (the user's asks): parameters, active and context each straight down on their right edges.
        var fit = HfTestData.Fit();
        var repos = new List<HfRepo>
        {
            HfTestData.Repo("a/moe-GGUF", parameters: 56_000_000_000, active: 3_000_000_000, context: 1_048_576, files: [HfTestData.File("x-Q4_K_M.gguf", 24)]),
            HfTestData.Repo("a/dense-GGUF", parameters: 7_500_000_000, context: 131_072, files: [HfTestData.File("x-Q4_K_M.gguf", 5.4)]),
            HfTestData.Repo("a/huge-GGUF", parameters: 1_049_000_000_000, active: 52_000_000_000, context: 1_048_576, files: [HfTestData.File("x-UD-IQ1_S.gguf", 116)]),
            HfTestData.Repo("a/none-GGUF", files: []),
        };
        var columns = HfColumns.Of(repos);
        Assert.Equal((5, 4, 4), (columns.Params, columns.Active, columns.Context));
        var rows = repos.Select(r => Plain(HfMenu.RowMarkup(r, fit, 160, columns))).ToList();
        int EndOf(string row, string part) => TextCells.Width(row[..(row.IndexOf(part, StringComparison.Ordinal) + part.Length)]);
        Assert.Equal(EndOf(rows[0], "56B"), EndOf(rows[1], "7.5B"));
        Assert.Equal(EndOf(rows[0], "56B"), EndOf(rows[2], "1049B"));
        Assert.Equal(EndOf(rows[0], "A3B"), EndOf(rows[2], "A52B"));
        Assert.Equal(EndOf(rows[0], "1M"), EndOf(rows[1], "128k"));
        Assert.All(rows, row => Assert.Equal(TextCells.Width(rows[0]), TextCells.Width(row)));   // nothing known: blanks of the same width
        Assert.Equal("56B · A3B · 1M", HfReport.Sizes(repos[0]));                                // the text lines keep the dots
        Assert.Equal("7.5B · 128k", HfReport.Sizes(repos[1]));

        // A short list keeps the floors; no MoE row in view keeps the active place.
        var dense = HfColumns.Of([repos[1]]);
        Assert.Equal((HfColumns.ParamsFloor, HfColumns.ActiveFloor), (dense.Params, dense.Active));
    }

    /// <summary>The Files tab's legend starts in the quant rows' mark column, after the pointer's gutter, every wrapped row too (2026-12-07, the user's ask).</summary>
    [Fact]
    public void TheFilesTab_Legend_LinesUpWithTheRowsMarks_AndEveryWrappedRowIsIndented()
    {
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("a/b-GGUF", files: [new HfFile("b-Q4_K_M.gguf", 5_000_000_000)]);
        var quant = fit.Quants(repo)[0];
        Assert.NotNull(quant.Mark);
        string row = Plain(HfMenu.QuantRow(repo, quant, fit, null, null, new HfQuantColumns(10, 0)));
        var legend = HfMenu.LegendLines(fit, 200);
        string first = Assert.Single(legend);
        Assert.Equal(HfQuantColumns.Gutter, TextCells.Width(row[..row.IndexOf(EmbeddedLlm.EmbeddedLlmText.FitGlyph(quant.Mark!.Value), StringComparison.Ordinal)]));
        Assert.Equal(new string(' ', HfQuantColumns.Gutter) + HfReport.LegendRow(fit), first);
        Assert.Equal(HfQuantColumns.Gutter + 3, HfQuantColumns.Lead);

        var narrow = HfMenu.LegendLines(fit, 30);
        Assert.True(narrow.Count > 1);
        Assert.All(narrow, line =>
        {
            Assert.StartsWith(new string(' ', HfQuantColumns.Gutter), line);
            Assert.NotEqual(' ', line[HfQuantColumns.Gutter]);
            Assert.True(TextCells.Width(line) <= 30);
        });
    }

    [Fact]
    public void TheFilesTab_QuantRows_LineUpWithTheHeading_InEveryShape()
    {
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("a/b-GGUF", files: [new HfFile("b-Q4_K_M.gguf", 5_000_000_000), new HfFile("b-UD-IQ1_S.gguf", 2_000_000_000)]);
        var quants = fit.Quants(repo);
        {
            var columns = new HfQuantColumns(10, 0);
            string heading = HfMenu.HeadingRow(columns, null);
            int fileAt = TextCells.Width(heading[..heading.IndexOf("File", StringComparison.Ordinal)]);
            foreach (var q in quants)
            {
                string row = Plain(HfMenu.QuantRow(repo, q, fit, null, null, columns));
                int at = row.IndexOf(q.Quant.Shown, StringComparison.Ordinal);
                Assert.Equal(fileAt, TextCells.Width(row[..at]));
                Assert.StartsWith("  ", row);   // the pointer's room, never a ▸
            }

            Assert.DoesNotContain("vs running", heading, StringComparison.Ordinal);   // the column went on 2026-12-09 (Item #9)
        }

        string named = HfMenu.QuantRow(repo, quants[0], fit, null, null, new HfQuantColumns(10, 0), named: true);
        Assert.Contains(Theme.AccentMarkup(TextCells.Cell(quants[0].Quant.Label, 10)), named);
        Assert.DoesNotContain(HfText.DynamicNote, Plain(HfMenu.QuantRow(repo, quants[1], fit, null, null, new HfQuantColumns(10, 0))));
        Assert.Equal(["Quant", "Size", "Context (8-bit)", "", "File"], HfText.QuantHeading("Context (8-bit)"));
        Assert.Equal("4 files", HfText.FileCount(4));
        Assert.Equal("1 file", HfText.FileCount(1));
        Assert.Equal("Enter = open · Alt + i install · a ask · k KV · b budget · o open", HfText.FileStopKeys);   // no VRAM only since 2026-12-10
        Assert.Equal("⧉  copy", HfText.CopyButton);
    }

    /// <summary>The repo header's catalog note says "📦 catalog" (2026-12-11, the user's ask), the quant line's <see cref="HfText.HereNote"/> unchanged.</summary>
    [Fact]
    public void TheHeadersCatalogNote_SaysCatalog()
    {
        Assert.Equal("📦 catalog (2 quants) · ✓ installed", HfText.InCatalog(2, true));
        Assert.Equal("📦 catalog", HfText.InCatalog(1, false));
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
        // No ctx under the Context heading since 2026-12-08 (P8 Item #8, the user's ask): the ~ and the precision word stay.
        Assert.Matches(@" ~\d+k \d+-bit", small);
        Assert.DoesNotContain(" ctx", small);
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
        var columns = new HfQuantColumns(10, 0);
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
    public void TheFilesTab_TheMarksAreTwo_AndTheRunningRowIsMarked()
    {
        // 2026-12-06, the user's ask: ✓ (one cell everywhere) for installed, no ●. Since 2026-12-09 (Item #9) no vs-running column: the running
        // quant's label wears the in-use mark, and no other row has a size difference.
        var model = EmbeddedModelCatalog.Models[0];
        var local = new HfLocal([model], m => m.Id == model.Id, model, null, null, null);
        var fit = HfTestData.Fit(local: local);
        var repo = HfTestData.Repo(model.Repository, files: [new HfFile(model.Model.Name, model.Model.Bytes), new HfFile("other-Q2_K.gguf", 1_000_000_000)]);
        var quants = fit.Quants(repo);
        var columns = HfMenu.QuantColumnsOf(repo, quants, fit, null, null);
        Assert.Equal(4, HfQuantColumns.MarksCells);
        Assert.Equal("✓", HfText.InstalledGlyph);
        var ours = quants.Single(q => q.Quant.Paths[0] == model.Model.Name);
        string markup = HfMenu.QuantRow(repo, ours, fit, null, null, columns);
        string row = Plain(markup);
        Assert.Contains(HfText.CatalogGlyph + " " + HfText.InstalledGlyph, row);
        Assert.Contains(Theme.MarkedMarkup(TextCells.Cell(ours.Quant.Title, columns.Label)), markup);
        Assert.DoesNotContain(HfText.RunningCell, row);
        Assert.DoesNotContain("●", row);
        string otherMarkup = HfMenu.QuantRow(repo, quants.Single(q => q.Quant.Label == "Q2_K"), fit, null, null, columns);
        string other = Plain(otherMarkup);
        Assert.DoesNotContain("−", other);
        Assert.DoesNotContain("+", other);
        Assert.DoesNotContain("bold", otherMarkup);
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

    /// <summary>
    /// 📦 ✓ sit right after the sizes, before ⚡ (2026-12-08, P8 Item #3, the user's ask: the legend leads with them), 🔒 after ⛓️‍💥, then ⬇ and
    /// ♥; a narrow window drops the capabilities but keeps 📦 ✓, and 📦 lines up down the list.
    /// </summary>
    [Fact]
    public void ARow_HereMarksBeforeTheCapabilities_TheLockAfter_AndANarrowRowKeepsThem()
    {
        var model = EmbeddedModelCatalog.Models[0];
        var fit = HfTestData.Fit(local: new HfLocal([model], _ => true));
        var ours = HfTestData.Repo(model.Repository, parameters: 8_000_000_000, context: 40960, gated: true,
            files: [new HfFile("x-Q4_K_M.gguf", 5_000_000_000), new HfFile("mmproj-F16.gguf", 900_000_000)],
            tags: ["uncensored"]);
        var other = HfTestData.Repo("a/other-GGUF", parameters: 8_000_000_000);
        var columns = HfColumns.Of([ours, other]);
        string row = Plain(HfMenu.RowMarkup(ours, fit, 200, columns));
        int box = row.IndexOf(HfText.CatalogGlyph, StringComparison.Ordinal);
        int check = row.IndexOf(HfText.InstalledGlyph, StringComparison.Ordinal);
        int eye = row.IndexOf(EmbeddedLlmText.VisionGlyph, StringComparison.Ordinal);
        int broken = row.IndexOf(EmbeddedLlmText.UncensoredGlyph, StringComparison.Ordinal);
        int lockAt = row.IndexOf(HfText.GatedGlyph, StringComparison.Ordinal);
        int down = row.IndexOf('⬇');
        Assert.True(box > 0 && box < check && check < eye && eye < broken && broken < lockAt && lockAt < down, row);
        Assert.Contains("40k  " + HfText.CatalogGlyph, row);   // two cells after the sizes

        // 📦 at the same cell on a row without one: the columns hold their width.
        string plain = Plain(HfMenu.RowMarkup(other, fit, 200, columns));
        Assert.Equal(TextCells.Width(row), TextCells.Width(plain));

        // The widest window that drops the capabilities keeps 📦 ✓ and the lock.
        int width = Enumerable.Range(40, 160).Reverse().First(w => !Plain(HfMenu.RowMarkup(ours, fit, w, columns)).Contains(EmbeddedLlmText.VisionGlyph, StringComparison.Ordinal));
        string narrow = Plain(HfMenu.RowMarkup(ours, fit, width, columns));
        Assert.Contains(HfText.CatalogGlyph, narrow);
        Assert.Contains(HfText.InstalledGlyph, narrow);
        Assert.Contains(HfText.GatedGlyph, narrow);
    }

    // ── The owner column (2026-12-11, the user's ask: careful with the dynamic widths) ──

    private static readonly IReadOnlyList<HfRepo> Owners =
    [
        HfTestData.Repo("unsloth/Qwen4-35B-A3B-GGUF", parameters: 35_000_000_000),
        HfTestData.Repo("OpenUncensored/Qwen4-35B-A3B-Uncensored-GGUF", parameters: 35_000_000_000),
        HfTestData.Repo("0bservexx/Qwen3.8-27B-Heretic-Abliterated-Uncensored-GGUF", parameters: 27_000_000_000),
        HfTestData.Repo("noslash", parameters: 1_000_000_000),
    ];

    [Fact]
    public void TheOwner_IsItsOwnColumn_TheNameStartsOnOneCell_AndEveryRowIsAsWideAsTheWholeIdsWas()
    {
        var fit = HfTestData.Fit();
        var columns = HfColumns.Of(Owners);
        Assert.Equal("OpenUncensored".Length, columns.Owner);
        foreach (int width in new[] { 80, 120, 160, 200 })
        {
            var rows = Owners.Select(r => Plain(HfMenu.RowMarkup(r, fit, width, columns))).ToList();
            Assert.All(rows, row => Assert.Equal(TextCells.Width(rows[0]), TextCells.Width(row)));
            int nameAt = columns.Owner + 2;
            Assert.All(rows.Zip(Owners), pair => Assert.StartsWith(pair.Second.Name[..4], pair.First[nameAt..], StringComparison.Ordinal));
            // The row's cells are what the whole id's were: the gutterless id cell, its gap, and the same rest.
            var whole = columns with { Owner = HfColumns.OwnerFloor };
            Assert.Equal(TextCells.Width(rows[0]), TextCells.Width(Plain(HfMenu.RowMarkup(Owners[0], fit, width, whole))));
        }

        Assert.StartsWith(new string(' ', columns.Owner) + "  noslash", Plain(HfMenu.RowMarkup(Owners[3], fit, 160, columns)), StringComparison.Ordinal);
        string cut = Plain(HfMenu.RowMarkup(Owners[2], fit, 120, columns));
        Assert.Contains("…", cut[(columns.Owner + 2)..]);   // a long name is cut at its end
    }

    [Fact]
    public void TheOwnerColumn_IsHeldBetweenItsFloorAndCap_ALongOwnerCutToTheCap()
    {
        Assert.Equal(HfColumns.OwnerFloor, HfColumns.Of([HfTestData.Repo("a/b")]).Owner);
        var long20 = HfTestData.Repo(new string('o', 20) + "/model-GGUF");
        var columns = HfColumns.Of([long20]);
        Assert.Equal(HfColumns.OwnerCap, columns.Owner);
        string row = Plain(HfMenu.RowMarkup(long20, HfTestData.Fit(), 160, columns));
        Assert.Equal(new string('o', 15) + "…", row[..16]);
    }

    [Fact]
    public void AFilter_ThatHidesTheWidestOwner_LeavesTheOwnerColumnAsItWas()
    {
        var all = HfMenu.ListPage(View(loaded: Owners));
        var filtered = HfMenu.ListPage(View(text: "unsloth", loaded: Owners));
        Assert.Single(filtered.Shown);
        string row = Spectre.Console.Markup.Remove(filtered.Page.Tabs![0].Rows[0]);
        Assert.Equal("unsloth".PadRight("OpenUncensored".Length) + "  Qwen4", row[..("OpenUncensored".Length + 7)]);
        Assert.Equal(Spectre.Console.Markup.Remove(all.Page.Tabs![0].Rows[0]), row);
    }

    [Fact]
    public void Narrowing_DropsHeartThenDownloadsThenCapabilities_ThenCutsTheNameToEight_ThenTheOwnerToFour()
    {
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("OpenUncensored/Qwen4-35B-A3B-Uncensored-GGUF", parameters: 35_000_000_000);
        var columns = HfColumns.Of([repo]);
        int heartGone = Enumerable.Range(20, 181).Reverse().First(w => !HfMenu.RowMarkup(repo, fit, w, columns).Contains('♥'));
        string atHeart = Plain(HfMenu.RowMarkup(repo, fit, heartGone, columns));
        Assert.StartsWith("OpenUncensored  ", atHeart, StringComparison.Ordinal);   // the owner whole while the optional columns give way
        int ownerCut = Enumerable.Range(10, 191).Reverse().First(w => !Plain(HfMenu.RowMarkup(repo, fit, w, columns)).StartsWith("OpenUncensored", StringComparison.Ordinal));
        string first = Plain(HfMenu.RowMarkup(repo, fit, ownerCut, columns));
        string name = first[(first.IndexOf("  ", StringComparison.Ordinal) + 2)..];
        Assert.Equal(HfColumns.NameLeast, TextCells.Width(name[..name.IndexOf("  ", StringComparison.Ordinal)]));   // the name at its least first
        string narrowest = Plain(HfMenu.RowMarkup(repo, fit, 0, columns));
        Assert.StartsWith("Ope…  Qwen4-3…", narrowest, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBand_ShowsTrending_AfterUpdated_AndLeavesItOutWithNone()
    {
        var repo = HfTestData.Repo("AtomicChat/Qwen4-35B-A3B-Uncensored-GGUF");
        string with = HfReport.Footer(repo with { Trending = 1210.3 }, HfLocal.None);
        Assert.Contains("· updated 2026-11-25 · trending 1,210 · ", with);
        Assert.DoesNotContain("trending", HfReport.Footer(repo, HfLocal.None));
    }

    /// <summary>The band names a repo's drafter kinds (2026-12-12, the user's ask): <c>drafter: mtp, dflash</c>; none without a drafter.</summary>
    [Fact]
    public void TheBand_NamesTheDrafterKinds()
    {
        var both = HfTestData.Repo("a/X-27B-MTP-GGUF", [new HfFile("X-Q4_K_M.gguf", 5_000_000_000), new HfFile("dflash-X.gguf", 1_000_000_000)]);
        Assert.Contains(" · drafter: mtp, dflash", HfReport.Footer(both, HfLocal.None));
        Assert.DoesNotContain("drafter", HfReport.Footer(HfTestData.Repo("a/X-27B-GGUF"), HfLocal.None));
    }

    /// <summary>
    /// The band's second line leads with the file's count and the name's when the header runs well past it (2026-12-12, the user's ask), and
    /// says nothing of the parameters when they agree.
    /// </summary>
    [Fact]
    public void TheBand_SaysTheNamesSize_WhenTheFilesCountRunsPastIt()
    {
        var big = HfTestData.Repo("OpenUncensored/Qwen4-35B-A3B-Uncensored-GGUF", parameters: 55_518_065_792);
        string second = HfReport.Footer(big, HfLocal.None).Split('\n')[1];
        Assert.StartsWith("56B parameters (the name says 35B) · ", second, StringComparison.Ordinal);

        var matching = HfTestData.Repo("unsloth/Qwen4-35B-A3B-GGUF", parameters: 35_000_000_000);
        Assert.DoesNotContain("parameters", HfReport.Footer(matching, HfLocal.None));
    }
}

using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded model lists' filters (later on 2026-09-29, the user's ask): the 8GB / 16GB radio buttons (32GB until 2026-10-05), the
/// uncensored switch, what they keep, measured by the size a row shows (<c>Embedded filter type</c> chose until 2026-10-02).
/// </summary>
public class EmbeddedModelFilterTests
{
    private static readonly EmbeddedSampling Sampling = new(1.0, 0.95, 64);

    // A model of <weights> bytes with a 1 GB projector and, optionally, a drafter.
    private static EmbeddedModel Model(string display, long weights, long drafter = 0, bool mtpHead = false) =>
        new("m", display, "Q4", "r/r", "c", new EmbeddedFile("m.gguf", weights, "0"), new EmbeddedFile("mmproj.gguf", 1_000_000_000, "0"), Sampling,
            drafter > 0 ? new EmbeddedFile("mtp.gguf", drafter, "0") : null, mtpHead);

    [Fact]
    public void TheButtons_ArePinned_AndStartOnAligned()
    {
        // Uncensored last on X since later on 2026-09-30 (the user's ask); one size button on S and sort on O since later on 2026-10-13.
        // /server's since 2026-12-06 (the user's asks): 📏 and ⛓️‍💥, no drafter, uncensored only while one is listed.
        var buttons = EmbeddedModelFilter.None.Buttons();
        Assert.Equal(["📏 size: any", "⇅ sort (name)", "⛓️ aligned"], buttons.Select(b => b.Title));   // the step in force since 2026-12-31
        Assert.Equal(new char?[] { 's', 'o', 'x' }, buttons.Select(b => b.Key));
        Assert.Equal([false, false, true], buttons.Select(b => b.On));
        Assert.False(EmbeddedModelFilter.None.Active);
        Assert.Equal("Alt + s size · o sort · x uncensored", EmbeddedModelFilter.Keys);   // Alt since 2026-12-09 (Item #11)
        Assert.Equal("Alt + s size · o sort", EmbeddedModelFilter.KeysNoUncensored);
        // /server's (2026-12-09, Item #2): the settings row's keys first on /server itself, x only while an uncensored build is listed.
        // VRAM only off the row since 2026-12-10 (the user's asks); c catalog while the Manage catalog row is there.
        // The budget left /server on 2026-12-29 (the user's ask); the catalog keeps it.
        Assert.Equal("Alt + k KV · s size · o sort · x uncensored", EmbeddedModelFilter.ServerAltKeys(uncensored: true, settings: true));
        Assert.Equal("Alt + k KV · s size · o sort", EmbeddedModelFilter.ServerAltKeys(uncensored: false, settings: true));
        Assert.Equal("Alt + k KV · s size · o sort · c catalog", EmbeddedModelFilter.ServerAltKeys(uncensored: false, settings: true, catalog: true));
        Assert.StartsWith("Alt + k KV · b budget · ", EmbeddedModelFilter.CatalogKeys);
        Assert.Equal(EmbeddedModelFilter.Keys, EmbeddedModelFilter.ServerAltKeys(uncensored: true, settings: false));
        Assert.Equal(EmbeddedModelFilter.KeysNoUncensored, EmbeddedModelFilter.ServerAltKeys(uncensored: false, settings: false));
        Assert.Equal(2, TextCells.Width(EmbeddedModelFilter.SizeGlyph));
        Assert.Equal(["📏 size: any", "⇅ sort (name)"], EmbeddedModelFilter.None.Buttons(uncensored: false).Select(b => b.Title));
        Assert.Equal(new char?[] { 's', 'o' }, EmbeddedModelFilter.None.Buttons(uncensored: false).Select(b => b.Key));
        // The catalog hides it too since 2026-12-31, and its hint leaves the key out.
        Assert.Equal(["📏 size: any", "📦 show: all", "⇅ sort (name)", "⚡ drafter"], EmbeddedModelFilter.None.Buttons(withInstalled: true, uncensored: false).Select(b => b.Title));
        Assert.Equal(4, EmbeddedModelFilter.WidestButtons(withInstalled: true, uncensored: false).Count);
        Assert.Equal(EmbeddedModelFilter.CatalogKeysNoUncensored + " · x uncensored", EmbeddedModelFilter.CatalogKeys);
        Assert.DoesNotContain(buttons, b => b.Key == 'd');
        Assert.Equal("no model matches the filter", EmbeddedLlmText.NoFilterMatch);
    }

    [Fact]
    public void TheSize_IsOneButton_SteppingAnyEightSixteen_LitWhileItThins_AndUncensoredIsItsOwn()
    {
        // Later on 2026-10-13 (the user's call): one cycling button for the radio pair 8GB / 16GB.
        Assert.Equal([8, 16, null], new int?[] { null, 8, 16 }.Select(gb => EmbeddedModelFilter.NextSize(gb, false, canFit: false).MaxGb));
        Assert.Null(EmbeddedModelFilter.NextSize(32, false, canFit: false).MaxGb);   // a size not among them: any
        Assert.Equal(["size: any", "size: 8GB", "size: 16GB"], new int?[] { null, 8, 16 }.Select(gb => EmbeddedModelFilter.SizeTitle(gb)));

        var eight = EmbeddedModelFilter.None.Press(0, false);
        Assert.Equal(new EmbeddedModelFilter(8, false), eight);
        Assert.Equal([true, false, true], eight.Buttons().Select(b => b.On));
        Assert.Equal("📏 size: 8GB", eight.Buttons()[0].Title);
        Assert.Equal(new EmbeddedModelFilter(16, false), eight.Press(0, false));
        Assert.Equal(EmbeddedModelFilter.None, eight.Press(0, false).Press(0, false));   // round to any

        Assert.Equal(2, EmbeddedModelFilter.UncensoredIndex());
        Assert.Equal(4, EmbeddedModelFilter.UncensoredIndex(withInstalled: true));
        var all = eight.Press(2, false);   // aligned, all, uncensored, aligned (2026-12-31)
        Assert.Equal(new EmbeddedModelFilter(8, false) { AllBuilds = true }, all);
        Assert.Equal([true, false, false], all.Buttons().Select(b => b.On));
        var both = all.Press(2, false);
        Assert.Equal(new EmbeddedModelFilter(8, true), both);
        Assert.Equal([true, false, true], both.Buttons().Select(b => b.On));
        Assert.Equal(new EmbeddedModelFilter(16, true), both.Press(0, false));     // the size moves, uncensored stays
        Assert.Equal(new EmbeddedModelFilter(8, false), both.Press(2, false));
        Assert.Equal(both, both.Press(8, false));                                  // no such button
        Assert.True(both.Active);
    }

    /// <summary>
    /// The fit stop (2026-11-16, plan lucid-roaming-lantern #43): any → fits → 8 → 16 → any where a mark can be given, skipped where not;
    /// lit and active; keeps ✅ and ⚠️, drops ✗, 🐢 and a row with no mark.
    /// </summary>
    [Fact]
    public void TheSizeButton_StopsAtFits_WhereAMarkCanBeGiven()
    {
        Assert.Equal((null, true), EmbeddedModelFilter.NextSize(null, false, canFit: true));
        Assert.Equal((8, false), EmbeddedModelFilter.NextSize(null, true, canFit: true));
        Assert.Equal((8, false), EmbeddedModelFilter.NextSize(null, false, canFit: false));
        Assert.Equal((16, false), EmbeddedModelFilter.NextSize(8, false, canFit: true));
        Assert.Equal((null, false), EmbeddedModelFilter.NextSize(16, false, canFit: true));
        Assert.Equal("size: fits", EmbeddedModelFilter.SizeTitle(null, fits: true));

        var fits = EmbeddedModelFilter.None.Press(0, true);
        Assert.Equal(new EmbeddedModelFilter(null, false, Fits: true), fits);
        Assert.True(fits.Active);
        Assert.Equal(("📏 size: fits", true), (fits.Buttons()[0].Title, fits.Buttons()[0].On));
        Assert.Equal(new EmbeddedModelFilter(8, false), fits.Press(0, true));
        Assert.Equal(new EmbeddedModelFilter(8, false), EmbeddedModelFilter.None.Press(0, false));

        var marks = new Dictionary<string, FitMark?> { ["A"] = FitMark.Fits, ["B"] = FitMark.SmallContext, ["C"] = FitMark.WontFit, ["D"] = FitMark.PartlyCpu, ["E"] = null };
        Assert.Equal(["A", "B"], marks.Keys.Where(k => fits.Matches(Model(k, 1_000_000_000), fit: m => marks[m.Display])));
        Assert.All(marks.Keys, k => Assert.True(EmbeddedModelFilter.None.Matches(Model(k, 1_000_000_000), fit: m => marks[m.Display])));
        Assert.False(fits.Matches(Model("A", 1_000_000_000)));   // no marks given: nothing passes fits
    }

    /// <summary>
    /// The widest titles (2026-12-10, Items #7 and #10): one control row or two is decided on these, never the values shown. /server's fits a 120-column
    /// window (the list less one); the catalog's needs a wider one.
    /// </summary>
    [Fact]
    public void TheWidestButtons_DecideOneControlRowOrTwo()
    {
        static IEnumerable<int> Widths(IEnumerable<string> titles) => titles.Select(TextCells.Width);
        Assert.Equal(Widths(["📏 size: 16GB", "⇅ sort (name)", "⛓️‍💥 uncensored"]), Widths(EmbeddedModelFilter.WidestButtons().Select(b => b.Title)));
        Assert.Equal(Widths(["📏 size: 16GB", "⬇ show: uninstalled", "⇅ sort (name)", "⚡ drafter", "⛓️‍💥 uncensored"]), Widths(EmbeddedModelFilter.WidestButtons(withInstalled: true).Select(b => b.Title)));
        Assert.Equal("⬇ show: uninstalled", EmbeddedModelFilter.WidestButtons(withInstalled: true)[1].Title);
        Assert.Equal(EmbeddedModelFilter.None.Buttons().Count, EmbeddedModelFilter.WidestButtons().Count);
        Assert.Equal(EmbeddedModelFilter.None.Buttons(withInstalled: true).Count, EmbeddedModelFilter.WidestButtons(withInstalled: true).Count);

        Assert.True(NeonSidekick.App.SettingsMenu.ControlRowJoins(EmbeddedModelFilter.WidestButtons(), 119));
        // /server's, with no budget button (2026-12-29): one row in a narrower window than with it.
        Assert.True(NeonSidekick.App.SettingsMenu.ControlRowJoins(EmbeddedModelFilter.WidestButtons(), 80, budget: false));
        Assert.False(NeonSidekick.App.SettingsMenu.ControlRowJoins(EmbeddedModelFilter.WidestButtons(), 60, budget: false));
        Assert.False(NeonSidekick.App.SettingsMenu.ControlRowJoins(EmbeddedModelFilter.WidestButtons(), 80));
        Assert.False(NeonSidekick.App.SettingsMenu.ControlRowJoins(EmbeddedModelFilter.WidestButtons(withInstalled: true), 119));
        Assert.True(NeonSidekick.App.SettingsMenu.ControlRowJoins(EmbeddedModelFilter.WidestButtons(withInstalled: true), 137));
    }

    [Fact]
    public void TheCatalogsShowButton_StepsAllInstalledUninstalled_AfterTheSize()
    {
        // Later on 2026-09-29 (the user's ask) as a radio pair, the catalog alone (/server keeps the others); one cycling button on I since later on 2026-10-13.
        var buttons = EmbeddedModelFilter.None.Buttons(withInstalled: true);
        Assert.Equal(["📏 size: any", "📦 show: all", "⇅ sort (name)", "⚡ drafter", "⛓️ aligned"], buttons.Select(b => b.Title));   // 📏 since 2026-12-10; the step's own glyph, ⚡ and ⛓️ since 2026-12-31
        Assert.Equal(["📦", "✓", "⬇"], new bool?[] { null, true, false }.Select(EmbeddedModelFilter.ShowGlyph));
        Assert.Equal(EmbeddedLlmText.DrafterGlyph + " drafter", EmbeddedModelFilter.DrafterButton);
        Assert.Equal(new char?[] { 's', 'i', 'o', 'd', 'x' }, buttons.Select(b => b.Key));
        Assert.Equal(3, EmbeddedModelFilter.None.Buttons().Count);
        Assert.Equal("Alt + k KV · b budget · s size · i show · o sort · d drafter · x uncensored", EmbeddedModelFilter.CatalogKeys);
        Assert.Equal([true, false, null], new bool?[] { null, true, false }.Select(EmbeddedModelFilter.NextInstalled));
        Assert.Equal(["show: all", "show: installed", "show: uninstalled"], new bool?[] { null, true, false }.Select(EmbeddedModelFilter.ShowButton));

        var installed = EmbeddedModelFilter.None.Press(1, false, withInstalled: true);
        Assert.Equal(new EmbeddedModelFilter(null, false, true), installed);
        Assert.Equal([false, true, false, false, true], installed.Buttons(withInstalled: true).Select(b => b.On));
        var uninstalled = installed.Press(1, false, withInstalled: true);
        Assert.Equal(new EmbeddedModelFilter(null, false, false), uninstalled);
        Assert.Equal("⬇ show: uninstalled", uninstalled.Buttons(withInstalled: true)[1].Title);
        Assert.Equal(EmbeddedModelFilter.None, uninstalled.Press(1, false, withInstalled: true));   // round to all
        Assert.Equal(new EmbeddedModelFilter(8, true, false), uninstalled.Press(0, false, withInstalled: true).Press(4, false, withInstalled: true).Press(4, false, withInstalled: true));   // the others left be
        Assert.Equal(EmbeddedModelFilter.None.Press(1, false), EmbeddedModelFilter.None.Press(1, false, withInstalled: false));   // without the show button index 1 is sort
        Assert.True(uninstalled.Active);

        var small = new EmbeddedModelFilter(8, false, true);
        Assert.True(small.Matches(Model("A", 5_000_000_000), installed: true));
        Assert.False(small.Matches(Model("A", 5_000_000_000), installed: false));
        Assert.False(small.Matches(Model("A", 9_000_000_000), installed: true));
        Assert.True(new EmbeddedModelFilter(null, false, false).Matches(Model("A", 5_000_000_000), installed: false));
    }

    [Fact]
    public void ASize_KeepsTheModelsAtMostThatBig_AsTheRowReadsThem()
    {
        var filter = new EmbeddedModelFilter(8, false);
        Assert.True(filter.Matches(Model("A", 6_900_000_000)));    // 7.9 GB
        Assert.True(filter.Matches(Model("A", 7_040_000_000)));    // 8.04 GB reads "8 GB": it passes
        Assert.False(filter.Matches(Model("A", 7_060_000_000)));   // "8.1 GB"
        Assert.True(new EmbeddedModelFilter(16, false).Matches(Model("A", 7_060_000_000)));
        Assert.True(EmbeddedModelFilter.None.Matches(Model("A", 90_000_000_000)));

        // The row's bytes, the drafter and projector too (the weights alone were a choice until 2026-10-02): 7.5 + 1 + 0.5 is 9 GB.
        Assert.False(filter.Matches(Model("A", 7_500_000_000, 500_000_000)));
        Assert.Equal(9_000_000_000, EmbeddedModelFilter.Bytes(Model("A", 7_500_000_000, 500_000_000)));
    }

    [Fact]
    public void Uncensored_KeepsTheUncensoredBuilds_AloneOrWithASize()
    {
        var uncensored = Fakes.FixtureCatalog.WithBuiltIns.Where(m => m.Uncensored).ToList();   // the uncensored builds are fixtures since 2026-12-12 (none built in)
        Assert.NotEmpty(uncensored);
        Assert.All(uncensored, m => Assert.True(m.Repository.Contains("HauhauCS", StringComparison.Ordinal) || m.Repository.StartsWith("TrevorJS/", StringComparison.Ordinal), m.Id));   // HauhauCS's builds, and TrevorJS's Muse Glimmer since 2026-11-06
        Assert.All(EmbeddedModelCatalog.Models.Where(m => m.Repository.StartsWith("HauhauCS/", StringComparison.Ordinal)), m => Assert.True(m.Uncensored, m.Id));
        // The stems' rule (2026-12-10) leaves the built-ins as they were: the nine repositories' twelve builds, no other.
        Assert.Equal(
            ["gemma-4-12b-qat-uncensored", "gemma-4-26b-a4b-qat-uncensored", "gemma-4-26b-a4b-uncensored", "gemma-4-26b-a4b-uncensored-q5", "gemma-4-26b-a4b-uncensored-q6",
             "gemma-4-31b-qat-uncensored", "gemma-4-e2b-uncensored", "gemma-4-e4b-uncensored", "muse-glimmer-30b-uncensored", "qwen3.6-35b-a3b-uncensored",
             "qwen3.8-27b-uncensored", "qwen3.8-27b-uncensored-q5"],
            uncensored.Select(m => m.Id).Order(StringComparer.Ordinal));

        var filter = new EmbeddedModelFilter(null, true);
        Assert.True(filter.Matches(Model("B Uncensored", 1_000_000_000)));
        Assert.False(filter.Matches(Model("B", 1_000_000_000)));

        // Dark, the other half (later on 2026-09-30, the user's ask): the uncensored builds are left out by default.
        Assert.False(EmbeddedModelFilter.None.Matches(Model("B Uncensored", 1_000_000_000)));
        Assert.True(EmbeddedModelFilter.None.Matches(Model("B", 1_000_000_000)));
        Assert.All(EmbeddedModelCatalog.Models, m => Assert.NotEqual(m.Uncensored, EmbeddedModelFilter.None.Matches(m)));

        var small = new EmbeddedModelFilter(8, true);
        Assert.True(small.Matches(Model("B Uncensored", 5_000_000_000)));
        Assert.False(small.Matches(Model("B Uncensored", 9_000_000_000)));
        Assert.False(small.Matches(Model("B", 5_000_000_000)));
    }

    /// <summary>
    /// One rule everywhere (2026-12-10, the user's ask): any stem, any case, in the name, the id or the repository, or the saved flag; the stems'
    /// one home is the catalog's, and <c>/hf</c>'s list is the same one.
    /// </summary>
    [Fact]
    public void Uncensored_ReadsTheStems_InTheNameIdOrRepository_AnyCase_OrTheFlag()
    {
        Assert.Equal(["abliterat", "uncensor", "heretic"], EmbeddedModelCatalog.UncensoredStems);
        Assert.Same(EmbeddedModelCatalog.UncensoredStems, NeonSidekick.HuggingFace.HfText.UncensoredStems);

        var plain = Model("Acme 7B", 1_000_000_000);
        Assert.False(plain.Uncensored);
        Assert.True((plain with { Repository = "someone/Acme-7B-abliterated-GGUF" }).Uncensored);
        Assert.True(Model("Acme 7B Heretic", 1_000_000_000).Uncensored);
        Assert.True((plain with { Id = "acme-7b-uncensored" }).Uncensored);
        Assert.True((plain with { UncensoredFlag = true }).Uncensored);
        Assert.False(EmbeddedModelCatalog.SaysUncensored(null));
    }

    [Fact]
    public void For_LightsUncensored_WhenTheModelInUseIsAnUncensoredBuild()
    {
        // Later on 2026-09-30 (the user's pick): the row the pane opens on is shown.
        var all = EmbeddedModelFilter.None with { AllBuilds = true };
        var uncensored = new EmbeddedModelFilter(null, true);
        Assert.Equal(uncensored, EmbeddedModelFilter.For(Model("B Uncensored", 1_000_000_000), true, true));
        Assert.Equal(uncensored, EmbeddedModelFilter.For(Model("B Uncensored", 1_000_000_000), true, false));
        Assert.Equal(EmbeddedModelFilter.None, EmbeddedModelFilter.For(Model("B", 1_000_000_000), true, true));
        Assert.Equal(EmbeddedModelFilter.None, EmbeddedModelFilter.For(null, true, true));    // both kinds, none in use: aligned (2026-12-31)
        Assert.Equal(all, EmbeddedModelFilter.For(null, true, false));                         // only uncensored ones: all
        Assert.Equal(EmbeddedModelFilter.None, EmbeddedModelFilter.For(null, false, true));   // no button, every one listed
        Assert.Equal(EmbeddedModelFilter.None, EmbeddedModelFilter.For(null, false, false));

        // The list changed under the filter (2026-12-31): the size stays.
        Assert.Equal(new EmbeddedModelFilter(8, false), new EmbeddedModelFilter(8, true).Judged(false, true));
        Assert.Equal(EmbeddedModelFilter.None, all.Judged(false, true));
        Assert.Equal(all, EmbeddedModelFilter.None.Judged(true, false));
        Assert.Equal(uncensored, uncensored.Judged(true, false));
        Assert.Equal(all, all.Judged(true, true));
    }

    /// <summary>The three steps and what each keeps (2026-12-31, the user's ask: <c>/hf</c>'s button on both panes).</summary>
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 4)]
    public void Uncensored_StepsAllUncensoredAligned_WithHfsTitles(bool catalog, int index)
    {
        var filter = EmbeddedModelFilter.None with { AllBuilds = true };
        var steps = new List<string>();
        foreach (var (plain, uncensored) in new[] { (true, true), (false, true), (true, false), (true, true) })
        {
            steps.Add(filter.Buttons(catalog)[index].Title);
            Assert.Equal(steps[^1] != NeonSidekick.HuggingFace.HfText.AllTitle, filter.Buttons(catalog)[index].On);
            Assert.Equal((plain, uncensored), (filter.Matches(Model("B", 1_000_000_000)), filter.Matches(Model("B Uncensored", 1_000_000_000))));
            Assert.False((filter with { MaxGb = 8 }).Matches(Model("B", 9_000_000_000)));
            filter = filter.Press(index, false, catalog);
        }

        Assert.Equal([.. NeonSidekick.HuggingFace.HfText.UncensoredSteps, NeonSidekick.HuggingFace.HfText.AllTitle], steps);
        Assert.False((EmbeddedModelFilter.None with { AllBuilds = true }).Active);
    }

    /// <summary>
    /// The catalog opens on size: fits where marks are given (2026-12-02, the user's ask), unless the model in use isn't ✅ or ⚠️ (then any,
    /// so its row shows); with no marks, as <see cref="EmbeddedModelFilter.For"/>.
    /// </summary>
    [Fact]
    public void ForCatalog_StartsOnFits_UnlessTheModelInUseWouldntShow()
    {
        var plain = Model("B", 1_000_000_000);
        var uncensored = Model("B Uncensored", 1_000_000_000);
        Assert.Equal(EmbeddedModelFilter.None with { Fits = true }, EmbeddedModelFilter.ForCatalog(null, _ => FitMark.Fits, true, true));
        Assert.Equal(EmbeddedModelFilter.None with { Fits = true }, EmbeddedModelFilter.ForCatalog(plain, _ => FitMark.Fits, true, true));
        Assert.Equal(EmbeddedModelFilter.None with { Fits = true }, EmbeddedModelFilter.ForCatalog(plain, _ => FitMark.SmallContext, true, true));
        Assert.Equal(EmbeddedModelFilter.None, EmbeddedModelFilter.ForCatalog(plain, _ => FitMark.WontFit, true, true));
        Assert.Equal(EmbeddedModelFilter.None, EmbeddedModelFilter.ForCatalog(plain, _ => FitMark.PartlyCpu, true, true));
        Assert.Equal(EmbeddedModelFilter.None, EmbeddedModelFilter.ForCatalog(plain, null, true, true));   // no marks: any, as /server's list
        Assert.Equal(new EmbeddedModelFilter(null, true, Fits: true), EmbeddedModelFilter.ForCatalog(uncensored, _ => FitMark.Fits, true, true));
        Assert.Equal(EmbeddedModelFilter.None with { Fits = true, AllBuilds = true }, EmbeddedModelFilter.ForCatalog(null, _ => FitMark.Fits, true, false));
    }

    [Fact]
    public void SortSize_IsItsOwnSwitch_BeforeDrafter_AndNoFilter()
    {
        // 2026-09-30 (the user's ask); last until uncensored moved after it later that day; on O since later on 2026-10-13; before drafter
        // since 2026-12-06 (the user's ask).
        Assert.Equal(1, EmbeddedModelFilter.SortSizeIndex());
        Assert.Equal(2, EmbeddedModelFilter.SortSizeIndex(withInstalled: true));
        Assert.Equal('o', EmbeddedModelFilter.SortSizeKey);

        var sorted = EmbeddedModelFilter.None.Press(1, false);
        Assert.Equal(new EmbeddedModelFilter(null, false, null, true), sorted);
        Assert.False(sorted.Buttons()[1].On);   // named for the order shown (2026-10-02), never lit
        Assert.Equal("⇅ sort (size)", sorted.Buttons()[EmbeddedModelFilter.SortSizeIndex()].Title);
        Assert.Equal("⇅ sort (name)", EmbeddedModelFilter.None.Buttons()[EmbeddedModelFilter.SortSizeIndex()].Title);
        Assert.Equal(("⇅ sort (size)", "⇅ sort (name)"), (EmbeddedModelFilter.SortSizeButton, EmbeddedModelFilter.SortNameButton));
        Assert.False(sorted.Active);                                          // it thins nothing
        Assert.Equal(EmbeddedModelFilter.None, sorted.Press(1, false));              // pressed again: name order
        Assert.Equal(new EmbeddedModelFilter(8, true, null, true), sorted.Press(0, false).Press(2, false).Press(2, false));   // the filters left be

        var catalog = EmbeddedModelFilter.None.Press(2, false, withInstalled: true);
        Assert.True(catalog.SortSize);
        Assert.False(catalog.Buttons(withInstalled: true)[2].On);
        Assert.Equal("⇅ sort (size)", catalog.Buttons(withInstalled: true)[EmbeddedModelFilter.SortSizeIndex(withInstalled: true)].Title);
        Assert.True(catalog.Press(4, false, withInstalled: true) is { AllBuilds: true, SortSize: true });
    }

    [Fact]
    public void Drafter_IsItsOwnSwitch_AfterSortSize_AndKeepsTheModelsThatDraft()
    {
        // Later on 2026-09-30 (the user's ask): a drafter file (MTP or DFlash) or a head built into the weights; after sort since 2026-12-06,
        // and the catalog's alone since later that day (the user's ask: not important on /server).
        Assert.Null(EmbeddedModelFilter.DrafterIndex());
        Assert.Equal(3, EmbeddedModelFilter.DrafterIndex(withInstalled: true));

        var drafter = EmbeddedModelFilter.None.Press(3, false, withInstalled: true);
        Assert.Equal(new EmbeddedModelFilter(null, false, null, false, true), drafter);
        Assert.Equal([false, false, false, true, true], drafter.Buttons(withInstalled: true).Select(b => b.On));
        Assert.True(drafter.Active);
        Assert.Equal(EmbeddedModelFilter.None, drafter.Press(3, false, withInstalled: true));             // pressed again: dark
        Assert.True(drafter.Press(0, false, withInstalled: true).Press(4, false, withInstalled: true).Press(2, false, withInstalled: true)
            is { MaxGb: 8, AllBuilds: true, SortSize: true, Drafter: true });   // the others left be
        Assert.True(EmbeddedModelFilter.None.Press(3, false, withInstalled: true).Press(1, false, withInstalled: true) is { Drafter: true, Installed: true });
        Assert.True(EmbeddedModelFilter.None.Press(2, false) is { AllBuilds: true, Drafter: false });   // /server's 2 is uncensored, never drafter

        Assert.True(drafter.Matches(Model("A", 5_000_000_000, 500_000_000)));   // its own drafter file
        Assert.True(drafter.Matches(Model("A", 5_000_000_000, mtpHead: true)));  // built in
        Assert.False(drafter.Matches(Model("A", 5_000_000_000)));
        Assert.False(new EmbeddedModelFilter(8, false, Drafter: true).Matches(Model("A", 9_000_000_000, mtpHead: true)));
        // Each half by its own uncensored state (later on 2026-09-30).
        Assert.All(EmbeddedModelCatalog.Models, m => Assert.Equal(m.HasMtp, (drafter with { Uncensored = m.Uncensored }).Matches(m)));
    }

    [Fact]
    public void Arrange_KeepsTheListsOrder_UntilSortSize_ThenSmallestFirst_TheOtherRowsInTheirPlaces()
    {
        // Rows 0 and 3 are no model (a server on the network, the Anthropic API); 1, 2, 4 and 5 are models of 9, 3, 5 and 3 GB on the row.
        EmbeddedModel?[] rows = [null, Model("Big", 8_000_000_000), Model("Small", 2_000_000_000), null, Model("Mid", 4_000_000_000), Model("Small too", 2_000_000_000)];
        List<int> shown = [0, 1, 2, 3, 4, 5];

        Assert.Equal(shown, EmbeddedModelFilter.None.Arrange(shown, i => rows[i]));

        var sorted = new EmbeddedModelFilter(null, false, SortSize: true);
        Assert.Equal([0, 2, 5, 3, 4, 1], sorted.Arrange(shown, i => rows[i]));   // equal sizes keep their order
        Assert.Equal([2, 4], sorted.Arrange([4, 2], i => rows[i]));             // a filtered list sorts too
        Assert.Equal([0, 6], sorted.Arrange([0, 6], i => i < rows.Length ? rows[i] : null));

        // The row's bytes, never the weights alone (the only way since 2026-10-02): 7.5 GB of weights + 1 GB of projector + 2 GB
        // of drafter is 10.5 GB on the row, so it sorts after 9 GB.
        EmbeddedModel[] pair = [Model("Drafted", 7_500_000_000, 2_000_000_000), Model("Plain", 8_000_000_000)];
        Assert.Equal([1, 0], sorted.Arrange([0, 1], i => pair[i]));
    }
}

using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The pages' bare rules between groups (2026-11-24, the user's ask): a rule only between two groups that both have rows, never at the top or
/// bottom or two in a row; items map to page rows and back, a rule to -1; a cursor kept past the end lands on the last item.
/// </summary>
public sealed class RuledRowsTests
{
    [Fact]
    public void EmptyGroups_MakeNoRule_AndNoneAtTheEnds()
    {
        var ruled = RuledRows.Of([[], ["a"], [], ["b", "c"], []]);

        Assert.Equal(["a", SectionRule.Bare, "b", "c"], ruled.Rows);
        Assert.Equal(new HashSet<int> { 1 }, ruled.Headings);
        Assert.Equal(3, ruled.Items);
    }

    [Fact]
    public void OneGroup_HasNoHeadings()
    {
        var ruled = RuledRows.Of([["a", "b"]]);

        Assert.Equal(["a", "b"], ruled.Rows);
        Assert.Null(ruled.Headings);
    }

    [Fact]
    public void ItemOfAndRowOf_RoundTripEveryItem_ARuleIsMinusOne()
    {
        var ruled = RuledRows.Of([["a"], ["b", "c"], ["d"]]);

        Assert.Equal([0, -1, 1, 2, -1, 3], Enumerable.Range(0, ruled.Rows.Count).Select(ruled.ItemOf));
        for (int item = 0; item < ruled.Items; item++)
        {
            Assert.Equal(item, ruled.ItemOf(ruled.RowOf(item)));
        }

        Assert.Equal(-1, ruled.ItemOf(-1));   // Esc's no pick stays itself
        Assert.Equal(-3, ruled.ItemOf(-3));
    }

    [Fact]
    public void RowOf_ClampsToTheItems_NeverARule()
    {
        var ruled = RuledRows.Of([["add"], ["x", "y"]]);

        Assert.Equal(3, ruled.RowOf(5));    // past the end: the last item, as after the last entry's removal
        Assert.Equal(0, ruled.RowOf(-1));
        Assert.Equal(0, RuledRows.Of([[], []]).RowOf(3));   // no items: the pane's own empty page
    }

    [Fact]
    public void Hotkeys_LandOnTheirItemsPageRows()
    {
        var ruled = RuledRows.Of([["a", "b"], ["c"]]);

        var keys = ruled.Hotkeys(new Dictionary<char, int> { ['a'] = 0, ['c'] = 2 });

        Assert.Equal(0, keys['a']);
        Assert.Equal(3, keys['c']);
    }
    /// <summary>A wizard summary (the UNC share's and ten more): the saves, a rule, test and cancel, a rule, the draft's rows; Down crosses each rule.</summary>
    [Fact]
    public void AWizardSummary_RulesItsThreeGroups()
    {
        var ruled = NeonSidekick.App.SettingsMenu.ConnectionWizardSummaryRows(["Save, and offer it", "Save, hidden", "Test", "Cancel"], ["Name  share", "Path  \\\\nas\\media"]);

        Assert.Equal(10 - 2, ruled.Rows.Count);
        Assert.Equal([2, 5], ruled.Headings!.Order());
        Assert.Equal(SectionRule.Bare, ruled.Rows[2]);
        Assert.Equal(SectionRule.Bare, ruled.Rows[5]);
        Assert.Equal(2, ruled.ItemOf(3));   // Test
        Assert.Equal(4, ruled.ItemOf(6));   // the draft's first row
        Assert.Equal(6, ruled.Items);
    }

    /// <summary>A named group gets its heading in place of the bare rule, at the top too (2026-11-25, the ComfyUI list's Skipped); an empty named group leaves nothing.</summary>
    [Fact]
    public void AHeading_TakesTheRulesPlace_AtTheTopToo()
    {
        var ruled = RuledRows.Of([["+ New"], ["a", "b"], [], ["x.json"]], [null, null, "Gone", "Skipped"]);

        Assert.Equal(["+ New", SectionRule.Bare, "a", "b", "", SectionRule.Markup("Skipped"), "x.json"], ruled.Rows);   // a blank row over a named heading that follows rows (2026-12-20)
        Assert.Equal([1, 5], ruled.Headings!.Order());
        Assert.Equal([4], ruled.Notes!);
        Assert.Equal(3, ruled.ItemOf(6));
        Assert.Equal(-1, ruled.ItemOf(5));
        Assert.Equal(-1, ruled.ItemOf(4));

        var top = RuledRows.Of([["a"]], ["Model"]);
        Assert.Equal([SectionRule.Markup("Model"), "a"], top.Rows);
        Assert.Equal(1, top.RowOf(0));
    }

    /// <summary>
    /// The four-argument form (2026-12-06, <c>/server</c>'s sections, the user's asks): a blank row before each heading after the list's first row,
    /// a group's lead blocks under its heading with a blank row around each ("blank around both"), none at the list's top, an empty block left
    /// out with its blank, a null heading drawing no rule; every blank and block row a note, no item, so the picks still map.
    /// </summary>
    [Fact]
    public void LeadBlocksAndGaps_AreNotes_AndThePicksStillMap()
    {
        var ruled = RuledRows.Of([["lead"], ["e1", "e2"], [], ["s1"]], [null, "Embedded", "Docker", "Self-hosted"], [null, [["buttons"], [], ["legend 1", "legend 2"]], null, null], gap: true);

        Assert.Equal(["lead", "", SectionRule.Markup("Embedded"), "", "buttons", "", "legend 1", "legend 2", "", "e1", "e2", "", SectionRule.Markup("Self-hosted"), "s1"], ruled.Rows);
        Assert.Equal([2, 12], ruled.Headings!.Order());
        Assert.Equal([1, 3, 4, 5, 6, 7, 8, 11], ruled.Notes!.Order());
        Assert.Equal(4, ruled.BlockRow(1, 0));
        Assert.Null(ruled.BlockRow(1, 1));   // the empty block, left out with its blank
        Assert.Equal(6, ruled.BlockRow(1, 2));
        Assert.Equal(4, ruled.Items);
        Assert.Equal(0, ruled.ItemOf(0));
        Assert.Equal(-1, ruled.ItemOf(4));
        Assert.Equal(-1, ruled.ItemOf(1));
        Assert.Equal(1, ruled.ItemOf(9));
        Assert.Equal(3, ruled.ItemOf(13));
        Assert.Equal(9, ruled.RowOf(1));
        Assert.Equal(13, ruled.RowOf(3));

        // No headings (one kind left): no rule anywhere, the blocks first with no blank above them at the top; a group with blocks and no rows still drawn.
        var alone = RuledRows.Of([[], []], [null, null], [null, [["buttons"], ["legend"], ["no match"]]], gap: true);
        Assert.Equal(["buttons", "", "legend", "", "no match"], alone.Rows);
        Assert.Null(alone.Headings);
        Assert.Equal(0, alone.Items);
        Assert.Equal(0, alone.BlockRow(1, 0));

        // Tails (2026-12-06, /server's legend under the grid): after a group's rows, a blank above each, all notes; an empty one adds nothing;
        // a group with no rows but a lead still draws both; a tail alone never shows a group.
        var tailed = RuledRows.Of([["e1", "e2"], ["s1"]], ["Embedded", "Self-hosted"], [[["buttons"]], null], gap: true, tails: [[["legend 1", "legend 2"], []], null]);
        Assert.Equal([SectionRule.Markup("Embedded"), "", "buttons", "", "e1", "e2", "", "legend 1", "legend 2", "", SectionRule.Markup("Self-hosted"), "s1"], tailed.Rows);
        Assert.Equal([1, 2, 3, 6, 7, 8, 9], tailed.Notes!.Order());
        Assert.Equal(1, tailed.ItemOf(5));
        Assert.Equal(2, tailed.ItemOf(11));
        Assert.Equal(-1, tailed.ItemOf(7));
        var empty = RuledRows.Of([[], ["s1"]], ["Embedded", "Self-hosted"], [[["buttons"], ["no match"]], null], gap: true, tails: [[["legend"]], null]);
        Assert.Equal([SectionRule.Markup("Embedded"), "", "buttons", "", "no match", "", "legend", "", SectionRule.Markup("Self-hosted"), "s1"], empty.Rows);
        Assert.Equal(["s1"], RuledRows.Of([[], ["s1"]], [null, null], null, gap: true, tails: [[["legend"]], null]).Rows);

        // The older forms are as they were: a bare rule between two groups.
        Assert.Equal(["a", SectionRule.Bare, "b"], RuledRows.Of([["a"], ["b"]]).Rows);
        Assert.Null(RuledRows.Of([["a"], ["b"]]).Notes);
    }
}

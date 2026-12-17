using NeonSidekick.Advisors;
using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The blank after a glyph a Mac's terminal draws one cell wide and paints over the next (2026-12-16, the user's screenshots: <c>⚙️Manage
/// servers…</c>, <c>✏️persona</c>; "make sure we don't have that same glyph spacing problem in any of the new code"): <see cref="NarrowGaps"/>,
/// drawn over every pane by <see cref="ScreenPane"/>, so a new pane's plain text is right without knowing of it.
/// </summary>
public sealed class NarrowGapsTests : IDisposable
{
    private readonly bool _was = TextCells.NarrowSelectorSequences;

    public NarrowGapsTests() => TextCells.NarrowSelectorSequences = true;

    public void Dispose() => TextCells.NarrowSelectorSequences = _was;

    private static string Text(IEnumerable<Segment> line) => string.Concat(line.Select(s => s.Text));

    private static string Gapped(string text, int width = 80) => Text(NarrowGaps.Apply([new Segment(text)], width));

    [Theory]
    [InlineData("⚙️ Manage servers…", "⚙️  Manage servers…")]
    [InlineData("a ✏️ b 🗑️ c", "a ✏️  b 🗑️  c")]
    [InlineData("(⚙️)", "(⚙️ )")]                      // no blank at all after it
    [InlineData("⚙️  Already", "⚙️  Already")]          // spaced by its own text
    [InlineData("⚙️", "⚙️")]                            // nothing after it to paint over
    [InlineData("⚙️ ", "⚙️ ")]
    [InlineData("🔒 wide", "🔒 wide")]
    [InlineData("✓ one cell, no selector", "✓ one cell, no selector")]
    [InlineData("⛓️\u200D💥 x", "⛓️\u200D💥  x")]      // one glyph, its blank after the whole of it
    [InlineData("⚙️ name   12 GB", "⚙️  name  12 GB")]  // the next column's gap gives the cell back
    [InlineData("⚙️ name 12", "⚙️  name 12")]           // a single blank is no column gap
    public void Apply_AddsTheBlank_AndKeepsTheColumns(string text, string expected)
    {
        Assert.Equal(expected, Gapped(text));
        Assert.Equal(expected, Gapped(expected));   // a second pass changes nothing
    }

    [Fact]
    public void Apply_NeverPassesTheWidth_AndTheFirstGlyphsComeFirst()
    {
        Assert.Equal("⚙️ abc", Gapped("⚙️ abc", width: 5));
        Assert.Equal("⚙️  abc", Gapped("⚙️ abc", width: 6));
        Assert.Equal("⚙️  a ✏️ b", Gapped("⚙️ a ✏️ b", width: 8));
        Assert.Equal("⚙️  a   ", Gapped("⚙️ a    ", width: 8));   // a padded row keeps its width
    }

    [Fact]
    public void Apply_KeepsStylesAndLinks_AcrossSegments()
    {
        var red = new Style(Color.Red);
        IReadOnlyList<Segment> line = [new Segment("▸ "), new Segment("⚙️", red), new Segment(" Manage  x")];
        var gapped = NarrowGaps.Apply(line, 80);

        Assert.Equal("▸ ⚙️  Manage x", Text(gapped));
        Assert.Equal("⚙️ ", gapped[1].Text);
        Assert.Equal(red, gapped[1].Style);
    }

    [Fact]
    public void Apply_WhereTheTerminalDrawsTwoCells_IsTheLineItself()
    {
        TextCells.NarrowSelectorSequences = false;
        IReadOnlyList<Segment> line = [new Segment("⚙️ Manage servers…")];
        Assert.Same(line, NarrowGaps.Apply(line, 80));
    }

    /// <summary>The title row's spacing keeps the uncensored mark whole too.</summary>
    [Fact]
    public void Spaced_PutsTheBlankAfterTheWholeGlyph() => Assert.Equal("⛓️\u200D💥  x", TextCells.Spaced("⛓️\u200D💥 x"));

    /// <summary>The user's two screenshots through the pane itself: a menu row, its caption, its buttons, and a strip of titles.</summary>
    [Fact]
    public async Task APane_DrawsTheBlank_InRowsCaptionsButtonsAndTabs()
    {
        using var console = new TestConsole().Interactive();
        console.Profile.Width = 80;
        console.Profile.Height = 20;
        using var pane = new ScreenPane(console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        pane.Show();
        var menu = new MenuPane(pane, new KeySource(console.Input, TimeSpan.FromMilliseconds(1)));
        var page = new MenuPage("Server", [LlmServerText.ManageRow], "Esc = back")
        {
            Caption = "🛠️ a note",
            Buttons = [new MenuButton("🗑️ delete", 'd')],
        };
        console.Input.PushKey(Keys.Escape);
        await menu.PickAsync(page, 0, CancellationToken.None);

        Assert.Contains("⚙️  Manage servers…", console.Output, StringComparison.Ordinal);
        Assert.Contains("🛠️  a note", console.Output, StringComparison.Ordinal);
        Assert.Contains("🗑️  delete", console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("🗑️   delete", console.Output, StringComparison.Ordinal);
    }

    /// <summary>The sub-strip and the button strip space and measure their titles alike, so a click lands on what is drawn.</summary>
    [Fact]
    public void Strips_SpaceTheirTitles()
    {
        Assert.Contains("✏️  persona", InfoPane.TabStripMarkup("x", ["✏️ persona", "b"], 1), StringComparison.Ordinal);
        Assert.Contains("✏️  persona", InfoPane.TabStripMarkup("x", ["✏️ persona", "b"], 0), StringComparison.Ordinal);
        Assert.Contains("🗑️  delete", InfoPane.ButtonRowMarkup(["🗑️ delete"], new HashSet<int>()), StringComparison.Ordinal);
    }

    /// <summary>
    /// A bare <c>/advisor</c>'s columns as the transcript draws them, its blank after ✏️ added to the laid-out line (2026-12-16, the Mac pass:
    /// that row's later columns sat a cell right), the marked role the widest or not; the pane's columns are measured as before.
    /// </summary>
    [Theory]
    [InlineData("✏️ editor", "reviewer")]
    [InlineData("✏️ editor in chief", "reviewer")]
    [InlineData("✏️ editor", "🧙 wizard")]
    public void AdvisorList_KeepsItsColumns_OnceTheTranscriptSpacesIt(string marked, string other)
    {
        (AdvisorEntry, AdvisorServerFacts?, bool)[] lines =
        [
            (new AdvisorEntry("sage", marked), new AdvisorServerFacts("http", "m"), true),
            (new AdvisorEntry("plain", other), new AdvisorServerFacts("http", "m"), true),
        ];
        var drawn = AdvisorText.ListLines(lines, printed: true).Select(TextCells.Spaced).ToList();
        Assert.Contains("✏️  editor", drawn[0], StringComparison.Ordinal);
        Assert.Single(drawn.Select(l => TextCells.Width(l[..l.IndexOf(" · ", StringComparison.Ordinal)])).Distinct());

        TextCells.NarrowSelectorSequences = false;   // Windows: the two are one
        Assert.Equal(AdvisorText.ListLines(lines), AdvisorText.ListLines(lines, printed: true));
    }

    /// <summary>The capability marks fill their columns whichever a model has.</summary>
    [Fact]
    public void CapabilitySlots_AreOneWidth_WhateverIsOn()
    {
        int width = TextCells.Width(EmbeddedLlmText.CapabilitySlots(true, true, true, true));
        for (int bits = 0; bits < 16; bits++)
        {
            Assert.Equal(width, TextCells.Width(EmbeddedLlmText.CapabilitySlots((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0)));
        }
    }

    /// <summary>
    /// A <c>/hf</c> row keeps its like count, and its ⬇ in the one column, whichever marks it has (2026-12-16, the user's screenshot: uneven
    /// columns, and the counts of the marked rows cut): drawn as the pane draws it, the cut and then the blanks.
    /// </summary>
    [Fact]
    public void HfRows_KeepTheirLikes_AndTheirColumns()
    {
        var fit = HfTestData.Fit();
        HfRepo[] repos =
        [
            HfTestData.Repo("a/plain-GGUF", parameters: 8_000_000_000, context: 40960, tools: false, likes: 77),
            HfTestData.Repo("a/tools-GGUF", parameters: 8_000_000_000, context: 40960, likes: 77),
            HfTestData.Repo("a/uncensored-MTP", [HfTestData.File("m-Q4_K_M.gguf", 5), HfTestData.File("mmproj-m-f16.gguf", 1)], 8_000_000_000, 40960, likes: 77),
        ];
        Assert.True(repos[2] is { Vision: true, Uncensored: true, Drafter: true });
        var columns = HfColumns.Of(repos);
        foreach (int width in new[] { 100, 118, 157 })
        {
            var drawn = repos.Select(r => Text(NarrowGaps.Apply(
                [.. ((IRenderable)new FittedMarkup(HfMenu.RowMarkup(r, fit, width, columns))).Render(RenderOptions.Create(AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(TextWriter.Null) })), width)], width))).ToList();
            Assert.All(drawn, row => Assert.Contains("♥", row));
            Assert.All(drawn, row => Assert.Contains("77", row[row.IndexOf('♥')..]));
            Assert.All(drawn, row => Assert.DoesNotContain("…", row));
            Assert.Single(drawn.Select(row => TextCells.Width(row[..row.IndexOf('⬇')])).Distinct());
        }
    }

    /// <summary>The avatar picker's grid is laid out in fixed cells a click is read by, so its lines are never moved.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void AGridsLine_IsLeftAlone(int cursor)
    {
        string[] cells = ["✈️", "🚗", "⚙️", "🗑️"];
        var grid = new MenuGrid(SettingsMenu.AvatarCellWidth);
        var line = MenuGrid.Lay(cells.Length, null, _ => false, grid.Columns(60)).First(l => l.IsCells);
        IReadOnlyList<Segment> drawn = [new Segment(Markup.Remove(grid.LineMarkup(line, cells, cursor, null)))];
        Assert.Same(drawn, NarrowGaps.Apply(drawn, 60));
    }
}

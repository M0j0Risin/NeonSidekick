using NeonSidekick.App;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public class InfoPaneTests : IDisposable
{
    private readonly TestConsole _console = new TestConsole().Interactive();
    private readonly ManualTimeProvider _time = new();
    private readonly List<string> _built = new();

    public InfoPaneTests()
    {
        _console.Profile.Width = 40;
        _console.Profile.Height = 12;
    }

    public void Dispose() => _console.Dispose();

    private ScreenPane Pane(bool geometry = true) =>
        new(_console, geometry ? new ScreenGeometry(() => null) : null, _time) { Hint = () => "idle" };

    private KeySource Source() => new(_console.Input, TimeSpan.FromMilliseconds(1));

    private InfoTab Tab(string title, string content) =>
        new(title, () =>
        {
            _built.Add(title);
            return new Markup(content);
        });

    private IReadOnlyList<InfoTab> Tabs() => [Tab("One", "first"), Tab("Two", "second"), Tab("Three", "third")];

    private static string Rule(int width) => new(ScreenPane.RuleGlyph, width);

    /// <summary>A strip row as the pane prints it since 2026-09-18: the text, then the × close glyph in column width − 2.</summary>
    private static string Titled(string row, int width = 40) => row + new string(' ', width - 2 - TextCells.Width(row)) + ScreenPane.CloseGlyph;

    private string Output => MenuLayout.Rows(_console.Output);

    [Fact]
    public async Task Esc_ClosesThePane_AndTheInputRowComesBack()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);

        Assert.Equal(["One", "Two", "Three"], _built);   // the open measures the other tabs (2026-10-01)
        Assert.Contains(Rule(40) + "\n" + Titled(InfoPane.Title + " │ One · Two · Three ") + "\n \nfirst\n" + Rule(40) + "\n" + MenuFilter.Fitted(InfoPane.HintText, 39) + "\n", Output);
        Assert.False(pane.OverlayOpen);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    /// <summary>One tab (2026-10-04, the user's report: the list panes read "/screen list   /screen list"): the label alone, the hint without tabs.</summary>
    [Fact]
    public async Task OneTab_IsTheLabelAlone_TheHintWithoutTabs_AndTheTabKeysAndAStripClickChangeNothing()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Right);   // nothing to switch to: no redraw
        _console.Input.PushKey(Keys.Tab);
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync("/screen list", [Tab("/screen list", "Monitors:")], 0, CancellationToken.None);

        Assert.Contains(Rule(40) + "\n" + Titled("/screen list") + "\n \nMonitors:\n" + Rule(40) + "\n" + MenuFilter.Fitted(InfoPane.SingleTabHintText, 39) + "\n", Output);
        Assert.DoesNotContain("/screen list   /screen list", Output);
        Assert.Single(_built);   // built once: the keys drew nothing again
        Assert.Equal("↑/↓ PgUp/PgDn = scroll · type = find · Esc = close", InfoPane.SingleTabHintText);   // the find since 2026-10-07
        Assert.Equal("↑/↓ PgUp/PgDn = scroll · ←/→ = tabs · type = find · Esc = close", InfoPane.HintText);
    }

    /// <summary>The counter stands in the content's margin (2026-12-20), and a click on its arrows pages from there.</summary>
    [Fact]
    public async Task TheMoreRow_StandsInTheMargin()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("One", string.Join('\n', Enumerable.Range(1, 40).Select(i => "line" + i)))], 0, CancellationToken.None);

        Assert.Matches(@"\n" + MenuPane.NoPointer + @" ▼ 1–\d+ of 40\n", Output);
    }

    [Fact]
    public async Task CtrlC_ClosesThePane_LikeEsc()
    {
        // Ctrl+C backs out of a pane as ESC does (2026-09-17); the next one at the line is a first.
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.CtrlC);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);

        Assert.False(pane.OverlayOpen);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    [Fact]
    public async Task RightAndTab_GoForward_AndWrap()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Tab);
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);

        Assert.Equal(["One", "Two", "Three", "Two", "Three", "One"], _built);   // the open measures, then Right, Tab, Right
    }

    [Fact]
    public async Task LeftAndShiftTab_GoBack_AndWrap()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Left);
        _console.Input.PushKey(Keys.ShiftTab);
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, Tabs(), 1, CancellationToken.None);

        Assert.Equal(["Two", "One", "Three", "One", "Three"], _built);   // the open measures, then Left, Shift+Tab
    }

    [Fact]
    public async Task OtherKeys_AreSwallowed_WithoutARedraw()
    {
        // A typed character starts a find since 2026-10-07 (FindTests below); Enter with nothing found is nothing.
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.F4);
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);

        Assert.Equal(["One", "Two", "Three"], _built);
        Assert.DoesNotContain("x", Output.Replace("first", "").Replace(InfoPane.HintText, ""));
    }

    [Fact]
    public async Task ASingleTab_IgnoresTheTabKeys()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Left);
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("Only", "alone")], 0, CancellationToken.None);

        Assert.Equal(["Only"], _built);
    }

    [Fact]
    public async Task NoKeyboard_ClosesThePane()
    {
        using var pane = Pane();
        pane.Show();

        // A drained TestConsoleInput throws: the read ran dry, the pane closes, nothing is thrown on.
        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);

        Assert.False(pane.OverlayOpen);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    [Fact]
    public async Task ACancelledToken_ClosesThePane()
    {
        using var pane = Pane();
        pane.Show();
        var input = new ScriptedInput();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await new InfoPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1))).ShowAsync(InfoPane.Title, Tabs(), 0, cts.Token);

        Assert.Equal(["One", "Two", "Three"], _built);
        Assert.False(pane.OverlayOpen);
    }

    [Fact]
    public async Task ADisabledPane_ShowsNothing_AndReadsNoKey()
    {
        using var pane = Pane(geometry: false);
        _console.Input.PushKey(Keys.Char('k'));
        var keys = Source();

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);

        Assert.Empty(_built);
        Assert.Equal("", Output);
        Assert.True(keys.IsKeyAvailable());
    }

    [Fact]
    public async Task NoTabs_Throws()
    {
        using var pane = Pane();
        await Assert.ThrowsAsync<ArgumentException>(() => new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [], 0, CancellationToken.None));
    }

    [Fact]
    public void TabStripMarkup_IsPinned()
    {
        string strip = InfoPane.TabStripMarkup(InfoPane.Title, ["Commands", "Keys"], 0);

        string sep = Theme.TabSeparator.ToMarkup();
        Assert.Equal(
            $"[{Theme.Label.ToMarkup()}]❓ Help[/][{sep}] │[/] [{Theme.TabActive.ToMarkup()}]Commands[/] [{sep}]·[/] [{Theme.TabIdle.ToMarkup()}]Keys[/] ",
            strip);
        Assert.Equal("❓ Help │ Commands · Keys ", Markup.Remove(strip));
        // A title with brackets is escaped, not parsed.
        Assert.Equal("Help │ a[b] ", Markup.Remove(InfoPane.TabStripMarkup("Help", ["a[b]"], 0)));

        // The tab one is on is underlined and in the accent (2026-10-07), never the cursor row's fill.
        Assert.True(Theme.TabActive.Decoration.HasFlag(Decoration.Underline));
        Assert.Equal(Theme.Accent.Foreground, Theme.TabActive.Foreground);
        Assert.NotEqual(Theme.MenuHighlight.Background, Theme.TabActive.Background);
    }

    /// <summary>
    /// A page's tabs, then its buttons (2026-12-20, the user's ask: <c>/memory</c>'s title row as <c>/webui</c>'s): a dot between two tabs, a bar
    /// before each button, the tab on show underlined, and any number of buttons lit (switches that are on, later on 2026-09-29), never underlined.
    /// </summary>
    [Fact]
    public void TabStrip_DotsBetweenTabs_ABarBeforeEachButton_AndEveryLitOne()
    {
        string strip = InfoPane.TabStripMarkup("M", ["all", "mine"], 1, ["8GB", "16GB", "uncensored"], new HashSet<int> { 0, 2 });
        // A lit switch is the accent without the underline: the underline is the tab one is on (2026-10-07).
        string lit = Theme.TabLit.ToMarkup();
        string idle = Theme.TabIdle.ToMarkup();
        string sep = Theme.TabSeparator.ToMarkup();
        Assert.False(Theme.TabLit.Decoration.HasFlag(Decoration.Underline));
        Assert.Equal($"[{Theme.Label.ToMarkup()}]M[/][{sep}] │[/] [{idle}]all[/] [{sep}]·[/] [{Theme.TabActive.ToMarkup()}]mine[/] "
            + $"[{sep}]│[/] [{lit}]8GB[/] [{sep}]│[/] [{idle}]16GB[/] [{sep}]│[/] [{lit}]uncensored[/] ", strip);
        Assert.Equal(strip, InfoPane.TabStripRows("M", ["all", "mine"], 1, ["8GB", "16GB", "uncensored"], new HashSet<int> { 0, 2 }, 200).Single());
        Assert.Equal(TabStrips.Row("M", ["all", "mine"], ["8GB", "16GB", "uncensored"]), Markup.Remove(strip));
        Assert.Equal("M │ a │ b ", Markup.Remove(InfoPane.TabStripMarkup("M", [], -1, ["a", "b"], new HashSet<int>())));   // buttons alone: no bar doubled at the start
        Assert.Equal(InfoPane.TabStripMarkup("M", ["a", "b"], 0), InfoPane.TabStripMarkup("M", ["a", "b"], 0, [], new HashSet<int>()));   // no buttons: the tabs' own strip

        // A menu page's buttons light as they are On.
        var page = new MenuPage("M", ["x"], "keys") { Buttons = [new MenuButton("8GB", '1', On: true), new MenuButton("16GB", '2')] };
        Assert.Equal($"[{Theme.Label.ToMarkup()}]M[/][{sep}] │[/] [{lit}]8GB[/] [{sep}]│[/] [{idle}]16GB[/] ", MenuPane.TopMarkup(page));
    }

    /// <summary>The label's ❓ is two cells, as Windows Terminal draws it (2026-09-28): the strip's indent and its click columns count from it.</summary>
    [Fact]
    public void TheTitlesGlyph_IsTwoCellsWide()
    {
        Assert.Equal(2, TextCells.Width("❓"));
        Assert.Equal(7, TextCells.Width(InfoPane.Title));
    }

    /// <summary>The one tab-key definition, shared with the menu pane.</summary>
    [Fact]
    public void TabStep_IsPinned()
    {
        Assert.Equal(1, InfoPane.TabStep(Keys.Right));
        Assert.Equal(1, InfoPane.TabStep(Keys.Tab));
        Assert.Equal(-1, InfoPane.TabStep(Keys.Left));
        Assert.Equal(-1, InfoPane.TabStep(Keys.ShiftTab));
        Assert.Null(InfoPane.TabStep(Keys.Down));
        Assert.Null(InfoPane.TabStep(Keys.Enter));
        Assert.Null(InfoPane.TabStep(Keys.Char('t')));
    }

    [Fact]
    public void TheStrip_TheSpacer_AndTheContent_EachTakeTheirRows()
    {
        var rows = new Rows(new Markup(InfoPane.TabStripMarkup(InfoPane.Title, ["One"], 0)), new Text(" "), new Markup("a\nb\nc"));
        Assert.Equal(5, ScreenPane.MeasureRows(rows, _console, 40));
    }

    [Fact]
    public void TabStripMarkup_TakesTheLabel()
    {
        Assert.Equal("System prompt │ Prompt · Tools ", Markup.Remove(InfoPane.TabStripMarkup("System prompt", ["Prompt", "Tools"], 0)));
    }

    [Theory]
    [InlineData(0, 6, 0, 0, 0)]     // nothing to show
    [InlineData(4, 6, 3, 0, 4)]     // fits: all of it, from the top
    [InlineData(6, 6, 2, 0, 6)]     // exactly fits
    [InlineData(20, 6, 0, 0, 5)]    // cut: one row kept for the more row
    [InlineData(20, 6, 3, 3, 5)]
    [InlineData(20, 6, 99, 15, 5)]  // clamped so the last page is full
    [InlineData(20, 6, -4, 0, 5)]
    [InlineData(20, 1, 2, 2, 1)]    // a one-row window still shows a row
    [InlineData(20, 0, 2, 0, 0)]
    public void Viewport_IsPure(int count, int capacity, int first, int expectedFirst, int expectedShown)
    {
        Assert.Equal((expectedFirst, expectedShown), InfoPane.Viewport(count, capacity, first));
    }

    private static string Numbered(int count) => string.Join("\n", Enumerable.Range(1, count).Select(i => "line" + i));

    /// <summary>The more row pages (2026-10-14, the user's ask): the strip at 100, the spacer 101, lines 1–5 from 102, the more row at 107; its count a page down.</summary>
    [Fact]
    public async Task AClickOnTheMoreRow_PagesDown()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.PushClick(0, 107);                         // no ▲ on the first page: nothing
        input.PushClick(5, 107);                         // the count, the ▼'s side: lines 6–10
        input.Push(Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, [Tab("Long", Numbered(20))], 0, CancellationToken.None);

        Assert.Contains("\nline6\nline7\nline8\nline9\nline10\n" + MenuPane.NoPointer + MenuPane.MoreHint(5, 5, 20) + "\n", Output);
        Assert.Contains("\nline1\n", Output);   // the first page drew before the page down
    }

    /// <summary>
    /// A double-click on a content line (later on 2026-10-15, the user's ask: <c>/webui</c>'s link): the tab's handler told the line's text, the pane
    /// still open; a single click, the strip and the spacer tell nothing; and the tab shown is the one <see cref="InfoPane.LastTab"/> names.
    /// </summary>
    [Fact]
    public async Task ADoubleClickOnALine_TellsTheTab_AndThePaneStays()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<string>();
        input.PushClick(2, 104);                         // line3, once: nothing
        input.PushClick(2, 101);                         // the spacer
        input.PushClick(2, 101);                         // twice: nothing
        input.PushClick(2, 103);                         // line2 ...
        input.PushClick(2, 103);                         // ... twice: told
        input.Push(Keys.Tab, Keys.Escape);               // still open: Tab moves to the second tab, ESC closes

        var info = new InfoPane(pane, keys);
        await info.ShowAsync(InfoPane.Title, [new InfoTab("One", () => new Text(Numbered(5))) { LineDoubleClicked = told.Add }, Tab("Two", "two")], 0, CancellationToken.None);

        Assert.Equal(["line2"], told);
        Assert.Equal(1, info.LastTab);
    }

    /// <summary>The link chord held on a pane (2026-11-01, clickable links and paths): a double-click does what it does without it.</summary>
    [Fact]
    public async Task ADoubleClickWithTheLinkChord_TellsTheTab_AsAPlainOne()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<string>();
        input.PushClick(2, 103, opener: true);
        input.PushClick(2, 103, opener: true);
        input.Push(Keys.Escape);

        var info = new InfoPane(pane, keys);
        await info.ShowAsync(InfoPane.Title, [new InfoTab("One", () => new Text(Numbered(5))) { LineDoubleClicked = told.Add }], 0, CancellationToken.None);

        Assert.Equal(["line2"], told);
    }

    /// <summary>
    /// A chosen line (2026-10-15, the AD gaps plan: a <c>/ad</c> card's row opens its card): a double-click the tab's <see cref="InfoTab.LineChosen"/>
    /// answers true for closes the pane with the line, <see cref="InfoPane.Pressed"/> null; one it answers false for keeps it open and still tells
    /// <see cref="InfoTab.LineDoubleClicked"/>; an ESC after a chosen line names none.
    /// </summary>
    [Fact]
    public async Task AChosenLine_ClosesThePaneWithIt_AFalseOneKeepsIt()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<string>();
        var asked = new List<int>();
        input.PushClick(2, 103);                         // line2 (index 1), twice: answered false, the pane stays
        input.PushClick(2, 103);
        input.PushClick(2, 104);                         // line3 (index 2), twice: chosen
        input.PushClick(2, 104);
        var info = new InfoPane(pane, keys);
        var tab = new InfoTab("One", () => new Text(Numbered(5))) { LineDoubleClicked = told.Add, LineChosen = (i, _) => { asked.Add(i); return i == 2; } };

        await info.ShowAsync(InfoPane.Title, [tab], 0, CancellationToken.None, [new InfoAction("copy", 'c', "copy")]);

        Assert.Equal([1, 2], asked);
        Assert.Equal(["line2"], told);
        Assert.Equal("line3", info.ChosenLine);
        Assert.Null(info.Pressed);
        Assert.False(pane.OverlayOpen);
        pane.Show();
        input.Push(Keys.Escape);
        await info.ShowAsync(InfoPane.Title, [tab], 0, CancellationToken.None);
        Assert.Null(info.ChosenLine);   // cleared at each visit
    }

    /// <summary>
    /// Every plain or shifted letter goes on the find, a button's too, and a button answers Alt+its letter, with a find typed or not (2026-12-09,
    /// Item #11, the user's call: the bare letter pressed and Shift+letter found from 2026-10-15 until then); an Alt+letter no button has types
    /// nothing; and the hint says so.
    /// </summary>
    [Fact]
    public async Task Letters_GoOnTheFind_AltLetterPressesTheButton()
    {
        _console.Profile.Width = 80;
        using var pane = Pane();
        pane.Show();
        var buttons = new InfoAction[] { new("nested", 'n', "nested or direct") };
        _console.Input.PushKey(new ConsoleKeyInfo('N', ConsoleKey.N, shift: true, alt: false, control: false));
        _console.Input.PushKey(Keys.Char('a'));          // the find takes a letter, a button's or not
        _console.Input.PushKey(Keys.Char('n'));
        _console.Input.PushKey(Keys.Alt('q'));           // no button has q: nothing, never typed
        _console.Input.PushKey(Keys.Alt('n'));           // the button, the find still typed
        var info = new InfoPane(pane, Source());

        await info.ShowAsync("/ad", [Tab("One", "Nancy\nAdmin")], 0, CancellationToken.None, buttons);

        Assert.Contains("find: Nan · 1 of 1", Output);
        Assert.DoesNotContain("find: Nanq", Output);
        Assert.Same(buttons[0], info.Pressed);
        Assert.EndsWith("Alt + n nested or direct · type = find · Esc = close", InfoPane.ButtonsHint([('n', "nested or direct")], tabs: false));
    }

    /// <summary>
    /// A pane with its find off for one visit (2026-11-04, self-update: the update panes, where a stray letter must invite nothing): a letter, Shift+letter,
    /// Ctrl+V, a paste and a right-click all do nothing, and the hint names no find. Its buttons and the scroll still answer.
    /// </summary>
    [Fact]
    public async Task WithItsFindOff_TypingPastingAndARightClickDoNothing_TheButtonsAndScrollStillAnswer()
    {
        _console.Profile.Width = 120;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var buttons = new InfoAction[] { new("install", 'i', "install"), new("later", 'l', "later") };
        input.Push(Keys.Char('x'), new ConsoleKeyInfo('X', ConsoleKey.X, shift: true, alt: false, control: false), Keys.Ctrl(ConsoleKey.V));
        input.PushPaste("pasted");
        input.PushClick(5, 103, MouseButton.Right);
        input.Push(Keys.PageDown, Keys.Char('l'));
        var info = new InfoPane(pane, keys, clipboard: () => "clipped");

        await info.ShowAsync("/update", [Tab("Long", Numbered(20))], 0, CancellationToken.None, buttons, noFind: true);

        Assert.Same(buttons[1], info.Pressed);
        Assert.DoesNotContain("find: ", Output);
        Assert.DoesNotContain("type = find", Output);
        Assert.Contains(InfoPane.ButtonsHint([('i', "install"), ('l', "later")], tabs: false, cells: 119, find: false), Output);
        Assert.Contains("\nline6\n", Output);   // the page down
    }

    /// <summary>The option is one visit's: the same pane shown again without it finds as usual.</summary>
    [Fact]
    public async Task TheFindOff_LastsOneVisit()
    {
        _console.Profile.Width = 120;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var buttons = new InfoAction[] { new("later", 'l', "later") };
        var info = new InfoPane(pane, keys);
        input.Push(Keys.Char('x'), Keys.Char('l'));
        await info.ShowAsync("/update", [Tab("One", "alpha")], 0, CancellationToken.None, buttons, noFind: true);
        Assert.DoesNotContain("find: ", Output);

        input.Push(Keys.Char('a'), Keys.Escape, Keys.Escape);
        await info.ShowAsync("/update", [Tab("One", "alpha")], 0, CancellationToken.None, buttons);
        Assert.Contains("find: a", Output);
    }

    /// <summary>A paste and a right-click go onto the find (2026-10-14, the user's call): the first line of each, the matches marked.</summary>
    [Fact]
    public async Task APaste_AndARightClick_GoOntoTheFind()
    {
        _console.Profile.Width = 120;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.PushPaste("al\nignored");                 // the first line: "al"
        input.PushClick(5, 103, MouseButton.Right);      // the clipboard's "pha": "alpha"
        input.Push(Keys.Escape, Keys.Escape);

        await new InfoPane(pane, keys, clipboard: () => "pha").ShowAsync("/sys", [Lines("/sys", "alpha", "beta", "gamma alpha")], 0, CancellationToken.None);

        int al = Output.IndexOf(InfoPane.FindHint("al", 0, 2), StringComparison.Ordinal);
        int alpha = Output.IndexOf(InfoPane.FindHint("alpha", 0, 2), al, StringComparison.Ordinal);
        Assert.True(al > 0 && alpha > al, Output);
        Assert.DoesNotContain("ignored", Output);
    }

    [Fact]
    public async Task ContentTallerThanTheWindow_IsCut_WithTheMoreRow()
    {
        // 12 rows: MaxOverlayRows(12, 0) = 8, minus the strip and the spacer = 6, minus the more row = 5 lines.
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("Long", Numbered(20))], 0, CancellationToken.None);

        Assert.Contains("\nline1\nline2\nline3\nline4\nline5\n" + MenuPane.NoPointer + MenuPane.MoreHint(0, 5, 20) + "\n" + Rule(40) + "\n" + MenuFilter.Fitted(InfoPane.SingleTabHintText, 39) + "\n", Output);   // one tab: nothing to switch (2026-10-04)
        Assert.DoesNotContain("line6", Output);
    }

    [Fact]
    public async Task DownPageDownEndHome_MoveTheWindow_AndUpAtTheTopIsSwallowed()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Up);        // at the top already: no redraw
        _console.Input.PushKey(Keys.Down);      // 2..6
        _console.Input.PushKey(Keys.Char('x')); // swallowed; keeps the PageDown from folding into the Down's move
        _console.Input.PushKey(Keys.PageDown);  // 7..11
        _console.Input.PushKey(Keys.End);       // 16..20
        _console.Input.PushKey(Keys.Down);      // at the end: no redraw
        _console.Input.PushKey(Keys.PageUp);    // 11..15
        _console.Input.PushKey(Keys.Home);      // 1..5
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("Long", Numbered(20))], 0, CancellationToken.None);

        // The content is built once for the visit (2026-10-03): a scroll draws from the lines laid out at the open.
        Assert.Single(_built);
        int a = Output.IndexOf("\nline2\nline3\nline4\nline5\nline6\n", StringComparison.Ordinal);
        int b = Output.IndexOf("\nline7\nline8\nline9\nline10\nline11\n", StringComparison.Ordinal);
        int c = Output.IndexOf("\nline16\nline17\nline18\nline19\nline20\n", StringComparison.Ordinal);
        int d = Output.IndexOf("\nline11\nline12\nline13\nline14\nline15\n", StringComparison.Ordinal);
        int e = Output.LastIndexOf("\nline1\nline2\nline3\nline4\nline5\n", StringComparison.Ordinal);
        Assert.True(0 < a && a < b && b < c && c < d && d < e, Output);
        // The more row stays on every page, the last one included: there it points up alone, at the last five (2026-10-04).
        Assert.Contains("\nline20\n" + MenuPane.NoPointer + MenuPane.MoreHint(15, 5, 20) + "\n", Output);
    }

    [Fact]
    public async Task QueuedScrollKeys_FoldIntoOneMove_DrawnOnce()
    {
        // 2026-10-03, the user's ask: a held arrow in /sys queued presses faster than the pane drew them. The queued run is
        // one move and one draw, a page key in it too; a key that is not a scroll key ends the run.
        using var pane = Pane();
        pane.Show();
        for (int i = 0; i < 5; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.PageDown);   // 5 + 5: 11..15
        _console.Input.PushKey(Keys.Up);         // 10..14
        _console.Input.PushKey(Keys.Char('x'));
        _console.Input.PushKey(Keys.Up);         // after the run: 9..13, its own draw
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("Long", Numbered(20))], 0, CancellationToken.None);

        Assert.Single(_built);
        Assert.DoesNotContain("\nline2\nline3\nline4\nline5\nline6\n", Output);
        Assert.DoesNotContain("\nline11\nline12\nline13\nline14\nline15\n", Output);
        int run = Output.IndexOf("\nline10\nline11\nline12\nline13\nline14\n", StringComparison.Ordinal);
        int after = Output.IndexOf("\nline9\nline10\nline11\nline12\nline13\n", StringComparison.Ordinal);
        Assert.True(0 < run && run < after, Output);
    }

    [Fact]
    public async Task EveryTab_KeepsTheTallestTabsHeight_TheBlankUnderTheContent()
    {
        // 2026-10-01, the user's ask: /help and /usage jumped as one tabbed through them.
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("Short", "brief"), Tab("Tall", Numbered(3))], 0, CancellationToken.None);

        string strip = Titled(InfoPane.Title + " │ Short · Tall ");
        Assert.Contains("\n" + strip + "\n \nbrief\n \n \n" + Rule(40), Output);
        Assert.Contains("\n" + strip + "\n \nline1\nline2\nline3\n" + Rule(40), Output);
    }

    [Fact]
    public async Task MenusMaxHeight_CapsThePane_AndTheContentScrollsInside()
    {
        // Half of 24 rows less the rules and hint: 9 content rows, the strip and the spacer two of them (2026-10-01).
        _console.Profile.Height = 24;
        using var pane = Pane();
        pane.MenuHeight = () => "half-screen";
        pane.Show();
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("Long", Numbered(20))], 0, CancellationToken.None);

        Assert.Contains("\n \nline1\nline2\nline3\nline4\nline5\nline6\n" + MenuPane.NoPointer + MenuPane.MoreHint(0, 6, 20) + "\n" + Rule(40), Output);
        Assert.DoesNotContain("line7", Output);
    }

    [Fact]
    public async Task SwitchingTabs_StartsAtTheTop()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.End);
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("Long", Numbered(20)), Tab("Short", "brief")], 0, CancellationToken.None);

        Assert.Equal(["Long", "Short", "Short"], _built);   // End draws from the lines built at the open (2026-10-03)
        Assert.Contains(Titled(InfoPane.Title + " │ Long · Short ") + "\n \nbrief\n \n \n \n \n \n" + Rule(40) + "\n" + MenuFilter.Fitted(InfoPane.HintText, 39) + "\n", Output);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    [Fact]
    public async Task ABlankLineInTheContent_KeepsItsRow()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("Gap", "a\n\nb")], 0, CancellationToken.None);

        Assert.Contains("\na\n \nb\n" + Rule(40), Output);
    }

    // ── The mouse ───────────────────────────────────────────────────────────

    /// <summary>A pane whose cursor row the geometry reports (the click's frame) over a scripted source that carries clicks.</summary>
    private (ScreenPane Pane, ScriptedInput Input, KeySource Keys) ClickablePane(int cursorTop)
    {
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => cursorTop), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        return (pane, input, new KeySource(input, TimeSpan.FromMilliseconds(1)));
    }

    // ── A long label beside the strip (2026-11-07, the code review) ─────────

    [Fact]
    public void StripLabel_KeepsAShortLabel_AndCutsALongOneToItsCap()
    {
        string[] tasks = ["Ready", "Running", "Disabled", "All", "⟳ refresh", "computer", "folder", "Windows' own: shown"];
        Assert.Equal(InfoPane.Title, InfoPane.StripLabel(InfoPane.Title, ["One", "Two", "Three"], 40));
        Assert.Equal("anything", InfoPane.StripLabel("anything", [], 20));   // nothing to click: never cut

        // Everything up to the last " · " whole, the path keeping its innermost folders.
        string label = @"🗓️ Tasks · DESKTOP-4K2M9QX · \Microsoft\Windows\Customer Experience Improvement Program";
        string cut = InfoPane.StripLabel(label, tasks, 80);
        Assert.StartsWith("🗓️ Tasks · DESKTOP-4K2M9QX · …", cut, StringComparison.Ordinal);
        Assert.EndsWith(" Program", cut, StringComparison.Ordinal);
        Assert.Equal(40, TextCells.Width(cut));          // half the window

        // Too little left after the last " · ": both ends around one "…".
        string plain = new string('a', 30) + new string('z', 30);
        string even = InfoPane.StripLabel(plain, tasks, 60);
        Assert.Equal(1, even.Count(c => c == '…'));
        Assert.StartsWith("a", even, StringComparison.Ordinal);
        Assert.EndsWith("z", even, StringComparison.Ordinal);
        Assert.InRange(TextCells.Width(even), InfoPane.MinLabelCells, 30);
        Assert.InRange(even.IndexOf('…', StringComparison.Ordinal), (TextCells.Width(even) / 2) - 1, (TextCells.Width(even) / 2) + 1);
    }

    public static TheoryData<string> TaskFolders() => [.. StripChecks.TaskFolders];

    /// <summary>
    /// The reproduction's task detail pane (2026-11-07, the code review): a task's path as the label, the seven buttons dead at 80 and 100
    /// columns. At every width the strip is drawn as laid out and every button's click presses it.
    /// </summary>
    [Theory]
    [MemberData(nameof(TaskFolders))]
    public async Task ATaskDetailPane_DrawsAsLaidOut_AndEveryButtonsClickLands_AtEveryWidth(string path)
    {
        InfoAction[] actions = [TasksMenu.CopyAction, TasksMenu.AskAction, TasksMenu.RunAction, TasksMenu.EndAction, TasksMenu.EnableAction, TasksMenu.DisableAction, TasksMenu.HistoryAction];
        string[] titles = [.. actions.Select(a => a.Title)];
        string label = TasksMenu.TitleFor("DESKTOP-4K2M9QX", path);
        foreach (int width in StripChecks.Widths)
        {
            _console.Profile.Width = width;
            var layout = InfoPane.TabStripLayout(label, titles, width);
            StripChecks.DrawnAsLaidOut(InfoPane.TabStripRows(label, actions, [], -1, width), layout, titles, width);
            for (int i = 0; i < actions.Length; i++)
            {
                var (pane, input, keys) = ClickablePane(cursorTop: 100);
                using var _ = pane;
                pane.Show();
                input.PushClick(layout.Places[i].Column + 1, 100 + layout.Places[i].Row);
                input.Push(Keys.Escape);
                var info = new InfoPane(pane, keys);

                await info.ShowAsync(label, [Tab("Consolidator", "the task")], 0, CancellationToken.None, actions);

                Assert.True(ReferenceEquals(actions[i], info.Pressed), $"{width}, {titles[i]}: {info.Pressed?.Title}");
            }
        }
    }

    [Fact]
    public void TabAt_IsPinned()
    {
        // "Help │ One · Two · Three ": the label and its bar, then each title with its one space either side, a dot between.
        string[] titles = ["One", "Two", "Three"];
        Assert.Equal(0, InfoPane.TabAt("Help", titles, 6));
        Assert.Equal(0, InfoPane.TabAt("Help", titles, 10));
        Assert.Equal(1, InfoPane.TabAt("Help", titles, 12));
        Assert.Equal(1, InfoPane.TabAt("Help", titles, 16));
        Assert.Equal(2, InfoPane.TabAt("Help", titles, 18));
        Assert.Equal(2, InfoPane.TabAt("Help", titles, 24));
        Assert.Null(InfoPane.TabAt("Help", titles, 0));     // the label
        Assert.Null(InfoPane.TabAt("Help", titles, 5));     // the bar
        Assert.Null(InfoPane.TabAt("Help", titles, 11));    // the dot between
        Assert.Null(InfoPane.TabAt("Help", titles, 17));
        Assert.Null(InfoPane.TabAt("Help", titles, 25));    // past the end
        Assert.Null(InfoPane.TabAt("Help", titles, -1));
        // A wide title takes its cells, not its characters: "日本" is four cells.
        Assert.Equal(0, InfoPane.TabAt("H", ["日本", "b"], 8));
        Assert.Equal(1, InfoPane.TabAt("H", ["日本", "b"], 11));
        Assert.Null(InfoPane.TabAt("H", ["日本", "b"], 9));
    }

    /// <summary>
    /// A strip wider than the window takes a second row lined up under the first title (2026-09-27): at 28
    /// columns the budget is 24 (the × and its gap kept clear), so "Help │ One · Two " fits and Three moves
    /// down to column 6, Four after it; the label's bar carries on down the later row (2026-10-07).
    /// </summary>
    [Fact]
    public void TabStripLayout_BreaksBetweenTitles_AndLinesTheNextRowUpUnderTheFirstTitle()
    {
        string[] titles = ["One", "Two", "Three", "Four"];
        var (rows, places) = InfoPane.TabStripLayout("Help", titles, 28);
        Assert.Equal(2, rows);
        Assert.Equal([(0, 6), (0, 12), (1, 6), (1, 14)], places);
        Assert.Equal(
            ["Help │ One · Two ", "     │ Three · Four "],
            InfoPane.TabStripRows("Help", titles, 2, 28).Select(Markup.Remove));

        // The tab one is on is underlined on the later row as on the first: no row of its own needed.
        Assert.Contains($"[{Theme.TabActive.ToMarkup()}]Three[/]", InfoPane.TabStripRows("Help", titles, 2, 28)[1]);

        // Wide enough: one row, exactly TabStripMarkup's.
        Assert.Equal(1, InfoPane.TabStripLayout("Help", titles, 80).Rows);
        Assert.Equal([InfoPane.TabStripMarkup("Help", titles, 1)], InfoPane.TabStripRows("Help", titles, 1, 80));

        // The label is counted in cells: a two-cell glyph moves the whole column.
        Assert.Equal((1, 10), InfoPane.TabStripLayout("🛠️ Tools", titles, 28).Places[2]);

        // A title too wide for any row sits alone on its own row, never on an empty one before it.
        var lone = InfoPane.TabStripLayout("H", ["a", "much too long for this", "b"], 20);
        Assert.Equal([(0, 3), (1, 3), (2, 3)], lone.Places);
    }

    /// <summary>A badge hugs its title (2026-10-07): its own colour, never underlined, counted in the title's cells and its click span.</summary>
    [Fact]
    public void ABadge_HugsItsTitle_AndCountsInTheLayoutAndTheClick()
    {
        string[] titles = ["One", "Two"];
        string?[] badges = ["³", null];
        string strip = InfoPane.TabStripMarkup("Help", titles, 0, badges);
        Assert.Equal("Help │ One³ · Two ", Markup.Remove(strip));
        Assert.Contains($"[{Theme.TabActive.ToMarkup()}]One[/][{Theme.TabBadge.ToMarkup()}]³[/] ", strip);

        // "Help │ One³ · Two ": One's span is 6..11 with its badge, the dot 12, Two 13..17.
        Assert.Equal([(0, 6), (0, 13)], InfoPane.TabStripLayout("Help", titles, 80, badges).Places);
        Assert.Equal(0, InfoPane.TabAt("Help", titles, 80, 11, 0, badges));
        Assert.Null(InfoPane.TabAt("Help", titles, 80, 12, 0, badges));
        Assert.Equal(1, InfoPane.TabAt("Help", titles, 80, 13, 0, badges));

        // An empty badge is none.
        Assert.Equal(InfoPane.TabStripMarkup("Help", titles, 0), InfoPane.TabStripMarkup("Help", titles, 0, ["", null]));

        // A menu page's tabs carry theirs.
        var page = MenuPage.Tabbed("Help", [new MenuTab("One", ["a"]) { Badge = "³" }, new MenuTab("Two", ["b"])], 0, "keys");
        Assert.Equal(strip, MenuPane.TopMarkup(page));
    }

    /// <summary>
    /// The second strip (2026-10-10, <c>/tools</c>' Database and Media): under "Help │ …" its titles start two cells past the first
    /// strip's (the hook " ↳" at 6–7), so at 28 columns (a budget of 24) Alpha is 8–14, the dot 15, Beta 16–21, and Gamma wraps to 8.
    /// </summary>
    [Fact]
    public void TheSubStrip_HangsUnderTheFirstTitle_ItsHookFirst_AndWrapsAsTheStripDoes()
    {
        string[] titles = ["Alpha", "Beta", "Gamma", "Delta"];
        var (rows, places) = InfoPane.SubStripLayout("Help", titles, 28);
        Assert.Equal(2, rows);
        Assert.Equal([(0, 8), (0, 16), (1, 8), (1, 16)], places);
        Assert.Equal(["     │ ↳ Alpha · Beta ", "     │   Gamma · Delta "], InfoPane.SubStripRows("Help", titles, 2, 28).Select(Markup.Remove));
        Assert.Contains($"[{Theme.TabActive.ToMarkup()}]Gamma[/]", InfoPane.SubStripRows("Help", titles, 2, 28)[1]);
        Assert.Equal(["     │ ↳ Alpha · Beta · Gamma · Delta "], InfoPane.SubStripRows("Help", titles, 0, 80).Select(Markup.Remove));

        Assert.Equal(0, InfoPane.SubTabAt("Help", titles, 28, 8, 0));
        Assert.Equal(0, InfoPane.SubTabAt("Help", titles, 28, 14, 0));
        Assert.Null(InfoPane.SubTabAt("Help", titles, 28, 15, 0));     // the dot
        Assert.Equal(1, InfoPane.SubTabAt("Help", titles, 28, 16, 0));
        Assert.Null(InfoPane.SubTabAt("Help", titles, 28, 7, 0));      // the hook
        Assert.Equal(3, InfoPane.SubTabAt("Help", titles, 28, 16, 1));
        Assert.Null(InfoPane.SubTabAt("Help", titles, 28, 9, 2));      // no third row

        // A badge counts in its title's cells, as on the first strip.
        Assert.Equal([(0, 8), (0, 15)], InfoPane.SubStripLayout("Help", ["SQL", "MySQL"], 80, ["²", null]).Places);
    }

    /// <summary>
    /// Titles whose switch is off (2026-10-16, <c>/tools</c>' dim tabs): <see cref="Theme.TabOff"/>, dim and italic, the one on show
    /// <see cref="Theme.TabActiveOff"/>; the others as ever, the text and the layout unchanged, and no set drawing byte for byte as before.
    /// </summary>
    [Fact]
    public void OffTitles_AreDimAndItalic_OnBothStrips_AndMoveNothing()
    {
        string[] titles = ["Alpha", "Beta", "Gamma", "Delta"];
        var off = new HashSet<int> { 1, 2 };
        Assert.Contains("italic", Theme.TabOff.ToMarkup());
        Assert.Contains("italic", Theme.TabActiveOff.ToMarkup());
        Assert.Contains("underline", Theme.TabActiveOff.ToMarkup());

        foreach (var draw in new Func<IReadOnlySet<int>?, IReadOnlyList<string>>[]
        {
            o => InfoPane.SubStripRows("Help", titles, 2, 28, null, o),
            o => InfoPane.TabStripRows("Help", titles, 2, 28, null, o),
        })
        {
            var plain = draw(null);
            var dimmed = draw(off);
            Assert.Equal(plain, draw(new HashSet<int>()));
            Assert.Equal(plain.Select(Markup.Remove), dimmed.Select(Markup.Remove));
            string all = string.Concat(dimmed);
            Assert.Contains($"[{Theme.TabIdle.ToMarkup()}]Alpha[/]", all);
            Assert.Contains($"[{Theme.TabOff.ToMarkup()}]Beta[/]", all);
            Assert.Contains($"[{Theme.TabActiveOff.ToMarkup()}]Gamma[/]", all);
            Assert.Contains($"[{Theme.TabIdle.ToMarkup()}]Delta[/]", all);
            Assert.Contains($"[{Theme.TabActive.ToMarkup()}]Gamma[/]", string.Concat(plain));
        }
    }

    [Fact]
    public void TabAt_OnALaterRow_HitsTheTitleThere_AndMissesTheIndent()
    {
        string[] titles = ["One", "Two", "Three", "Four"];
        Assert.Equal(2, InfoPane.TabAt("Help", titles, 28, 6, 1));
        Assert.Equal(2, InfoPane.TabAt("Help", titles, 28, 12, 1));
        Assert.Equal(3, InfoPane.TabAt("Help", titles, 28, 14, 1));
        Assert.Null(InfoPane.TabAt("Help", titles, 28, 3, 1));      // the indent under the label
        Assert.Null(InfoPane.TabAt("Help", titles, 28, 5, 1));      // the bar carried down
        Assert.Null(InfoPane.TabAt("Help", titles, 28, 6, 2));      // no third row
        Assert.Equal(0, InfoPane.TabAt("Help", titles, 28, 6, 0));  // One, above Three
        Assert.Null(InfoPane.TabAt("Help", titles, 28, 20, 0));     // where Three was on one row
    }

    // ── A tab's toggle (2026-10-12, /help's Keys tab's key check) ──────────────

    private InfoTab Toggled(string title, string content) =>
        Tab(title, content) with
        {
            Toggle = new InfoToggle("chk", 'k', "check", () =>
            {
                _built.Add("chk");
                return new Markup("checked");
            }),
        };

    [Fact]
    public void AToggle_FollowsTheTitlesAfterABar_LitWhileOn_AndItsHintIsPinned()
    {
        // "Help │ One · Two │ chk ": the toggle laid out as one more title, a bar where the dot would be.
        Assert.Equal(["Help │ One · Two │ chk "], InfoPane.TabStripRows("Help", ["One", "Two"], 1, 80, ("chk", false)).Select(Markup.Remove));
        Assert.Contains($" [{Theme.TabIdle.ToMarkup()}]chk[/] ", InfoPane.TabStripRows("Help", ["One", "Two"], 1, 80, ("chk", false))[0]);
        Assert.Contains($" [{Theme.TabLit.ToMarkup()}]chk[/] ", InfoPane.TabStripRows("Help", ["One", "Two"], 1, 80, ("chk", true))[0]);
        Assert.Contains($"[{Theme.TabActive.ToMarkup()}]Two[/]", InfoPane.TabStripRows("Help", ["One", "Two"], 1, 80, ("chk", true))[0]);
        Assert.Equal(2, InfoPane.TabAt("Help", ["One", "Two", "chk"], 80, 18, 0));
        Assert.Null(InfoPane.TabAt("Help", ["One", "Two", "chk"], 80, 17, 0));   // the bar
        Assert.Equal("↑/↓ PgUp/PgDn = scroll · ←/→ = tabs · Alt + k key check · type = find · Esc = close", InfoPane.ToggleHint('k', "key check"));   // Alt since 2026-12-09
        Assert.Equal("↑/↓ PgUp/PgDn = scroll · Alt + k key check · type = find · Esc = close", InfoPane.ToggleHint('k', "key check", tabs: false));
    }

    /// <summary>A tab's toggle and the pane's actions: the hint names the toggle first, as the strip draws it (2026-12-07, review #38).</summary>
    [Fact]
    public async Task AToggle_BesideThePanesActions_LeadsTheHint_AsInTheStrip()
    {
        _console.Profile.Width = 160;
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("One", "first"), Toggled("Two", "second")], 1, CancellationToken.None,
            [new InfoAction("copy", 'c', "copy")]);

        Assert.Contains(InfoPane.ButtonsHint([('k', "check"), ('c', "copy")], cells: 159), Output);
        Assert.DoesNotContain("c = copy · k = check", Output);
    }

    [Fact]
    public async Task AToggle_ItsKeySwapsTheContent_TheTabKeepsItOn_AndAgainSwapsBack()
    {
        _console.Profile.Width = 60;
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Alt('k'));    // on: the toggle's content (Alt since 2026-12-09, Item #11)
        _console.Input.PushKey(Keys.Left);        // One: no toggle, the plain hint
        _console.Input.PushKey(Keys.Right);       // Two again: still on, built afresh
        _console.Input.PushKey(Keys.Alt('k'));    // off: Two's own
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Tab("One", "first"), Toggled("Two", "second")], 1, CancellationToken.None);

        Assert.Equal(["Two", "One", "chk", "One", "chk", "Two"], _built);   // the open measures One, never the toggle
        Assert.Contains(Titled(InfoPane.Title + " │ One · Two │ chk ", 60), Output);
        Assert.Contains("\nchecked\n", Output);
        Assert.Contains(MenuFilter.Fitted(InfoPane.ToggleHint('k', "check", cells: 59), 59), Output);   // the scroll lead left out at 60 columns
        Assert.Contains(MenuFilter.Fitted(InfoPane.HintText, 59), Output);
        Assert.False(pane.OverlayOpen);
    }

    [Fact]
    public async Task AToggle_AClickOnItsTitleSwapsTheContent_AndUnderAFindItsKeyIsTyped()
    {
        _console.Profile.Width = 60;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        int column = InfoPane.TabStripLayout(InfoPane.Title, ["One", "Two", "chk"], 60).Places[2].Column;
        input.PushClick(column + 1, 100);                // the toggle: on
        input.Push(Keys.Char('x'), Keys.Char('k'));      // a find under way: the k is the find's
        input.Push(Keys.Escape, Keys.Escape);            // the find cleared, then the pane closed

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, [Tab("One", "first"), Toggled("Two", "second")], 1, CancellationToken.None);

        Assert.Equal(["Two", "One", "chk"], _built);
        Assert.Contains("\nchecked\n", Output);
        Assert.Contains(InfoPane.FindHint("xk", 0, 0), Output);
    }

    // ── The pane's buttons (2026-10-14, /webui's enabled │ lan) ──────────────

    private static readonly InfoAction[] Buttons = [new("enabled", 'e', "on/off") { Lit = true }, new("lan", 'r', "lan/local")];

    [Fact]
    public void Buttons_FollowTheTabs_ABarBeforeEach_TheLitOneLit_AndTheHintNamesTheirKeys()
    {
        // "Help │ One · Two │ enabled │ lan ": the tabs first, then the buttons, a bar before each (2026-12-06, the user's ask; the buttons led until then).
        Assert.Equal(["Help │ One · Two │ enabled │ lan "], InfoPane.TabStripRows("Help", Buttons, ["One", "Two"], 1, 80).Select(Markup.Remove));
        Assert.Equal(["Help │ enabled │ lan "], InfoPane.TabStripRows("Help", Buttons, [], -1, 80).Select(Markup.Remove));   // a pane of one tab: the buttons alone
        string row = InfoPane.TabStripRows("Help", Buttons, ["One", "Two"], 1, 80)[0];
        Assert.Contains($" [{Theme.TabLit.ToMarkup()}]enabled[/] ", row);
        Assert.Contains($" [{Theme.TabIdle.ToMarkup()}]lan[/] ", row);
        Assert.Contains($" [{Theme.TabActive.ToMarkup()}]Two[/] ", row);
        var places = InfoPane.TabStripLayout("Help", ["One", "Two", "enabled", "lan"], 80).Places;
        Assert.Equal(2, InfoPane.TabAt("Help", ["One", "Two", "enabled", "lan"], 80, places[2].Column, 0));   // a click's hit: the buttons' indexes after the tabs'
        Assert.Equal(3, InfoPane.TabAt("Help", ["One", "Two", "enabled", "lan"], 80, places[3].Column + 1, 0));
        Assert.Equal("↑/↓ PgUp/PgDn = scroll · ←/→ = tabs · Alt + e on/off · r lan/local · type = find · Esc = close", InfoPane.ButtonsHint([('e', "on/off"), ('r', "lan/local")]));
        Assert.Equal(InfoPane.ToggleHint('k', "key check", tabs: false), InfoPane.ButtonsHint([('k', "key check")], tabs: false));
    }

    /// <summary>
    /// A hint wider than the room given leaves out its scroll lead (2026-10-16, the user's ask: every hint fits a 120-column window);
    /// one that fits keeps it, and no room given keeps it always.
    /// </summary>
    [Fact]
    public void ButtonsHint_PastItsRoom_LeavesOutTheScrollLead()
    {
        (char, string)[] buttons = [('e', "on/off"), ('r', "lan/local")];
        string full = InfoPane.ButtonsHint(buttons);
        Assert.StartsWith(InfoPane.ScrollLead, full);
        Assert.Equal(full, InfoPane.ButtonsHint(buttons, cells: TextCells.Width(full)));
        Assert.Equal(full[InfoPane.ScrollLead.Length..], InfoPane.ButtonsHint(buttons, cells: TextCells.Width(full) - 1));
        Assert.Equal(full[InfoPane.ScrollLead.Length..], InfoPane.ButtonsHint(buttons, cells: 10));   // never cut further: the bar's Fit does that
        Assert.Equal(InfoPane.ButtonsHint([('k', "key check")], cells: 30), InfoPane.ToggleHint('k', "key check", cells: 30));
    }

    private static readonly InfoAction[] WideButtons = [new("enabled", 'e', "switch the server on or off for everyone"), new("lan", 'r', "lan or local, the reach")];

    /// <summary>The pane gives its hint the window's width less one: at 120 columns a wide one loses its scroll lead, at 240 it keeps it.</summary>
    [Theory]
    [InlineData(120, false)]
    [InlineData(240, true)]
    public async Task AButtonPanesHint_FitsItsWindow(int columns, bool lead)
    {
        _console.Profile.Width = columns;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var info = new InfoPane(pane, keys);
        input.Push(Keys.Escape);

        await info.ShowAsync(InfoPane.Title, [Tab("One", "first"), Tab("Two", "second")], 0, CancellationToken.None, WideButtons);

        string full = InfoPane.ButtonsHint([.. WideButtons.Select(b => (b.Key, b.Word))]);
        Assert.True(TextCells.Width(full) > 119 && TextCells.Width(full) - InfoPane.ScrollLead.Length <= 119);   // the case under test
        Assert.Equal(lead, Output.Contains(full, StringComparison.Ordinal));
        Assert.Contains(full[InfoPane.ScrollLead.Length..], Output);
    }

    /// <summary>A button's key closes the pane and names it; a click on its title does the same; a plain close names nothing.</summary>
    [Fact]
    public async Task AButton_ItsKey_OrAClick_ClosesThePane_AndPressedNamesIt()
    {
        _console.Profile.Width = 60;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var info = new InfoPane(pane, keys);
        input.Push(Keys.Alt('R'));   // either case, with Alt (2026-12-09, Item #11)

        await info.ShowAsync(InfoPane.Title, [Tab("One", "first"), Tab("Two", "second")], 0, CancellationToken.None, Buttons);

        Assert.Same(Buttons[1], info.Pressed);
        Assert.False(pane.OverlayOpen);
        Assert.Contains(MenuFilter.Fitted(InfoPane.ButtonsHint([('e', "on/off"), ('r', "lan/local")], cells: 59), 59), Output);

        pane.Show();
        int column = InfoPane.TabStripLayout(InfoPane.Title, ["One", "Two", "enabled", "lan"], 60).Places[2].Column;
        input.PushClick(column + 1, 100);
        await info.ShowAsync(InfoPane.Title, [Tab("One", "first"), Tab("Two", "second")], 0, CancellationToken.None, Buttons);
        Assert.Same(Buttons[0], info.Pressed);

        pane.Show();
        input.Push(Keys.Escape);
        await info.ShowAsync(InfoPane.Title, [Tab("One", "first"), Tab("Two", "second")], 0, CancellationToken.None, Buttons);
        Assert.Null(info.Pressed);
    }

    /// <summary>Under a find a button's key is typed into it, as a toggle's is.</summary>
    [Fact]
    public async Task AButtonsKey_UnderAFind_IsTyped()
    {
        _console.Profile.Width = 60;
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Char('x'));
        _console.Input.PushKey(Keys.Char('e'));
        _console.Input.PushKey(Keys.Escape);
        _console.Input.PushKey(Keys.Escape);
        var info = new InfoPane(pane, Source());

        await info.ShowAsync(InfoPane.Title, [Tab("One", "first")], 0, CancellationToken.None, Buttons);

        Assert.Null(info.Pressed);
        Assert.Contains(InfoPane.FindHint("xe", 0, 0), Output);
    }

    /// <summary>At 30 columns the strip is two rows (buffer 100 and 101), the spacer 102, the content from 103; a click on the second row's title switches to it.</summary>
    [Fact]
    public async Task AStripOnTwoRows_DrawsTheSecondUnderTheFirstTitle_AndAClickThereSwitches()
    {
        _console.Profile.Width = 30;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.PushClick(11, 101);                        // "Three" on the second row
        input.Push(Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, [Tab("One", "first"), Tab("Two", "second"), Tab("Three", "third"), Tab("Four", "fourth")], 0, CancellationToken.None);

        Assert.Equal(["One", "Two", "Three", "Four", "Three"], _built);
        Assert.Contains("\n" + Titled(InfoPane.Title + " │ One · Two ", 30) + "\n        │ Three · Four \n \nthird\n" + Rule(30), Output);
    }

    /// <summary>The overlay's first row is the cursor's (buffer row 100): the strip 100, the spacer 101, the content from 102.</summary>
    [Fact]
    public async Task AClickOnATabTitle_SwitchesToIt_AndStartsAtTheTop()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.Push(Keys.Right, Keys.End);                // Two, scrolled to its end
        input.PushClick(25, 100);                        // "Three" on the strip
        input.PushClick(25, 100);                        // again: the active tab, nothing to draw
        input.PushClick(10, 100);                        // "One"
        input.Push(Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, [Tab("One", "first"), Tab("Two", Numbered(20)), Tab("Three", "third")], 0, CancellationToken.None);

        Assert.Equal(["One", "Two", "Three", "Two", "Three", "One"], _built);   // End draws from Two's lines (2026-10-03)
        Assert.Contains("\n" + Titled(InfoPane.Title + " │ One · Two · Three ") + "\n \nthird\n \n \n \n \n \n" + Rule(40), Output);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    /// <summary>The × at the strip's right edge (columns 37–39 at width 40) closes the pane like ESC (2026-09-18); a click left of it is nothing.</summary>
    [Fact]
    public async Task AClickOnTheCloseGlyph_ClosesThePane_LikeEsc()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.PushClick(36, 100);                        // the padding: nothing
        input.PushClick(38, 100);                        // the glyph
        input.Push(Keys.Escape);                         // never read

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, [Tab("One", "first"), Tab("Two", "second")], 0, CancellationToken.None);

        Assert.Equal(["One", "Two"], _built);
        Assert.False(pane.OverlayOpen);
        Assert.True(input.IsAvailable);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    /// <summary>Two left clicks off the pane — the transcript, then the hint row — within the interval close it like ESC (later on 2026-09-18); one alone, or one around a key, is nothing.</summary>
    [Fact]
    public async Task TwoClicksOffThePane_CloseIt_LikeEsc()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.PushClick(5, 50);                          // the transcript: a first
        input.Push(Keys.Right);                          // a key ends the pair (Two)
        input.PushClick(5, 50);                          // a first again
        input.PushClick(20, 104);                        // the hint row (strip, spacer, "second" at 100–102, the rule at 103): another part (later on 2026-09-21), no pair
        input.PushClick(20, 104);                        // the hint row again: the pair
        input.Push(Keys.Escape);                         // never read

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, [Tab("One", "first"), Tab("Two", "second")], 0, CancellationToken.None);

        Assert.Equal(["One", "Two", "Two"], _built);
        Assert.False(pane.OverlayOpen);
        Assert.False(pane.Dismissed);
        Assert.True(input.IsAvailable);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    [Fact]
    public async Task AClickOffTheTitles_ARightClick_ADrag_ChangeNothing()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.PushClick(1, 100);                         // the label
        input.PushClick(11, 100);                        // the gap between One and Two
        input.PushClick(14, 101);                        // the spacer
        input.PushClick(14, 102);                        // the content
        input.PushClick(14, 99);                         // the upper rule
        input.PushClick(14, 100, MouseButton.Right);     // a right click on "Two"
        input.PushDrag(14, 100);                         // a drag over "Two"
        input.Push(Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);

        // One draw (the open), nothing redrawn for any of the seven events.
        Assert.Equal(["One", "Two", "Three"], _built);
    }

    /// <summary>A notch is three lines (<see cref="InfoPane.WheelLines"/>), clamped like the keys; the no-op notches do not redraw.</summary>
    [Fact]
    public async Task TheWheel_ScrollsThreeLinesANotch_ClampedAtBothEnds()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.PushWheel(1);         // at the top already: no redraw
        input.PushWheel(-1);        // 4..8
        input.PushWheel(-2, 30, 50); // two notches, anywhere on the screen: 10..14
        input.PushWheel(-5);        // clamped at the end: 16..20
        input.PushWheel(-1);        // at the end: no redraw
        input.PushWheel(1);         // 13..17
        input.PushWheel(9);         // clamped at the top: 1..5
        input.Push(Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, [Tab("Long", Numbered(20))], 0, CancellationToken.None);

        Assert.Single(_built);   // built at the open; every notch draws from those lines (2026-10-03)
        int a = Output.IndexOf("\nline4\nline5\nline6\nline7\nline8\n", StringComparison.Ordinal);
        int b = Output.IndexOf("\nline10\nline11\nline12\nline13\nline14\n", StringComparison.Ordinal);
        int c = Output.IndexOf("\nline16\nline17\nline18\nline19\nline20\n", StringComparison.Ordinal);
        int d = Output.IndexOf("\nline13\nline14\nline15\nline16\nline17\n", StringComparison.Ordinal);
        int e = Output.LastIndexOf("\nline1\nline2\nline3\nline4\nline5\n", StringComparison.Ordinal);
        Assert.True(0 < a && a < b && b < c && c < d && d < e, Output);
    }

    [Fact]
    public async Task TheMouse_IsTakenForTheVisit_AndHandedBackOnClose()
    {
        var owned = new List<bool>();
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source(), owned.Add).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);
        Assert.Equal([true, false], owned);

        // The drained keyboard closes the pane too, and hands the mouse back the same way.
        await new InfoPane(pane, Source(), owned.Add).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);
        Assert.Equal([true, false, true, false], owned);

        // Without the pane nothing is shown and nothing taken.
        using var none = Pane(geometry: false);
        await new InfoPane(none, Source(), owned.Add).ShowAsync(InfoPane.Title, Tabs(), 0, CancellationToken.None);
        Assert.Equal([true, false, true, false], owned);
    }

    /// <summary>A tab of laid-out lines for the find tests: one per string.</summary>
    private InfoTab Lines(string title, params string[] lines) => new(title, () =>
    {
        _built.Add(title);
        return new Text(string.Join("\n", lines));
    });

    /// <summary>
    /// Typing finds (2026-10-07, the user's ask, phase 4 of the UI round): the hint row is the find's, which match of how many;
    /// Enter goes to the next, Shift+Enter back, both wrapping; the first ESC clears the find and the hint, the next closes.
    /// </summary>
    [Fact]
    public async Task Typing_Finds_EnterAndShiftEnterMove_AndTheFirstEscClears()
    {
        _console.Profile.Width = 120;
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Char('A'));                    // case ignored
        _console.Input.PushKey(Keys.Char('l'));
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Enter);                        // wraps to the first
        _console.Input.PushKey(Keys.Shift(ConsoleKey.Enter));      // back: wraps to the last
        _console.Input.PushKey(Keys.Escape);                       // clears
        _console.Input.PushKey(Keys.Escape);                       // closes

        await new InfoPane(pane, Source()).ShowAsync("/sys", [Lines("/sys", "alpha", "beta", "gamma alpha")], 0, CancellationToken.None);

        int one = Output.IndexOf(InfoPane.FindHint("Al", 0, 2), StringComparison.Ordinal);
        int two = Output.IndexOf(InfoPane.FindHint("Al", 1, 2), one, StringComparison.Ordinal);
        int wrapped = Output.IndexOf(InfoPane.FindHint("Al", 0, 2), two, StringComparison.Ordinal);
        int back = Output.IndexOf(InfoPane.FindHint("Al", 1, 2), wrapped, StringComparison.Ordinal);
        int cleared = Output.IndexOf(InfoPane.SingleTabHintText, back, StringComparison.Ordinal);
        Assert.True(one > 0 && two > one && wrapped > two && back > wrapped && cleared > back, Output);
        Assert.False(pane.OverlayOpen);
        Assert.Single(_built);   // the find redraws from the laid-out lines, never building the tab again
    }

    [Fact]
    public async Task NoMatch_SaysSo_AndBackspaceErases()
    {
        _console.Profile.Width = 120;
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Char('b'));
        _console.Input.PushKey(Keys.Char('z'));
        _console.Input.PushKey(Keys.Backspace);
        _console.Input.PushKey(Keys.Backspace);
        _console.Input.PushKey(Keys.Backspace);                    // nothing left to erase: nothing
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync("/sys", [Lines("/sys", "alpha", "beta")], 0, CancellationToken.None);

        int none = Output.IndexOf(InfoPane.FindHint("bz", 0, 0), StringComparison.Ordinal);
        int erased = Output.IndexOf(InfoPane.FindHint("b", 0, 1), none, StringComparison.Ordinal);
        Assert.True(none > 0 && erased > none, Output);
        Assert.Equal("find: bz · no match · Backspace = erase · Esc = clear", InfoPane.FindHint("bz", 0, 0));
        Assert.Equal($"find: b · 1 of 1 · Enter = next · {InfoPane.FindBack} = back · Esc = clear", InfoPane.FindHint("b", 0, 1));
        Assert.True(Output.IndexOf(InfoPane.SingleTabHintText, erased, StringComparison.Ordinal) > erased, Output);   // all erased: the pane's own hint
        Assert.False(pane.OverlayOpen);
    }

    /// <summary>A match below the view scrolls into it, a third of the way down; F3 is Enter.</summary>
    [Fact]
    public async Task AMatchOutOfView_ScrollsIntoIt()
    {
        _console.Profile.Width = 120;
        var lines = Enumerable.Range(1, 40).Select(i => "row " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        using var pane = Pane();
        pane.Show();
        foreach (char c in "row 3")
        {
            _console.Input.PushKey(Keys.Char(c));
        }

        _console.Input.PushKey(Keys.Key(ConsoleKey.F3));             // row 3 → row 30 (row 31… are matches too)
        _console.Input.PushKey(Keys.Escape);
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync("/sys", [Lines("/sys", lines)], 0, CancellationToken.None);

        Assert.Contains(InfoPane.FindHint("row 3", 1, 11), Output);   // row 3 and rows 30 to 39
        Assert.Contains("\nrow 30\n", Output);
        Assert.DoesNotContain("\nrow 40\n", Output);                  // the view moved, not to the end
    }

    /// <summary>A tab switch keeps the find and looks again in the new tab.</summary>
    [Fact]
    public async Task ATabSwitch_KeepsTheFind_AndCountsTheNewTab()
    {
        _console.Profile.Width = 120;
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Char('a'));
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Escape);
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync(InfoPane.Title, [Lines("One", "a"), Lines("Two", "a a", "b", "a")], 0, CancellationToken.None);

        int first = Output.IndexOf(InfoPane.FindHint("a", 0, 1), StringComparison.Ordinal);
        Assert.True(first > 0 && Output.IndexOf(InfoPane.FindHint("a", 0, 3), first, StringComparison.Ordinal) > first, Output);
    }

    [Fact]
    public void TextFind_FindsEveryPlace_IgnoringCase_AndMarksThem()
    {
        var plain = new Style(Color.Red);
        IReadOnlyList<Segment> line = [new Segment("an ", plain), new Segment("Answer", plain)];
        var hits = TextFind.Matches([line, [new Segment("none")]], "an");

        Assert.Equal([new TextFind.Hit(0, 0), new TextFind.Hit(0, 3)], hits);
        Assert.Equal("an Answer", TextFind.LineText(line));
        Assert.Empty(TextFind.Matches([line], ""));

        // Each stretch marked, the segment it cuts split; the current one in the selection's colours, the others the text's own over the find's fill.
        var marked = TextFind.Mark(line, [0, 3], 2, current: 3);
        Assert.Equal(["an", " ", "An", "swer"], marked.Select(segment => segment.Text));
        Assert.Equal(plain.Combine(Theme.FindMatch), marked[0].Style);
        Assert.Equal(plain, marked[1].Style);
        Assert.Equal(Theme.FindCurrent, marked[2].Style);
        Assert.Equal(plain, marked[3].Style);
        Assert.Same(line, TextFind.Mark(line, [], 2, -1));
    }

    /// <summary>
    /// Opened over a menu (2026-10-14, the user's ask: a command's details over its approval, a menu's): the pane held at the menu's
    /// height while it shows, and on ESC the menu handed back as it was, with no input line between — the pane never closed.
    /// </summary>
    [Fact]
    public async Task OverAMenu_IsHeldAtItsHeight_AndEscHandsTheMenuBack()
    {
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Rows(Enumerable.Range(0, 6).Select(i => new Markup("menu " + i))), "menu keys", close: true);
        int menu = pane.DrawnRows;
        int closes = Count(Output, "\n› \n");
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync("/details", [Tab("/details", "first")], 0, CancellationToken.None);

        Assert.Contains(Titled("/details") + "\n \nfirst\n\n\n\n" + Rule(40), Output);   // three rows held blank under it
        Assert.True(pane.OverlayOpen);
        Assert.Equal(menu, pane.DrawnRows);
        Assert.Equal(closes, Count(Output, "\n› \n"));   // the input line never came between
        Assert.EndsWith("menu 5\n" + Rule(40) + "\nmenu keys", Output);
    }

    /// <summary>Taller than the menu it opened over (the user's pick, 2026-10-14): it grows the pane, and ESC gives the menu its own height back.</summary>
    [Fact]
    public async Task OverAShorterMenu_GrowsThePane_AndEscGivesTheHeightBack()
    {
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Markup("Deny"), "approval keys", close: true);
        int approval = pane.DrawnRows;
        _console.Input.PushKey(Keys.Escape);

        await new InfoPane(pane, Source()).ShowAsync("/details", [Tab("/details", "first\nsecond\nthird")], 0, CancellationToken.None);

        Assert.Contains("\nthird\n" + Rule(40), Output);
        Assert.Equal(approval, pane.DrawnRows);
        Assert.EndsWith("Deny" + new string(' ', 40 - 2 - 4) + ScreenPane.CloseGlyph + "\n" + Rule(40) + "\napproval keys", Output);
    }

    /// <summary>
    /// A double-click off the pane while the approval's details are up (2026-10-14): the details go, the question stays unanswered —
    /// never the approval's ESC, which is Deny — and its next pick is the one that counts.
    /// </summary>
    [Fact]
    public async Task ADoubleClickOffTheApprovalsDetails_ClosesThemAlone_TheQuestionStillUnanswered()
    {
        using var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        pane.Show();
        var input = new ScriptedInput();
        var keys = new KeySource(input, TimeSpan.FromMilliseconds(1));
        var info = new InfoPane(pane, keys);
        var approval = new NeonSidekick.App.CommandApprovalMenu(new MenuPane(pane, keys),
            (label, lines, ct) => info.ShowAsync(label, [new InfoTab(label, () => new Text(string.Join('\n', lines)))], 0, ct));
        input.Push(Keys.Char(NeonSidekick.Shell.ShellText.ViewKey));   // the whole command
        input.PushClick(5, 50).PushClick(5, 50);                        // two clicks on the transcript, off the details
        input.Push(Keys.Down, Keys.Enter);                              // Allow once

        var choice = await approval.AskAsync(new NeonSidekick.Shell.CommandRequest("run_command", "dir", ["dir"]), CancellationToken.None);

        Assert.Equal(NeonSidekick.Shell.CommandChoice.Once, choice);
        Assert.False(pane.Dismissed);
        Assert.False(pane.OverlayOpen);
    }

    private static int Count(string text, string part)
    {
        int count = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// A resize with the pane open (2026-11-02, review P7-3: laid out again only on a key, so it kept the old width's lines and hit tests
    /// until one came): the tick's <see cref="InputEvent.Resize"/> wakes the pane's read and the pane is laid out at the new width.
    /// </summary>
    [Fact]
    public async Task AResize_LaysTheOpenPaneOut_WithNoKey()
    {
        using var pane = Pane();
        pane.Show();
        var input = new ScriptedInput();
        var keys = new KeySource(input, TimeSpan.FromMilliseconds(1)) { Mirror = pane };
        pane.OverlayResized = () => keys.Post(new InputEvent.Resize());
        int waits = 0;
        int mark = 0;
        input.OnWait = () =>
        {
            if (++waits == 1)
            {
                mark = Output.Length;
                _console.Profile.Width = 30;
                _time.Advance(ScreenPane.Tick);   // the rebuild, then the post: this read wakes
            }
            else
            {
                input.Push(Keys.Escape);
            }
        };

        await new InfoPane(pane, keys).ShowAsync("/screen list", [Tab("/screen list", "Monitors:")], 0, CancellationToken.None);

        Assert.Equal(2, waits);
        Assert.Contains(Titled("/screen list", 30) + "\n \nMonitors:\n" + Rule(30), Output[mark..]);
    }

    // ── A row cursor (2026-11-27, /usage › Context's rows) ───────────────────

    /// <summary>A tab whose lines 1–3 (of five) are stops, telling each key it gets and answering Close to Enter.</summary>
    private static InfoTab StopsTab(List<(int Stop, InfoStopKey Key)> told, string content = "  head\n  row1\n  row2\n  row3\n  tail", IReadOnlyList<int>? stops = null) =>
        new("Rows", () => new Text(content))
        {
            Stops = () => stops ?? [1, 2, 3],
            StopKey = (stop, key) =>
            {
                told.Add((stop, key));
                return Task.FromResult(key == InfoStopKey.Enter ? InfoStopResult.Close : InfoStopResult.Stay);
            },
        };

    /// <summary>A tab's StopKeys (2026-11-28, Item #3 of the /usage cleanup) build the hint around the cursor's stop's keys; without them, the fixed hint.</summary>
    [Fact]
    public async Task AStopsTabsKeys_ReachTheHint_ForTheCursorsStop()
    {
        _console.Profile.Width = 140;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<(int, InfoStopKey)>();
        input.Push(Keys.Down, Keys.Escape);

        var info = new InfoPane(pane, keys);
        var tab = StopsTab(told) with { StopKeys = stop => stop == 0 ? "Enter = first" : "Space = second" };
        await info.ShowAsync("/usage", [tab], 0, CancellationToken.None);

        Assert.Contains(InfoPane.StopsHint("Enter = first", tabs: false), Output);
        Assert.Contains(InfoPane.StopsHint("Space = second", tabs: false), Output);
        Assert.DoesNotContain(InfoPane.StopsHintText, Output);
        Assert.Equal("↑/↓ = move · PgUp/PgDn = scroll · ←/→ = tabs · type = find · Esc = close", InfoPane.StopsHint(""));
    }

    [Fact]
    public async Task AStopsTab_TheArrowsMoveTheCursor_SpaceAndEnterReachIt_EnterCloses()
    {
        _console.Profile.Width = 140;   // the cursor's hint whole
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<(int, InfoStopKey)>();
        input.Push(Keys.Down, Keys.Char(' '), Keys.Down, Keys.Enter);

        var info = new InfoPane(pane, keys);
        await info.ShowAsync("/usage", [StopsTab(told)], 0, CancellationToken.None);

        Assert.Equal([(1, InfoStopKey.Space), (2, InfoStopKey.Enter)], told);
        Assert.Equal((0, 2, InfoStopKey.Enter), info.ChosenStop);   // the tab too (2026-11-28)
        Assert.Equal(2, info.LastStop);
        Assert.Contains(InfoPane.StopPointer + "row1", Output);   // the first stop at the open
        Assert.Contains(InfoPane.StopPointer + "row3", Output);
        Assert.Contains(InfoPane.StopsHintText, Output);
        Assert.DoesNotContain(InfoPane.StopPointer + "head", Output);
    }

    [Fact]
    public async Task OnAStopsTab_SpaceStartsNoFind_AndWithAFindTypedIsFindText()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<(int, InfoStopKey)>();
        input.Push(Keys.Char(' '), Keys.Char('r'), Keys.Char(' '), Keys.Escape, Keys.Escape);

        var info = new InfoPane(pane, keys);
        await info.ShowAsync("/usage", [StopsTab(told)], 0, CancellationToken.None);

        Assert.Equal([(0, InfoStopKey.Space)], told);   // the second Space went on the find "r "
        Assert.Contains(InfoPane.FindHint("r ", 0, 0)[..10], Output);
        Assert.Null(info.ChosenStop);
    }

    [Fact]
    public async Task AClickOnAStopsLine_MovesTheCursor_ASecondIsEnter()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<(int, InfoStopKey)>();
        input.PushClick(4, 104);                         // row2 (line 2), once: the cursor there
        input.PushClick(4, 104);                         // twice: Enter

        var info = new InfoPane(pane, keys);
        await info.ShowAsync("/usage", [StopsTab(told)], 0, CancellationToken.None);

        Assert.Equal([(1, InfoStopKey.Enter)], told);
        Assert.Equal((0, 1, InfoStopKey.Enter), info.ChosenStop);
        Assert.Contains(InfoPane.StopPointer + "row2", Output);
    }

    [Fact]
    public async Task PastTheLastStop_TheArrowsScroll_TheHintGoesBack_AndUpBringsTheCursorBack()
    {
        _console.Profile.Width = 140;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<(int, InfoStopKey)>();
        string content = "  row1\n  row2\n" + Numbered(200);   // longer than the pane, so the view scrolls
        input.Push(Keys.Down);                                       // row2
        input.Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down);     // past the last stop: the view scrolls by a line
        input.Push(Keys.Up, Keys.Up, Keys.Up, Keys.Char(' '), Keys.Escape);   // the third brings row2 back into view, the cursor still on it

        var info = new InfoPane(pane, keys);
        await info.ShowAsync("/usage", [StopsTab(told, content, [0, 1])], 0, CancellationToken.None);

        Assert.Equal([(1, InfoStopKey.Space)], told);   // the last Space, once row2 was back in view under the cursor
        Assert.Contains(InfoPane.SingleTabHintText, Output);   // the scroll hint (one tab's) while no stop showed
        Assert.Contains(InfoPane.StopsHintText, Output);
    }

    [Fact]
    public async Task TheInitialStop_IsTheTabsOwn_OrTheOneGiven()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<(int, InfoStopKey)>();
        input.Push(Keys.Char(' '), Keys.Escape);
        var tab = StopsTab(told) with { InitialStop = () => 2 };
        await new InfoPane(pane, keys).ShowAsync("/usage", [tab], 0, CancellationToken.None);
        Assert.Equal([(2, InfoStopKey.Space)], told);

        told.Clear();
        input.Push(Keys.Char(' '), Keys.Escape);
        await new InfoPane(pane, keys).ShowAsync("/usage", [tab], 0, CancellationToken.None, initialStop: 1);
        Assert.Equal([(1, InfoStopKey.Space)], told);
    }

    /// <summary>
    /// A stop given below the first page (2026-11-27, the last-3 review's #26: /usage coming back to a row far down) brings the view to it,
    /// so Space reaches that stop, not the nearest one on the first page.
    /// </summary>
    [Fact]
    public async Task AGivenStopBelowTheFirstPage_BringsTheViewToIt()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var told = new List<(int, InfoStopKey)>();
        string content = string.Join("\n", Enumerable.Range(0, 200).Select(i => "  line" + i));
        var tab = StopsTab(told, content, [5, 150]);
        input.Push(Keys.Char(' '), Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync("/usage", [tab], 0, CancellationToken.None, initialStop: 1);

        Assert.Equal([(1, InfoStopKey.Space)], told);
        Assert.Contains(InfoPane.StopPointer + "line150", Output);
    }

    // ── A stop's result and a tab's button (2026-11-28, Item #1 of the /usage cleanup) ───────────────────────────────────────────────

    [Fact]
    public async Task AStopsResult_StayAt_MovesTheCursor_ThePaneStaying()
    {
        _console.Profile.Width = 140;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.Push(Keys.Char(' '), Keys.Escape);
        var tab = new InfoTab("Rows", () => new Text("  head\n  row1\n  row2\n  row3\n  tail"))
        {
            Stops = () => [1, 2, 3],
            StopKey = (stop, key) => Task.FromResult(InfoStopResult.StayAt(2)),
        };

        var info = new InfoPane(pane, keys);
        await info.ShowAsync("/usage", [tab], 0, CancellationToken.None);

        Assert.Null(info.ChosenStop);
        Assert.Equal(2, info.LastStop);
        Assert.Contains(InfoPane.StopPointer + "row3", Output);
    }

    [Fact]
    public async Task AStopsResult_ShowTab_SwitchesTabs_ScrolledToTheLineThatStartsWithIt()
    {
        _console.Profile.Width = 60;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.Push(Keys.Enter, Keys.Escape);
        var rows = new InfoTab("Rows", () => new Text("  head\n  row1\n  tail"))
        {
            Stops = () => [1],
            StopKey = (stop, key) => Task.FromResult(InfoStopResult.ShowTab(1, "── Forty")),
        };
        string tall = string.Join('\n', Enumerable.Range(1, 60).Select(i => i == 40 ? "── Forty ── its note" : i == 41 ? "── Forty-one" : "line " + i));

        var info = new InfoPane(pane, keys);
        await info.ShowAsync("/usage", [rows, Tab("Tall", tall)], 0, CancellationToken.None);

        Assert.Equal(1, info.LastTab);
        int shown = Output.LastIndexOf("── Forty ── its note", StringComparison.Ordinal);
        Assert.True(shown > 0);
        Assert.NotEqual("line 39", Output[..shown].Split('\n')[^2].Trim());   // the heading the top line, not under the line before it
    }

    [Fact]
    public async Task ATabsButton_ShowsWhileItSaysSo_ItsKeyAndItsClickPressIt()
    {
        _console.Profile.Width = 60;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        int presses = 0;
        bool shown = true;
        var tab = new InfoTab("One", () => new Text("first"))
        {
            Button = new InfoButton("⊟ all", new InfoKey('-'), () => shown, stop =>
            {
                presses++;
                shown = presses < 2;
                return InfoStopResult.Stay;
            }),
        };
        int column = InfoPane.TabStripLayout(InfoPane.Title, ["One", "Two", "⊟ all"], 60).Places[2].Column;
        input.Push(Keys.Alt('-'));             // the key, with Alt (2026-12-09, Item #11)
        input.PushClick(column + 1, 100);      // the click
        input.Push(Keys.Char('-'));            // a plain key is the find's
        input.Push(Keys.Escape, Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync(InfoPane.Title, [tab, Tab("Two", "second")], 0, CancellationToken.None);

        Assert.Equal(2, presses);
        Assert.Contains("⊟ all", Output);
        Assert.Contains(InfoPane.FindHint("-", 0, 0), Output);
    }

    [Fact]
    public void AShiftedButtonKey_MatchesOnlyWithItsModifiers()
    {
        var shiftDel = new InfoKey(null, ConsoleKey.Delete, ConsoleModifiers.Shift);
        Assert.True(shiftDel.Matches(new ConsoleKeyInfo('\0', ConsoleKey.Delete, true, false, false)));
        Assert.False(shiftDel.Matches(new ConsoleKeyInfo('\0', ConsoleKey.Delete, false, false, false)));
        Assert.True(new InfoKey('-').Matches(new ConsoleKeyInfo('-', ConsoleKey.OemMinus, false, false, false)));
    }

    // ── The status line under the strip (2026-11-28, Item #5 of the /usage cleanup) ─────────────────────────────────────────────────────

    /// <summary>
    /// A status written while a stop's handler awaits is drawn before the handler returns, in its kind's glyph on the spacer line under the
    /// strip, and the next key clears it.
    /// </summary>
    [Fact]
    public async Task AStatus_ShowsUnderTheStrip_DuringTheHandler_AndTheNextKeyClearsIt()
    {
        _console.Profile.Width = 140;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.Push(Keys.Char(' '), Keys.Down, Keys.Escape);
        InfoPane? info = null;
        string? drawnDuring = null;
        string? afterSpace = null;
        var tab = new InfoTab("Rows", () => new Text("  head\n  row1\n  row2\n  row3\n  tail"))
        {
            Stops = () => [1, 2, 3],
            StopKey = (stop, key) =>
            {
                info!.Status(MenuPane.NoticeKind.Warning, "connecting chrome…");
                drawnDuring = Output;
                afterSpace = info.StatusLine;
                return Task.FromResult(InfoStopResult.Stay);
            },
        };

        info = new InfoPane(pane, keys);
        int mark = Output.Length;
        await info.ShowAsync("/usage", [tab, new InfoTab("Other", () => new Text("  x"))], 0, CancellationToken.None);

        const string warning = "! connecting chrome…";   // on the pane's top rule since 2026-12-30, the row under the strip blank
        PaneMessage.AssertOnRule(drawnDuring![mark..], warning, "\n \n  head\n");   // drawn while the handler still ran
        Assert.Equal("connecting chrome…", afterSpace);
        Assert.Null(info.StatusLine);   // the ↓ after it cleared it
        Assert.DoesNotContain(warning, PaneMessage.LastRule(Output), StringComparison.Ordinal);
    }

    /// <summary>A status longer than the pane is one row cut with …: the content's first line stays right under it.</summary>
    [Fact]
    public async Task ALongStatus_IsOneRowCut_TheContentStaysPut()
    {
        _console.Profile.Width = 40;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.Push(Keys.Char(' '), Keys.Escape);
        InfoPane? info = null;
        var tab = new InfoTab("A", () => new Text("  first\n  second"))
        {
            Stops = () => [1],
            StopKey = (stop, key) =>
            {
                info!.Status(MenuPane.NoticeKind.Notice, new string('w', 200));
                return Task.FromResult(InfoStopResult.Stay);
            },
        };
        info = new InfoPane(pane, keys);

        int mark = Output.Length;
        await info.ShowAsync("/x", [tab, new InfoTab("B", () => new Text("  b"))], 0, CancellationToken.None);

        string[] lines = Output[mark..].Split('\n');
        int status = Array.FindLastIndex(lines, l => l.Contains("www", StringComparison.Ordinal));
        Assert.True(status >= 0);
        Assert.EndsWith("…", lines[status].TrimEnd(), StringComparison.Ordinal);
        Assert.True(TextCells.Width(lines[status].TrimEnd()) <= 40);
        Assert.EndsWith("first", lines[status + 1].TrimEnd(), StringComparison.Ordinal);   // the content right under the one row
    }

    // ── Sub-tabs (2026-11-28, Item #19 of the /usage cleanup: /usage' System) ─────────────

    private IReadOnlyList<InfoTab> GroupedTabs() => [Tab("One", "first"), InfoTab.Group("Two", [Tab("A", "alpha"), Tab("B", "beta")]), Tab("Three", "third")];

    private async Task<int> LeafAfterAsync(int initial, params ConsoleKeyInfo[] keys)
    {
        using var pane = Pane();
        _console.Profile.Width = 60;
        pane.Show();
        foreach (var key in keys)
        {
            _console.Input.PushKey(key);
        }

        _console.Input.PushKey(Keys.Escape);
        var info = new InfoPane(pane, Source());
        await info.ShowAsync(InfoPane.Title, GroupedTabs(), initial, CancellationToken.None);
        return info.LastTab;
    }

    /// <summary>
    /// With a group (2026-11-28): ←/→ walk every leaf (One, A, B, Three) and wrap; Tab and Shift+Tab step whole tabs, a group coming back on the
    /// sub-tab shown last; a leaf index opens that sub-tab, its second strip drawn under the first.
    /// </summary>
    [Fact]
    public async Task AGroup_ArrowsWalkEveryLeaf_TabStepsWholeTabs_KeepingTheSubTab()
    {
        Assert.Equal(2, await LeafAfterAsync(0, Keys.Right, Keys.Right));             // One → A → B
        Assert.Equal(0, await LeafAfterAsync(0, Keys.Right, Keys.Right, Keys.Right, Keys.Right));   // … → Three → One
        Assert.Equal(3, await LeafAfterAsync(0, Keys.Left));                          // wraps back to Three
        Assert.Equal(2, await LeafAfterAsync(3, Keys.Left));                          // Three → B, the group's last going left
        Assert.Equal(3, await LeafAfterAsync(0, Keys.Tab, Keys.Tab));                 // One → Two (on A) → Three
        Assert.Equal(2, await LeafAfterAsync(2, Keys.Tab, Keys.ShiftTab));           // B → Three → Two, B kept

        _console.Profile.Width = 60;
        Assert.Equal(1, await LeafAfterAsync(1));
        Assert.Contains(InfoPane.SubStripLead, Output, StringComparison.Ordinal);
        Assert.Contains("alpha", Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A host's reopen (2026-11-29, the review of 48472034's #57): with keepSubTabs a group comes back on the sub-tab it showed last; a fresh
    /// show starts it on its first.
    /// </summary>
    [Fact]
    public async Task AReopen_KeepsAGroupsSubTab_AFreshShowDoesNot()
    {
        using var pane = Pane();
        _console.Profile.Width = 60;
        pane.Show();
        var info = new InfoPane(pane, Source());
        _console.Input.PushKey(Keys.Escape);
        await info.ShowAsync(InfoPane.Title, GroupedTabs(), 2, CancellationToken.None);   // on B

        _console.Input.PushKey(Keys.Tab);
        _console.Input.PushKey(Keys.Escape);
        await info.ShowAsync(InfoPane.Title, GroupedTabs(), 0, CancellationToken.None, keepSubTabs: true);
        Assert.Equal(2, info.LastTab);   // One → Two, on B as it was left

        _console.Input.PushKey(Keys.Tab);
        _console.Input.PushKey(Keys.Escape);
        await info.ShowAsync(InfoPane.Title, GroupedTabs(), 0, CancellationToken.None);
        Assert.Equal(1, info.LastTab);   // a fresh show: Two on A
    }

    /// <summary>
    /// A click on a group's title (2026-12-13, the user's ask) opens its first sub-tab, not the one left on; a click on the group on show keeps
    /// the sub-tab shown.
    /// </summary>
    [Fact]
    public async Task AClickOnAGroupsTitle_OpensItsFirstSubTab_ButNotTheGroupOnShow()
    {
        int X(string title) => Enumerable.Range(0, 60).First(x => InfoPane.TabAt(InfoPane.Title, ["One", "Two", "Three"], x) == Array.IndexOf(["One", "Two", "Three"], title));

        async Task<int> LeafAfterClicksAsync(params string[] titles)
        {
            _console.Profile.Width = 60;
            var (pane, input, keys) = ClickablePane(cursorTop: 100);
            using var _ = pane;
            pane.Show();
            foreach (string title in titles)
            {
                input.PushClick(X(title), 100);
            }

            input.Push(Keys.Escape);
            var info = new InfoPane(pane, keys);
            await info.ShowAsync(InfoPane.Title, GroupedTabs(), 2, CancellationToken.None);   // on B
            return info.LastTab;
        }

        Assert.Equal(1, await LeafAfterClicksAsync("One", "Two"));     // away and back: A, the group's first
        Assert.Equal(2, await LeafAfterClicksAsync("Two"));            // the group on show: B stays
        Assert.Equal(3, await LeafAfterClicksAsync("Three"));          // a plain tab as before
    }

    /// <summary>An ignored key (2026-11-29, the review's #45) builds nothing again; a stay rebuilds the content.</summary>
    [Fact]
    public async Task AStopsResult_Ignored_RebuildsNothing()
    {
        async Task<int> BuildsAfterSpace(InfoStopResult result)
        {
            _console.Profile.Width = 140;
            var (pane, input, keys) = ClickablePane(cursorTop: 100);
            using var _ = pane;
            pane.Show();
            input.Push(Keys.Char(' '), Keys.Char(' '), Keys.Char(' '), Keys.Escape);
            int builds = 0;
            var tab = new InfoTab("Rows", () => { builds++; return new Text("  head\n  row1\n  row2\n  tail"); })
            {
                Stops = () => [1, 2],
                StopKey = (stop, key) => Task.FromResult(result),
            };

            await new InfoPane(pane, keys).ShowAsync("/usage", [tab], 0, CancellationToken.None);
            return builds;
        }

        int ignored = await BuildsAfterSpace(InfoStopResult.Ignored);
        int stayed = await BuildsAfterSpace(InfoStopResult.Stay);
        Assert.True(ignored < stayed, $"ignored {ignored}, stayed {stayed}");
    }

    /// <summary>A pane without groups keeps leaf = tab (2026-11-28): every other info pane is unchanged.</summary>
    [Fact]
    public async Task NoGroups_TheLeafIsTheTab()
    {
        using var pane = Pane();
        pane.Show();
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Escape);
        var info = new InfoPane(pane, Source());
        await info.ShowAsync(InfoPane.Title, Tabs(), 1, CancellationToken.None);
        Assert.Equal(2, info.LastTab);
        Assert.DoesNotContain(InfoPane.SubStripLead, Output, StringComparison.Ordinal);
    }

    // ── A filter tab, a box under the list, a lit button, the reply's end (2026-12-04, /usage › Sessions) ──────────────────────────────────

    /// <summary>
    /// A tab of rows the host filters: its text held by the test as the host holds it, the content built from it (a row a word that holds it),
    /// each row a stop; Enter closes; the box under the list names the cursor's row.
    /// </summary>
    private static InfoTab FilterTab(Func<string> get, Action<string> set, List<(int Stop, InfoStopKey Key)> told, Func<bool>? lit = null, Action? press = null)
    {
        string[] words = ["alpha", "beta", "gamma"];
        string[] Kept() => words.Where(w => w.Contains(get(), StringComparison.Ordinal)).ToArray();
        return new InfoTab("Rows", () => new Text(string.Join("\n", Kept().Select(w => "  " + w))))
        {
            Stops = () => Enumerable.Range(0, Kept().Length).ToList(),
            StopKey = (stop, key) =>
            {
                told.Add((stop, key));
                return Task.FromResult(key is InfoStopKey.Enter or InfoStopKey.Delete ? InfoStopResult.Close : InfoStopResult.Stay);
            },
            StopKeys = _ => "Enter = open · Del = purge",
            Filter = new InfoFilter(get, set, () => get().Length == 0 ? null : MenuFilter.Caption(get(), Kept().Length, words.Length)),
            Footer = stop => stop < Kept().Length ? new MenuFooter("box: " + Kept()[stop]) : null,
            Button = press is null ? null : new InfoButton("here", new InfoKey(null, ConsoleKey.H, ConsoleModifiers.Alt), () => true, _ => { press(); return InfoStopResult.StayAt(0); }) { Lit = lit },
        };
    }

    [Fact]
    public async Task AFilterTab_TypingNarrows_TheCaptionCounts_TheFirstEscClears_TheNextCloses()
    {
        _console.Profile.Width = 140;
        _console.Profile.Height = 30;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        string filter = "";
        var told = new List<(int, InfoStopKey)>();
        input.Push(Keys.Char('a'), Keys.Char('m'), Keys.Escape, Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync("/usage", [FilterTab(() => filter, f => filter = f, told)], 0, CancellationToken.None);

        Assert.Contains(MenuFilter.Caption("am", 1, 3), Output);
        Assert.Contains(InfoPane.StopPointer + "gamma", Output);
        Assert.Contains(InfoPane.FilterHint("Enter = open · Del = purge", "am", cursor: true, tabs: false), Output);
        Assert.EndsWith("Backspace = erase · Esc = clear filter", InfoPane.FilterHint("x", "am", cursor: true));
        Assert.EndsWith("type = filter · Esc = close", InfoPane.FilterHint("x", "", cursor: true));
        Assert.Equal("", filter);   // the first Esc cleared it
        Assert.Empty(told);
    }

    /// <summary>Backspace on a filter erases it and never reaches the stop as Del, even held past the end; with none typed it is Del.</summary>
    [Fact]
    public async Task AFilterTab_BackspaceErases_AndOnlyAnEmptyFiltersIsDel()
    {
        _console.Profile.Width = 140;
        _console.Profile.Height = 30;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        string filter = "";
        var told = new List<(int, InfoStopKey)>();
        input.Push(Keys.Char('b'), Keys.Backspace, Keys.Backspace, Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync("/usage", [FilterTab(() => filter, f => filter = f, told)], 0, CancellationToken.None);
        Assert.Empty(told);

        input.Push(Keys.Delete);
        await new InfoPane(pane, keys).ShowAsync("/usage", [FilterTab(() => filter, f => filter = f, told)], 0, CancellationToken.None);
        Assert.Equal([(0, InfoStopKey.Delete)], told);
    }

    /// <summary>Enter reaches the stop with a filter typed, the cursor's stop counted in the filtered rows; the box shows the cursor's row.</summary>
    [Fact]
    public async Task AFilterTab_EnterReachesTheStop_WhileFiltered_AndTheBoxFollowsTheCursor()
    {
        _console.Profile.Width = 140;
        _console.Profile.Height = 30;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        string filter = "";
        var told = new List<(int, InfoStopKey)>();
        input.Push(Keys.Down, Keys.Char('m'), Keys.Enter);

        var info = new InfoPane(pane, keys);
        await info.ShowAsync("/usage", [FilterTab(() => filter, f => filter = f, told)], 0, CancellationToken.None);

        Assert.Contains("box: beta", Output);   // the second row before the filter
        Assert.Contains("box: gamma", Output);
        Assert.Equal([(0, InfoStopKey.Enter)], told);   // the cursor back on the first row the filter kept
        Assert.Equal("m", filter);
    }

    /// <summary>A tab's button lit while its state says so; Alt+H presses it.</summary>
    [Fact]
    public async Task ATabsButton_IsLitWhileOn_AndItsKeyPressesIt()
    {
        _console.Profile.Width = 140;
        _console.Profile.Height = 30;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        string filter = "";
        bool on = false;
        var told = new List<(int, InfoStopKey)>();
        input.Push(new ConsoleKeyInfo('h', ConsoleKey.H, false, true, false), Keys.Escape);

        await new InfoPane(pane, keys).ShowAsync("/usage", [FilterTab(() => filter, f => filter = f, told, () => on, () => on = !on)], 0, CancellationToken.None);

        Assert.True(on);
        Assert.Equal("", filter);   // Alt+H typed nothing into the filter
        Assert.Contains("here", Output);
    }

    /// <summary>The reply's end (the stale token) rebuilds the shown tab and says so on the status line; the pane stays open.</summary>
    [Fact]
    public async Task TheStaleToken_RebuildsTheTab_AndSaysSo()
    {
        using var pane = Pane();
        pane.Show();
        int builds = 0;
        var input = new ScriptedInput();
        using var stale = new CancellationTokenSource();
        input.OnWait = () =>
        {
            if (!stale.IsCancellationRequested)
            {
                stale.Cancel();
                return;
            }

            input.Push(Keys.Escape);
        };
        var tab = new InfoTab("One", () => new Markup(++builds == 1 ? "before" : "after"));

        await new InfoPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1))).ShowAsync(InfoPane.Title, [tab], 0, CancellationToken.None, stale: stale.Token, staleNotice: "(the reply ended)");

        Assert.Contains("after", Output);
        Assert.Contains("(the reply ended)", Output);
    }

    /// <summary>
    /// A reopen scrolled as it was (2027-01-01, a /usage Bench row's runs and back): the view's first line kept at the close and given back, so the cursor's row
    /// stands where it stood, not at the bottom of a view scrolled from the top; past the end it is clamped, and a stop off the view still brings it along.
    /// </summary>
    [Fact]
    public async Task TheViewsFirstLine_IsKept_AndGivenBack()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        string content = string.Join("\n", Enumerable.Range(0, 200).Select(i => "  line" + i));
        var tab = StopsTab([], content, [100, 103, 150]);
        var info = new InfoPane(pane, keys);
        async Task<int> Show(InfoTab shown, int stop, int first, params ConsoleKeyInfo[] pressed)
        {
            input.Push([.. pressed, Keys.Escape]);
            await info.ShowAsync("/usage", [shown], 0, CancellationToken.None, initialStop: stop, initialFirst: first);
            return info.LastFirst;
        }

        int scrolled = await Show(tab, 2, 0, Keys.Up);   // the view on 150, then up to 103: its row at the view's top
        Assert.Equal((103, 1), (scrolled, info.LastStop));
        Assert.Equal(103, await Show(tab, 1, scrolled));
        Assert.True(await Show(tab, 1, 0) < 103);   // from the top the row comes in at the bottom
        Assert.InRange(await Show(tab, 0, 9999), 90, 100);   // clamped, then to the stop
        Assert.Equal(0, await Show(new InfoTab("Short", () => new Text("  one\n  two")), -1, 50));
        Assert.Equal(0, await Show(new InfoTab("Short", () => new Text("  one")), -1, -5));
    }
}

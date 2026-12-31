using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public class MenuPaneTests : IDisposable
{
    private readonly TestConsole _console = new TestConsole().Interactive();
    private readonly ManualTimeProvider _time = new();
    private readonly KeySource _keys;

    public MenuPaneTests()
    {
        _console.Profile.Width = 40;
        _console.Profile.Height = 12;
        _keys = new KeySource(_console.Input, TimeSpan.FromMilliseconds(1));
    }

    public void Dispose() => _console.Dispose();

    private ScreenPane Pane(bool geometry = true) =>
        new(_console, geometry ? new ScreenGeometry(() => null) : null, _time) { Hint = () => "idle" };

    private static MenuPage Page(params string[] rows) => new("Settings", rows, "Enter = choose · Esc = back");

    private static string Rule(int width) => new(ScreenPane.RuleGlyph, width);

    /// <summary>A title or strip row as the pane prints it since 2026-09-18: the text, then the × close glyph in column width − 2.</summary>
    private static string Titled(string row, int width = 40) => row + new string(' ', width - 2 - TextCells.Width(row)) + ScreenPane.CloseGlyph;

    private string Output => MenuLayout.Rows(_console.Output);

    private void Push(params ConsoleKeyInfo[] keys)
    {
        foreach (var key in keys)
        {
            _console.Input.PushKey(key);
        }
    }

    /// <summary>
    /// A list that filters and has keyed buttons (2026-12-09, Item #11, the user's call: one rule for every pane): a button answers Alt+its letter,
    /// with a filter typed or not; every plain or shifted letter goes on the filter, a button's too; an Alt+letter no button has types nothing.
    /// Until then a bare letter pressed while nothing was typed (2026-10-07) and Shift+letter started a filter (2026-10-13).
    /// </summary>
    [Fact]
    public async Task OnAFilteringPage_AltLetterPressesTheButton_EveryLetterTypes()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var page = Page("one", "two") with { Buttons = [new MenuButton("⟳ refresh", 'r'), new MenuButton("+ more", '+')], Filter = "" };

        Push(Keys.Alt('r'));
        Assert.Equal(0, (await menu.PickAsync(page, 0, CancellationToken.None))!.Value.Button);
        Push(new ConsoleKeyInfo('\0', ConsoleKey.R, shift: false, alt: true, control: false));   // Windows may give no character under Alt
        Assert.Equal(0, (await menu.PickAsync(page, 0, CancellationToken.None))!.Value.Button);
        Push(Keys.Char('r'));
        Assert.Equal("r", (await menu.PickAsync(page, 0, CancellationToken.None))!.Value.Filter);
        Push(new ConsoleKeyInfo('R', ConsoleKey.R, shift: true, alt: false, control: false));
        Assert.Equal("R", (await menu.PickAsync(page, 0, CancellationToken.None))!.Value.Filter);
        Push(Keys.Alt('r'));
        Assert.Equal(0, (await menu.PickAsync(page with { Filter = "o" }, 0, CancellationToken.None))!.Value.Button);   // with a filter typed too
        Push(Keys.Alt('q'), Keys.Char('x'));   // no button has q: nothing, and the next key types
        Assert.Equal("ox", (await menu.PickAsync(page with { Filter = "o" }, 0, CancellationToken.None))!.Value.Filter);
        Push(new ConsoleKeyInfo('@', ConsoleKey.Q, shift: false, alt: true, control: true));   // AltGr+Q on a European layout types @
        Assert.Equal("o@", (await menu.PickAsync(page with { Filter = "o" }, 0, CancellationToken.None))!.Value.Filter);
        Push(new ConsoleKeyInfo('+', ConsoleKey.OemPlus, shift: true, alt: false, control: false));
        Assert.Equal("o+", (await menu.PickAsync(page with { Filter = "o" }, 0, CancellationToken.None))!.Value.Filter);
        menu.Close();
    }

    /// <summary>A page without a filter keeps the bare letter (2026-12-09, Item #11): its letter presses, Caps Lock's upper case too.</summary>
    [Fact]
    public async Task OnAPageWithoutAFilter_TheBareLetterPresses()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var page = Page("one", "two") with { Buttons = [new MenuButton("✖  remove", 'd')] };

        Push(Keys.Char('d'));
        Assert.Equal(0, (await menu.PickAsync(page, 0, CancellationToken.None))!.Value.Button);
        Push(new ConsoleKeyInfo('D', ConsoleKey.D, shift: false, alt: false, control: false));
        Assert.Equal(0, (await menu.PickAsync(page, 0, CancellationToken.None))!.Value.Button);
        // Alt+letter too, its character sent or not (2026-12-19: Windows may send none under Alt).
        Push(Keys.Alt('d'));
        Assert.Equal(0, (await menu.PickAsync(page, 0, CancellationToken.None))!.Value.Button);
        Push(new ConsoleKeyInfo('\0', ConsoleKey.D, shift: false, alt: true, control: false));
        Assert.Equal(0, (await menu.PickAsync(page, 0, CancellationToken.None))!.Value.Button);
        menu.Close();
    }

    /// <summary>
    /// A button that starts a row on a tabbed page's strip (2026-12-19, <c>/favorites</c>): the buttons under the tabs whatever room is left, the bar
    /// carried down, and the layout, the label and a click all reading the same rows.
    /// </summary>
    [Theory]
    [InlineData(40)]
    [InlineData(120)]
    public void ARowStart_OnATabbedStrip_PutsTheButtonsUnderTheTabs(int width)
    {
        var page = MenuPage.Tabbed("Pets", [new MenuTab("All", ["a"]), new MenuTab("Cats", ["b"])], 0, "h") with
        {
            Buttons = [new MenuButton("one", '1') { RowStart = true }, new MenuButton("two", '2'), new MenuButton("hid", '3') { Hidden = true }],
            TabButtons = true,
        };

        Assert.Equal(["Pets │ All · Cats ", "     │ one │ two "], MenuPane.TopRows(page, width).Select(r => Markup.Remove(r)));
        HashSet<int> starts = [2];
        string[] titles = ["All", "Cats", "one", "two"];
        Assert.Equal(2, InfoPane.TabStripLayout("Pets", titles, width, rowStarts: starts).Rows);
        Assert.Equal(2, InfoPane.TabAt("Pets", titles, width, 8, 1, rowStarts: starts));
        Assert.Equal(3, InfoPane.TabAt("Pets", titles, width, 14, 1, rowStarts: starts));
        Assert.Equal(0, InfoPane.TabAt("Pets", titles, width, 8, 0, rowStarts: starts));
        Assert.Null(InfoPane.TabAt("Pets", titles, width, 20, 0, rowStarts: starts));   // where they stood on the one row
    }

    [Fact]
    public async Task Enter_ReturnsTheRow_UpAndDownWrap_AndThePaneStaysOpen()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Up, Keys.Enter);

        MenuPick? picked = await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None);

        Assert.Equal(new MenuPick(0, 2), picked);
        Assert.True(menu.IsOpen);
        Assert.True(pane.OverlayOpen);
        // The first draw: the title, the spacer, the rows with the cursor on the first.
        Assert.Contains(Rule(40) + "\n" + Titled("Settings") + "\n \n▸ one\n  two\n  three\n" + Rule(40) + "\nEnter = choose · Esc = back\n", Output);
        // Down three times wraps to the first; Up from there is the last.
        Assert.Contains("\n  one\n  two\n▸ three\n", Output);

        menu.Close();
        Assert.False(menu.IsOpen);
        Assert.False(pane.OverlayOpen);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    /// <summary>
    /// A live page (2026-10-12, /skills › Offered › loaded): a stale signal ends the pick with Refresh where the cursor stands, and the
    /// keys waiting are the next pick's, none lost; the caller's own cancel is still nothing picked.
    /// </summary>
    [Fact]
    public async Task AStaleSignal_EndsThePickWithRefresh_AndLosesNoKey()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Down, Keys.Enter);
        using var stale = new CancellationTokenSource();
        stale.Cancel();

        var refreshed = await menu.PickAsync(Page("one", "two", "three"), 2, CancellationToken.None, stale: stale.Token);

        Assert.Equal(new MenuPick(0, 2, Refresh: true), refreshed);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page("one", "two", "three"), 2, CancellationToken.None));   // the Down wraps from the last row

        using var closed = new CancellationTokenSource();
        closed.Cancel();
        Assert.Null(await menu.PickAsync(Page("one"), 0, closed.Token, stale: stale.Token));
        menu.Close();
    }

    [Fact]
    public async Task Esc_ReturnsNull_WithThePaneStillOpen()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Down, Keys.Escape);

        Assert.Null(await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));

        Assert.True(pane.OverlayOpen);
        menu.Close();
        Assert.False(pane.OverlayOpen);
    }

    [Fact]
    public async Task CtrlC_ReturnsNull_LikeEsc()
    {
        // Ctrl+C backs out of a menu as ESC does (2026-09-17): nothing picked.
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Down, Keys.CtrlC);

        Assert.Null(await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));

        Assert.True(pane.OverlayOpen);
        menu.Close();
    }

    [Fact]
    public async Task EditAsync_CtrlC_WithoutASelection_CancelsLikeEsc_WithOne_CopiesAndKeepsTheSlot()
    {
        // A settings field passes no interrupt hook: Ctrl+C is ESC there — unless text is selected,
        // then it is the copy and the field stays.
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var copied = new List<string>();
        var input = new InputLine(pane, _keys, copyToClipboard: text => { copied.Add(text); return true; });
        var page = new MenuPage("Settings", ["one", "two"], "Enter = save · Esc = back");
        Push(Keys.CtrlC);

        Assert.IsType<InputResult.Cancelled>(await menu.EditAsync(page, 1, input, "old", allowEmpty: false, CancellationToken.None));
        Assert.Empty(copied);
        Assert.True(menu.IsOpen);

        Push(Keys.Ctrl(ConsoleKey.A), Keys.CtrlC, Keys.Enter);
        var submitted = await menu.EditAsync(page, 1, input, "old", allowEmpty: false, CancellationToken.None);

        Assert.Equal(["old"], copied);
        Assert.Equal("old", Assert.IsType<InputResult.Submitted>(submitted).Text);
        menu.Close();
    }

    [Fact]
    public async Task HomeEndAndPageKeys_MoveTheCursor_OtherKeysAreSwallowed()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var rows = Enumerable.Range(1, 10).Select(i => "row " + i).ToArray();

        Push(Keys.End, Keys.Enter);
        Assert.Equal(new MenuPick(0, 9), await menu.PickAsync(Page(rows), 0, CancellationToken.None));

        Push(Keys.Home, Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page(rows), 9, CancellationToken.None));

        // A page is what the viewport shows (12 rows: 8 for the overlay, 2 for the title and the spacer, one for the more row = 5).
        Push(Keys.PageDown, Keys.Enter);
        Assert.Equal(new MenuPick(0, 5), await menu.PickAsync(Page(rows), 0, CancellationToken.None));

        Push(Keys.PageUp, Keys.Enter);
        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(Page(rows), 7, CancellationToken.None));

        Push(Keys.Char('x'), Keys.F4, Keys.Right, Keys.Tab, Keys.Enter);
        Assert.Equal(new MenuPick(0, 3), await menu.PickAsync(Page(rows), 3, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public async Task AHotkey_MovesTheCursorToItsRow_EnterStillPicks_RepeatsAndStrangersDoNothing()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var rows = new[] { "No", "Yes", "Maybe" };
        var page = Page(rows) with { Hotkeys = new Dictionary<char, int> { ['n'] = 0, ['y'] = 1, ['q'] = 9 } };
        var highlighted = new List<int>();

        Push(Keys.Char('Y'), Keys.Enter);
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(page, 0, CancellationToken.None, highlighted.Add));
        Assert.Equal([1], highlighted);

        // A repeated hotkey, a stranger, a control chord and one whose row is off the page leave the cursor where it is.
        highlighted.Clear();
        Push(Keys.Char('y'), Keys.Char('y'), Keys.Char('x'), Keys.Ctrl(ConsoleKey.K), Keys.Char('q'), Keys.Enter);   // Ctrl+B until 2026-10-18, /browser's chord since
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(page, 1, CancellationToken.None, highlighted.Add));
        Assert.Empty(highlighted);

        Push(Keys.Char('y'), Keys.Char('n'), Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page, 2, CancellationToken.None, highlighted.Add));
        Assert.Equal([1, 0], highlighted);

        // Without hotkeys the same characters are swallowed.
        Push(Keys.Char('y'), Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page(rows), 0, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public async Task QueuedArrows_WalkAsOneMove_HighlightedOnce_AndWrap()
    {
        // 2026-10-03, the user's ask: a held arrow's queued presses are one move, drawn and reported once.
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var highlighted = new List<int>();
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Up, Keys.Up, Keys.Enter);

        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None, highlighted.Add));

        Assert.Equal([2], highlighted);   // 1, 2, 0 (wrapped), 1, 0, 2 (wrapped): only the last reported
        menu.Close();
    }

    [Fact]
    public async Task ALetter_JumpsToTheNextRowItsNameStartsWith_CyclingCaseFolded_WithJumpNamesOnly()
    {
        // 2026-10-03, the user's ask: the theme pickers jump by a typed letter, as the folder picker does.
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var names = new[] { "aurora", "dracula", "solar", "synthwave", "tokyo" };
        var page = Page(names) with { JumpNames = names };
        var highlighted = new List<int>();

        Push(Keys.Char('s'), Keys.Enter);
        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(page, 0, CancellationToken.None, highlighted.Add));

        Push(Keys.Char('s'), Keys.Char('S'), Keys.Char('s'), Keys.Char('s'), Keys.Enter);   // solar → synthwave → solar (wrapped) → synthwave
        Assert.Equal(new MenuPick(0, 3), await menu.PickAsync(page, 0, CancellationToken.None));

        // No other row starts with it: the cursor stays (z, and t on tokyo itself).
        highlighted.Clear();
        Push(Keys.Char('z'), Keys.Char('t'), Keys.Char('t'), Keys.Enter);
        Assert.Equal(new MenuPick(0, 4), await menu.PickAsync(page, 0, CancellationToken.None, highlighted.Add));
        Assert.Equal([4], highlighted);

        // Without JumpNames a letter is swallowed.
        Push(Keys.Char('s'), Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page(names), 0, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public void TypeAhead_FindsTheNextOtherRow_Wrapping_FromBeforeTheFirstToo()
    {
        string[] names = ["beta", "alpha", "bravo"];
        Assert.Equal(2, TypeAhead.Next(3, i => names[i], 0, 'b'));
        Assert.Equal(0, TypeAhead.Next(3, i => names[i], 2, 'B'));
        Assert.Equal(-1, TypeAhead.Next(3, i => names[i], 1, 'a'));   // only the row itself
        Assert.Equal(1, TypeAhead.Next(3, i => names[i], -1, 'a'));
        Assert.Equal(0, TypeAhead.Next(3, i => names[i], -1, 'b'));   // before the first: row 0 is a candidate
        Assert.Equal(-1, TypeAhead.Next(0, i => names[i], 0, 'a'));
    }

    [Fact]
    public async Task Backspace_MovesTheCursorToTheBackspaceRow_EnterStillPicks_ARepeatAndAPageWithoutOneDoNothing()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var rows = new[] { "(none)", "af_heart", "af_bella", "af_sky" };
        var page = Page(rows) with { BackspaceRow = 0 };
        var highlighted = new List<int>();

        Push(Keys.Backspace, Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page, 3, CancellationToken.None, highlighted.Add));
        Assert.Equal([0], highlighted);
        Assert.Contains("▸ (none)", _console.Output);

        // On the row already: swallowed, no move reported.
        highlighted.Clear();
        Push(Keys.Backspace, Keys.Backspace, Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page, 0, CancellationToken.None, highlighted.Add));
        Assert.Empty(highlighted);

        // A row off the page is ignored; without the opt-in Backspace is swallowed like any other key.
        Push(Keys.Backspace, Keys.Enter);
        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(page with { BackspaceRow = 9 }, 2, CancellationToken.None, highlighted.Add));
        Assert.Empty(highlighted);

        Push(Keys.Backspace, Keys.Enter);
        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(Page(rows), 2, CancellationToken.None, highlighted.Add));
        Assert.Empty(highlighted);
        menu.Close();
    }

    [Fact]
    public async Task ALongList_ScrollsBehindTheMoreRow()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var rows = Enumerable.Range(1, 10).Select(i => "row " + i).ToArray();
        Push(Keys.Up, Keys.Enter);   // wraps to the last row

        Assert.Equal(new MenuPick(0, 9), await menu.PickAsync(Page(rows), 0, CancellationToken.None));

        // Opened: the first five rows and the more row, the eighth content row of a 12-row window.
        Assert.Contains("\n▸ row 1\n  row 2\n  row 3\n  row 4\n  row 5\n  " + MenuPane.MoreHint(0, 5, 10) + "\n" + Rule(40), Output);
        // On the last row: the viewport moved just far enough, the more row still there.
        Assert.Contains("\n  row 6\n  row 7\n  row 8\n  row 9\n▸ row 10\n  " + MenuPane.MoreHint(5, 5, 10) + "\n", Output);
        Assert.Equal(8, pane.OverlayRows);
        menu.Close();
    }

    [Fact]
    public void Viewport_IsPinned()
    {
        Assert.Equal((0, 3), MenuPane.Viewport(3, 2, 6, 0));       // fits: everything
        Assert.Equal((0, 6), MenuPane.Viewport(6, 0, 6, 0));
        Assert.Equal((0, 5), MenuPane.Viewport(10, 0, 6, 0));      // cut: one row for the more line
        Assert.Equal((0, 5), MenuPane.Viewport(10, 4, 6, 0));      // the cursor still in view
        Assert.Equal((1, 5), MenuPane.Viewport(10, 5, 6, 0));      // moved just far enough
        Assert.Equal((5, 5), MenuPane.Viewport(10, 9, 6, 0));
        Assert.Equal((3, 5), MenuPane.Viewport(10, 3, 6, 5));      // back up to the cursor
        Assert.Equal((2, 5), MenuPane.Viewport(10, 4, 6, 2));      // in view: the viewport stays
        Assert.Equal((5, 5), MenuPane.Viewport(10, 9, 6, 8));      // clamped to the end
        Assert.Equal((0, 0), MenuPane.Viewport(0, 0, 6, 0));
        Assert.Equal((0, 0), MenuPane.Viewport(3, 0, 0, 0));
        Assert.Equal((2, 1), MenuPane.Viewport(3, 2, 1, 0));       // one row of capacity: the cursor's
    }

    [Fact]
    public async Task Notices_ShowOnTheStatusLine_AndEnterClearsThem()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Escape);
        await menu.PickAsync(Page("one", "two"), 1, CancellationToken.None);
        int mark = Output.Length;

        menu.Notice("saved");
        menu.Warning("overridden");
        menu.Error("bad");

        // Nothing drawn yet: the next page carries them (a stale row is never shown with a fresh notice).
        Assert.Equal(mark, Output.Length);
        Assert.Equal(3, menu.Status.Count);

        // All three under the title, in the transcript's shapes, a blank row over and under them (2026-12-30); the list under that. ESC keeps them.
        Push(Keys.Escape);
        await menu.PickAsync(Page("one", "two"), 1, CancellationToken.None);
        Assert.Contains("\n" + Titled("Settings") + "\n \n  · saved\n  ! overridden\n  ✗ bad\n \n  one\n▸ two\n", Output[mark..]);
        Assert.Equal(3, menu.Status.Count);

        // The next pick starts a new action: Enter clears the status.
        Push(Keys.Enter);
        await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None);
        Assert.Empty(menu.Status);

        menu.Close();
        Assert.Empty(menu.Status);
    }

    [Fact]
    public async Task EditAsync_DrawsTheSlotUnderTheList_OneEscCancels_EnterSubmitsOutsideTheFlow()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var input = new InputLine(pane, _keys);
        var page = new MenuPage("Settings", ["one", "two"], "Enter = save · Esc = back");
        _console.Input.PushText("x");
        Push(Keys.Escape);

        var cancelled = await menu.EditAsync(page, 1, input, "old", allowEmpty: false, CancellationToken.None);

        Assert.IsType<InputResult.Cancelled>(cancelled);
        Assert.True(menu.IsOpen);
        Assert.True(pane.OverlayOpen);
        // The list with the edited row marked, the slot pre-filled under it, the edit hint.
        Assert.Contains(Rule(40) + "\n" + Titled("Settings") + "\n \n  one\n▸ two\n \n› \n" + Rule(40) + "\nEnter = save · Esc = back", Output);
        Assert.Contains("old", Output);
        Assert.Contains("oldx", Output);

        _console.Input.PushText("new");
        Push(Keys.Enter);
        int mark = Output.Length;
        var submitted = await menu.EditAsync(page, 1, input, "", allowEmpty: false, CancellationToken.None);

        Assert.Equal("new", Assert.IsType<InputResult.Submitted>(submitted).Text);
        Assert.DoesNotContain("› new", Output[mark..]);
        Assert.DoesNotContain(Theme.ToHex(Theme.Secondary) + " bold", Output[mark..]);

        menu.Close();
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    /// <summary>What a pane's edit submits comes back trimmed at both ends, a masked value too (2026-12-14, the user's call).</summary>
    [Fact]
    public async Task EditAsync_TrimsWhatItSubmits_MaskedToo()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var input = new InputLine(pane, _keys);
        var page = new MenuPage("Settings", ["one", "two"], "Enter = save · Esc = back");

        _console.Input.PushText("  name  ");
        Push(Keys.Enter);
        var plain = await menu.EditAsync(page, 0, input, "", allowEmpty: false, CancellationToken.None);
        Assert.Equal("name", Assert.IsType<InputResult.Submitted>(plain).Text);

        _console.Input.PushText("  secret  ");
        Push(Keys.Enter);
        var masked = await menu.EditAsync(page, 0, input, "", allowEmpty: false, CancellationToken.None, mask: true);
        Assert.Equal("secret", Assert.IsType<InputResult.Submitted>(masked).Text);

        menu.Close();
    }

    // ── Tabs ────────────────────────────────────────────────────────────────

    private static MenuPage Tabbed(int tab = 0) => MenuPage.Tabbed(
        "Settings",
        [new MenuTab("One", ["a", "b"]), new MenuTab("Two", ["c"]), new MenuTab("Three", ["d", "e", "f"])],
        tab,
        "←/→ = tabs · Esc = back");

    [Fact]
    public void Tabbed_ShowsTheTabsRows_AndClampsTheTab()
    {
        var page = Tabbed(1);
        Assert.Equal(["c"], page.Rows);
        Assert.Equal(1, page.Tab);
        Assert.Equal(3, page.Tabs!.Count);
        Assert.Equal(["d", "e", "f"], Tabbed(7).Rows);
        Assert.Equal(0, Tabbed(-1).Tab);
        Assert.Throws<ArgumentException>(() => MenuPage.Tabbed("t", [], 0, "h"));
        Assert.Null(Page("one").Tabs);
    }

    [Fact]
    public async Task ATabbedPage_DrawsTheStrip_AndRightGoesForward_TabTooAndWraps()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Down, Keys.Right, Keys.Tab, Keys.Tab, Keys.Enter);

        MenuPick? picked = await menu.PickAsync(Tabbed(), 0, CancellationToken.None);

        // Right from One (on "b") lands on Two with the cursor on its first row; Tab twice wraps past Three to One.
        Assert.Equal(new MenuPick(0, 0), picked);
        Assert.Contains(Rule(40) + "\n" + Titled("Settings │ One · Two · Three ") + "\n \n▸ a\n  b\n \n" + Rule(40) + "\n←/→ = tabs · Esc = back\n", Output);   // padded to Three's height (2026-10-01)
        Assert.Contains("\n" + Titled("Settings │ One · Two · Three ") + "\n \n  a\n▸ b\n", Output);
        Assert.Contains("\n" + Titled("Settings │ One · Two · Three ") + "\n \n▸ c\n \n \n" + Rule(40), Output);
        Assert.Contains("\n" + Titled("Settings │ One · Two · Three ") + "\n \n▸ d\n  e\n  f\n", Output);
        Assert.True(menu.IsOpen);
        menu.Close();
    }

    /// <summary>
    /// A tab that pins (later on 2026-10-13, the home bar's On the bar tab, <see cref="MenuTab.Sides"/>): Shift+→ there is a pick with
    /// <see cref="MenuPick.Side"/>, while the bare → still steps the tabs; a tab that does not pin steps the tabs with Shift+→ too.
    /// </summary>
    [Fact]
    public async Task ATabThatPins_TakesShiftArrows_TheBareArrowsStillStepTheTabs()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var shiftRight = new ConsoleKeyInfo('\0', ConsoleKey.RightArrow, shift: true, alt: false, control: false);
        var page = MenuPage.Tabbed("Bar", [new MenuTab("On", ["a", "b"]) { Sides = true }, new MenuTab("Other", ["c"])], 0, "h");
        Assert.True(page.Sides);
        Push(Keys.Down, shiftRight);
        Assert.Equal(new MenuPick(0, 1, Side: 1), await menu.PickAsync(page, 0, CancellationToken.None));

        Push(Keys.Right, shiftRight, Keys.Enter);   // to Other, where Shift+→ steps on (wrapping to On) as → does
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page, 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>
    /// A <see cref="MenuPage.Nudges"/> page (2026-11-16, plan sharded-hugging-puppy #54, <c>/theme edit</c>): ←/→ return the cursor's row with
    /// a nudge of −1/+1, Shift ±5, queued presses summed into one pick; off by default; on a tabbed page the arrows still step tabs; and a page
    /// that both nudges and pins sides is refused.
    /// </summary>
    [Fact]
    public async Task ANudgesPage_ArrowsStepTheRow_ShiftByFive_HeldPressesSummed()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var shiftRight = new ConsoleKeyInfo('\0', ConsoleKey.RightArrow, shift: true, alt: false, control: false);
        var shiftLeft = new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, shift: true, alt: false, control: false);
        var page = Page("one", "two", "three") with { Nudges = true };
        Assert.False(Page("one").Nudges);

        Push(Keys.Down, Keys.Left);
        Assert.Equal(new MenuPick(0, 1, Nudge: -1), await menu.PickAsync(page, 0, CancellationToken.None));

        Push(Keys.Right, Keys.Right, shiftRight);   // all queued before the pick: one pick, 1 + 1 + 5
        Assert.Equal(new MenuPick(0, 2, Nudge: 7), await menu.PickAsync(page, 2, CancellationToken.None));

        Push(shiftLeft);
        Assert.Equal(new MenuPick(0, 0, Nudge: -5), await menu.PickAsync(page, 0, CancellationToken.None));

        Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(page, 1, CancellationToken.None));

        Assert.Null(MenuPane.NudgeOf(new ConsoleKeyInfo('\0', ConsoleKey.RightArrow, shift: false, alt: true, control: false)));
        Assert.Null(MenuPane.NudgeOf(Keys.Down));
        await Assert.ThrowsAsync<ArgumentException>(() => menu.PickAsync(page with { Sides = true }, 0, CancellationToken.None));

        var tabbed = MenuPage.Tabbed("Bar", [new MenuTab("On", ["a", "b"]), new MenuTab("Other", ["c"])], 0, "h") with { Nudges = true };
        Push(Keys.Right, Keys.Enter);
        Assert.Equal(new MenuPick(1, 0), await menu.PickAsync(tabbed, 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>
    /// A nudging page (2026-11-17, the admin-themes-render review's #89, #130): presses that cancel out are no pick (a 0 would read as Enter),
    /// and the list's width leaves out a side column only for a page that has one. A resize's refresh (#114) is driven in
    /// <see cref="ANudgesPage_AResize_ComesBackAsARefresh"/>.
    /// </summary>
    [Fact]
    public async Task ANudgesPage_PressesThatCancel_AreNoPick_TheListWidthReadsTheSide()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var page = Page("one", "two", "three") with { Nudges = true };

        Push(Keys.Right, Keys.Left, Keys.Enter);
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(page, 1, CancellationToken.None));

        int width = _console.Profile.Width;
        Assert.Equal(width - 1, menu.ListWidth(side: false));
        int side = MenuPane.SideWidth(width);
        Assert.Equal(side > 0 ? width - 1 - side - MenuPane.SideGap : width - 1, menu.ListWidth(side: true));
        Assert.False(menu.Dismissed);
        menu.Close();
    }

    /// <summary>A resize under a nudging page comes back as a refresh (2026-11-17, #114), so the host builds its bars at the new width.</summary>
    [Fact]
    public Task ANudgesPage_AResize_ComesBackAsARefresh() => AResizeRefreshes(Page("one", "two") with { Nudges = true });

    /// <summary>As does a page whose rows the host cut to the list (2026-12-19, <see cref="MenuPage.SizedRows"/>).</summary>
    [Fact]
    public Task ASizedRowsPage_AResize_ComesBackAsARefresh() => AResizeRefreshes(Page("one", "two") with { SizedRows = true });

    private async Task AResizeRefreshes(MenuPage page)
    {
        using var pane = Pane();
        pane.Show();
        var input = new ScriptedInput();
        var keys = new KeySource(input, TimeSpan.FromMilliseconds(1)) { Mirror = pane };
        pane.OverlayResized = () => keys.Post(new InputEvent.Resize());
        int waits = 0;
        input.OnWait = () =>
        {
            if (++waits == 1)
            {
                _console.Profile.Width = 30;
                _time.Advance(ScreenPane.Tick);
            }
        };
        var menu = new MenuPane(pane, keys);

        Assert.Equal(new MenuPick(0, 1, Refresh: true), await menu.PickAsync(page, 1, CancellationToken.None));
        menu.Close();
    }

    /// <summary>
    /// A <see cref="MenuPage.Removes"/> page (2026-10-16, the user's ask: Delete on every list that removes a row): Delete returns a
    /// <see cref="MenuPick.Remove"/> for the cursor's row, while Shift+↓ stays the arrow it was (no move); a page without it ignores Delete.
    /// </summary>
    [Fact]
    public async Task ARemovesPage_DeleteRemovesTheCursorsRow_ShiftArrowsMoveNothing()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var page = Page("one", "two", "three") with { Removes = true };
        Assert.False(page.Moves);

        Push(Keys.Down, Keys.Delete);
        Assert.Equal(new MenuPick(0, 1, Remove: true), await menu.PickAsync(page, 0, CancellationToken.None));

        var shiftDown = new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, shift: true, alt: false, control: false);
        Push(shiftDown, Keys.Enter);
        var picked = (await menu.PickAsync(page, 0, CancellationToken.None))!.Value;
        Assert.Equal((0, false), (picked.Move, picked.Remove));

        Push(Keys.Delete, Keys.Enter);   // no Removes: Delete is nothing, Enter picks
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>A tab's <see cref="MenuTab.Removes"/> is taken by the tabbed page (2026-10-16): Delete removes on that tab, and is nothing on the next.</summary>
    [Fact]
    public async Task ARemovesTab_DeleteRemovesOnThatTabAlone()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var page = MenuPage.Tabbed("Layout", [new MenuTab("Aisles", ["a", "b"]) { Removes = true }, new MenuTab("Other", ["c"])], 0, "h");
        Assert.True(page.Removes);

        Push(Keys.Down, Keys.Delete);
        Assert.Equal(new MenuPick(0, 1, Remove: true), await menu.PickAsync(page, 0, CancellationToken.None));

        Push(Keys.Right, Keys.Delete, Keys.Enter);
        Assert.Equal(new MenuPick(1, 0), await menu.PickAsync(page, 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>Delete with a filter typed (2026-10-16) removes the filtered row the cursor is on; the filter is left alone (its edit reads Backspace).</summary>
    [Fact]
    public async Task ARemovesPage_WithAFilterTyped_DeleteRemoves_AndLeavesTheFilter()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPage("Saved", ["two", "three"], "h") { Filter = "t", Removes = true };
        var host = new MenuPane(pane, _keys);

        Push(Keys.Down, Keys.Delete);
        Assert.Equal(new MenuPick(0, 1, Remove: true), await host.PickAsync(menu, 0, CancellationToken.None));
        host.Close();
    }

    [Fact]
    public void TabBodyRows_IsTheTallestTabsCaptionAndRows_NoneForAOneListPage()
    {
        Assert.Equal(3, MenuPane.TabBodyRows(Tabbed(), 40));
        // A caption counts: the question pane's tabs differ by theirs (a word per row at width 5).
        var captioned = MenuPage.Tabbed("Q", [new MenuTab("A", ["x"]) { Caption = "one two" }, new MenuTab("B", ["y", "z"])], 0, "h");
        Assert.Equal(3, MenuPane.TabBodyRows(captioned, 5));
        Assert.Equal(2, MenuPane.TabBodyRows(captioned, 40));
        Assert.Equal(0, MenuPane.TabBodyRows(Page("one", "two"), 40));
    }

    // ── Sub-tabs (2026-10-10) ───────────────────────────────────────────────

    /// <summary>One, then Group holding X and Y, then Three: <c>/tools</c>' Database and Media in small.</summary>
    private static MenuPage Grouped(int tab = 0, int sub = 0) => MenuPage.Tabbed(
        "Settings",
        [new MenuTab("One", ["a"]), new MenuTab("Group", []) { SubTabs = [new MenuTab("X", ["x1", "x2"]), new MenuTab("Y", ["y1"]) { Hint = "y keys" }], Sub = sub }, new MenuTab("Three", ["d"])],
        tab,
        "←/→ = tabs · Esc = back");

    /// <summary>The second strip under the first: the label's width of blanks, the bar, the hook, then the sub-tabs' titles.</summary>
    private const string SubStrip = "         │ ↳ X · Y ";

    [Fact]
    public void ATabWithSubTabs_ShowsTheShownOnesRows_HintAndSub()
    {
        var page = Grouped(1, 1);
        Assert.Equal(["y1"], page.Rows);
        Assert.Equal("y keys", page.Hint);
        Assert.Equal(1, page.Sub);
        Assert.Equal(["x1", "x2"], Grouped(1).Rows);
        Assert.Equal(1, Grouped(1, 7).Sub);              // clamped
        Assert.Equal(-1, Grouped(0).Sub);                // One holds none
        Assert.Equal([SubStrip], MenuPane.SubStripRows(Grouped(1), 40).Select(Markup.Remove));
        Assert.Empty(MenuPane.SubStripRows(Grouped(0), 40));
    }

    [Fact]
    public void TabBodyRows_CountsTheSecondStrip_AndTheTallestSubTab()
    {
        // The strip's row and X's two rows: One and Three are padded to three.
        Assert.Equal(3, MenuPane.TabBodyRows(Grouped(), 40));
    }

    [Fact]
    public void StepLeaf_WalksEverySubTab_AndTabStepsPastThem()
    {
        var tabs = Grouped().Tabs!;
        Assert.Equal((1, (int?)0), MenuPane.StepLeaf(tabs, 0, +1, whole: false));       // into Group at its first
        Assert.Equal((1, (int?)1), MenuPane.StepLeaf(tabs, 1, +1, whole: false));       // X → Y
        Assert.Equal((2, (int?)null), MenuPane.StepLeaf(Grouped(0, 1).Tabs!, 1, +1, whole: false));   // Y → Three
        Assert.Equal((1, (int?)1), MenuPane.StepLeaf(tabs, 2, -1, whole: false));       // back into Group at its last
        Assert.Equal((0, (int?)null), MenuPane.StepLeaf(tabs, 1, -1, whole: false));    // X ← One
        Assert.Equal((1, (int?)null), MenuPane.StepLeaf(tabs, 0, +1, whole: true));     // Tab: Group on the one it holds
        Assert.Equal((2, (int?)null), MenuPane.StepLeaf(tabs, 1, +1, whole: true));     // Tab past it
        Assert.Equal((0, (int?)null), MenuPane.StepLeaf(tabs, 2, +1, whole: false));    // wraps
        var flat = Tabbed().Tabs!;
        Assert.Equal(MenuPane.StepLeaf(flat, 2, +1, whole: true), MenuPane.StepLeaf(flat, 2, +1, whole: false));   // no sub-tabs: the same
    }

    [Fact]
    public async Task TheArrowsWalkEverySubTab_TabKeepsTheOneShown_AndThePickSaysWhich()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Right, Keys.Right, Keys.Right);        // X, Y, Three
        Push(Keys.ShiftTab, Keys.ShiftTab, Keys.Tab);    // Group (Y kept), One, Group again
        Push(Keys.Enter);

        Assert.Equal(new MenuPick(1, 0, Sub: 1), await menu.PickAsync(Grouped(), 0, CancellationToken.None));
        Assert.Equal([0, 1, 0], menu.ShownSubs);

        string strip = Titled("Settings │ One · Group · Three ");
        Assert.Contains("\n" + strip + "\n" + SubStrip + "\n \n▸ x1\n  x2\n" + Rule(40), Output);   // X: the second strip's row counted in the height
        Assert.Contains("\n" + strip + "\n" + SubStrip + "\n \n▸ y1\n \n" + Rule(40) + "\ny keys", Output);
        Assert.Contains("\n" + strip + "\n \n▸ d\n \n \n" + Rule(40), Output);    // Three: padded by the strip's row too
        menu.Close();
    }

    /// <summary>"Settings │ One · Group · Three ", the second strip at row 101: X at columns 12–14, the dot 15, Y 16–18.</summary>
    [Fact]
    public async Task AClickOnASubTabsTitle_SwitchesToIt_AndOnTheGroupsTitle_OpensItsFirst()
    {
        // 2026-12-13, the user's ask: back on a group by a click, its first tab shows, not the one left on.
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(18, 100);                        // Group: X
        input.PushClick(11, 101);                        // the hook: nothing
        input.PushClick(17, 101);                        // Y
        input.PushClick(18, 100);                        // Group, the one on show: Y stays
        input.PushClick(12, 100);                        // One
        input.PushClick(18, 100);                        // Group: X, its first
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(1, 0, Sub: 0), await menu.PickAsync(Grouped(), 0, CancellationToken.None));
        Assert.Equal([0, 0, 0], menu.ShownSubs);
        Assert.Contains("\n" + SubStrip + "\n \n▸ y1\n", Output);
        menu.Close();
    }

    [Fact]
    public async Task AfterAClickOnASubTab_TabAwayAndBack_KeepsIt()
    {
        // The keys keep the group's tab (2026-12-13: the user is happy with them); only a click on the group's title resets it.
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(18, 100);                        // Group: X
        input.PushClick(17, 101);                        // Y
        input.Push(Keys.ShiftTab);                       // One
        input.Push(Keys.Tab);                            // Group: Y kept
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(1, 0, Sub: 1), await menu.PickAsync(Grouped(), 0, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public async Task EveryTab_KeepsTheTallestTabsHeight_TheBlankUnderTheList()
    {
        // 2026-10-01, the user's ask: the pane jumped up and down as one tabbed through /settings.
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Right, Keys.Right, Keys.Escape);

        Assert.Null(await menu.PickAsync(Tabbed(), 0, CancellationToken.None));

        string strip = Titled("Settings │ One · Two · Three ");
        Assert.Contains("\n" + strip + "\n \n▸ a\n  b\n \n" + Rule(40), Output);       // One: two rows and a blank
        Assert.Contains("\n" + strip + "\n \n▸ c\n \n \n" + Rule(40), Output);         // Two: one row and two
        Assert.Contains("\n" + strip + "\n \n▸ d\n  e\n  f\n" + Rule(40), Output);     // Three, the tallest: none
        menu.Close();
    }

    [Fact]
    public async Task APage_WithoutTabs_IsNotPadded()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Escape);

        Assert.Null(await menu.PickAsync(Page("one"), 0, CancellationToken.None));

        Assert.Contains("\n" + Titled("Settings") + "\n \n▸ one\n" + Rule(40), Output);
        menu.Close();
    }

    private static string[] Numbered(int count) => Enumerable.Range(0, count).Select(i => "r" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    [Theory]
    // Menus max height on a 24-row window (2026-10-01): the title and the spacer, then the rest of the content rows the
    // height leaves — half 12 − 3 = 9, three-quarters 18 − 3 = 15, full-screen 24 − 4 = 20 — the more row the last.
    [InlineData("half-screen", 6)]
    [InlineData("three-quarters", 12)]
    [InlineData("full-screen", 17)]
    public async Task MenusMaxHeight_CapsThePane_AndTheListScrollsInside(string height, int shown)
    {
        _console.Profile.Height = 24;
        using var pane = Pane();
        pane.MenuHeight = () => height;
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Escape);

        Assert.Null(await menu.PickAsync(Page(Numbered(30)), 0, CancellationToken.None));

        string rows = string.Concat(Numbered(shown).Select((r, i) => (i == 0 ? "▸ " : "  ") + r + "\n"));
        Assert.Contains("\n" + Titled("Settings") + "\n \n" + rows + "  " + MenuPane.MoreHint(0, shown, 30) + "\n" + Rule(40), Output);
        menu.Close();
    }

    [Fact]
    public async Task ATabTallerThanTheCap_Scrolls_AndTheOthersFillTheCap()
    {
        _console.Profile.Height = 24;
        using var pane = Pane();
        pane.MenuHeight = () => "half-screen";
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Right, Keys.Escape);
        var page = MenuPage.Tabbed("Settings", [new MenuTab("Long", Numbered(30)), new MenuTab("Short", ["c"])], 0, "hint");

        Assert.Null(await menu.PickAsync(page, 0, CancellationToken.None));

        // Half of 24 less the rules and hint: 9 content rows, the strip and the spacer two of them, so seven under them.
        string strip = Titled("Settings │ Long · Short ");
        Assert.Contains("\n" + strip + "\n \n▸ r0\n  r1\n  r2\n  r3\n  r4\n  r5\n  " + MenuPane.MoreHint(0, 6, 30) + "\n" + Rule(40), Output);
        Assert.Contains("\n" + strip + "\n \n▸ c\n \n \n \n \n \n \n" + Rule(40), Output);
        menu.Close();
    }

    [Fact]
    public async Task LeftAndShiftTab_GoBack_AndWrap()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Left, Keys.Down, Keys.ShiftTab, Keys.Enter);

        MenuPick? picked = await menu.PickAsync(Tabbed(), 1, CancellationToken.None);

        // Left from One wraps to Three; Down there; Shift+Tab back to Two, its first row.
        Assert.Equal(new MenuPick(1, 0), picked);
        Assert.Contains("\n▸ d\n  e\n  f\n", Output);
        Assert.Contains("\n  d\n▸ e\n  f\n", Output);
        Assert.Contains("\n▸ c\n \n \n" + Rule(40), Output);
        menu.Close();
    }

    [Fact]
    public async Task ATabbedPage_ReturnsTheTabItEndedOn_WithTheRowWithinIt()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Right, Keys.Right, Keys.End, Keys.Enter);

        Assert.Equal(new MenuPick(2, 2), await menu.PickAsync(Tabbed(), 0, CancellationToken.None));

        // Opened on the tab asked for, with the cursor where the caller left it.
        Push(Keys.Enter);
        Assert.Equal(new MenuPick(2, 1), await menu.PickAsync(Tabbed(2), 1, CancellationToken.None));
        Assert.Contains("\n  d\n▸ e\n  f\n", Output);
        menu.Close();
    }

    [Fact]
    public async Task ASingleTab_IgnoresTheTabKeys_AndTheStripStillShows()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var page = MenuPage.Tabbed("Settings", [new MenuTab("Only", ["a", "b"])], 0, "hint");
        Push(Keys.Down, Keys.Right, Keys.Tab, Keys.Left, Keys.ShiftTab, Keys.Enter);

        int mark = Output.Length;
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(page, 0, CancellationToken.None));

        Assert.Contains("\n" + Titled("Settings │ Only ") + "\n \n▸ a\n  b\n", Output);
        // Two draws: the open and the Down; none of the four tab keys redrew.
        Assert.Equal(2, CountOf(Output[mark..], "\n" + Titled("Settings │ Only ") + "\n"));
        menu.Close();
    }

    [Fact]
    public async Task SwitchingTabs_DropsTheStatusLines()
    {
        // A tab switch ends the action that wrote the status (2026-09-20, the user's ask): the
        // other tab draws with the spacer, and a click on a tab title drops it the same way.
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        menu.Notice("saved");
        Push(Keys.Right, Keys.Enter);

        Assert.Equal(new MenuPick(1, 0), await menu.PickAsync(Tabbed(), 0, CancellationToken.None));

        PaneMessage.AssertOnRule(Output, "saved", "\n" + Titled("Settings │ One · Two · Three ") + "\n \n▸ a\n  b\n");
        Assert.Contains("\n" + Titled("Settings │ One · Two · Three ") + "\n \n▸ c\n", Output);
        Assert.DoesNotContain(PaneMessage.Drawings(Output, "saved"), d => d.Contains("▸ c\n", StringComparison.Ordinal));
        Assert.Empty(menu.Status);
        menu.Close();
    }

    [Fact]
    public async Task EditAsync_OnATabbedPage_KeepsTheStrip()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var input = new InputLine(pane, _keys);
        Push(Keys.Char('x'), Keys.Enter);

        var result = await menu.EditAsync(Tabbed(2) with { Hint = "Enter = save · Esc = back" }, 1, input, "", allowEmpty: false, CancellationToken.None);

        Assert.Equal("x", Assert.IsType<InputResult.Submitted>(result).Text);
        Assert.Contains(Rule(40) + "\n" + Titled("Settings │ One · Two · Three ") + "\n \n  d\n▸ e\n  f\n \n› \n" + Rule(40) + "\nEnter = save · Esc = back", Output);
        menu.Close();
    }

    /// <summary>"Settings │ One · Two · Three ": One is columns 10–14, the dot 15, Two 16–20, the dot 21, Three 22–28; the strip is buffer row 100.</summary>
    [Fact]
    public async Task AClickOnATabTitle_SwitchesToIt_TheLabelAndTheGapsDoNothing()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.Push(Keys.Down);                           // "b" on One
        input.PushClick(3, 100);                         // the label
        input.PushClick(21, 100);                        // the dot after Two
        input.PushClick(18, 100, MouseButton.Right);     // a right click on Two
        input.PushClick(18, 100);                        // Two: its first row
        input.PushClick(18, 100);                        // again: the active tab, nothing to draw
        input.PushClick(28, 100);                        // Three
        input.PushClick(0, 103);                         // "e": the rows still start under the spacer
        input.Push(Keys.Enter);

        int mark = Output.Length;
        Assert.Equal(new MenuPick(2, 1), await menu.PickAsync(Tabbed(), 0, CancellationToken.None));

        // Five draws: the open, Down, Two, Three, the row click.
        Assert.Equal(5, CountOf(Output[mark..], "\n" + Titled("Settings │ One · Two · Three ") + "\n"));
        Assert.Contains("\n  a\n▸ b\n", Output);
        Assert.Contains("\n \n▸ c\n \n \n" + Rule(40), Output);
        Assert.Contains("\n \n▸ d\n  e\n  f\n", Output);
        Assert.Contains("\n  d\n▸ e\n  f\n", Output);
        menu.Close();
    }

    /// <summary>
    /// At 30 columns "Settings │ One · Two · Three " does not fit (2026-09-27): Three takes a second strip
    /// row at column 10, under One, the label's bar carried down beside it; the × stays on the first; the spacer moves to 102 and the rows start at
    /// 103, where a click still lands on the row it shows.
    /// </summary>
    [Fact]
    public async Task AStripOnTwoRows_LinesUpUnderTheFirstTitle_AndBothRowsAndTheListTakeClicks()
    {
        _console.Profile.Width = 30;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(4, 101);                         // the indent under the label: nothing
        input.PushClick(12, 101);                        // Three
        input.PushClick(0, 104);                         // "e"
        input.Push(Keys.Enter);

        int mark = Output.Length;
        Assert.Equal(new MenuPick(2, 1), await menu.PickAsync(Tabbed(), 0, CancellationToken.None));

        string strip = "\n" + Titled("Settings │ One · Two ", 30) + "\n         │ Three \n \n";
        Assert.Equal(3, CountOf(Output[mark..], strip));     // the open, Three, the row click
        Assert.Contains(strip + "▸ d\n  e\n  f\n", Output);
        Assert.Contains(strip + "  d\n▸ e\n  f\n", Output);
        menu.Close();
    }

    [Fact]
    public async Task AClickOnAFlatPagesTitle_ChangesNothing()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(3, 100);
        input.Push(Keys.Enter);

        int mark = Output.Length;
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));
        Assert.Equal(1, CountOf(Output[mark..], "\n" + Titled("Settings") + "\n"));
        menu.Close();
    }

    /// <summary>
    /// A one-list page's buttons (2026-09-21): drawn after the title, a bar before each (2026-12-20)
    /// ("Settings │ ⊠ clear │ ✎ edit "; ⊠ clear is columns 11–17, the second bar 19, ✎ edit 21–26); a click on one
    /// returns the pick with Button set and the cursor's row, its key (either case) the same, the
    /// status cleared; the label, a gap and a keyless button's letter are nothing. A tabbed page
    /// ignores them.
    /// </summary>
    [Fact]
    public async Task AClickOnAButton_OrItsKey_ReturnsTheButton_TheLabelAndTheGapsDoNothing()
    {
        var page = Page("one", "two") with { Buttons = [new MenuButton("⊠ clear", 'c'), new MenuButton("✎ edit", null)] };
        Assert.Equal(TabStrips.Row("Settings", "⊠ clear", "✎ edit"), Markup.Remove(MenuPane.TopMarkup(page)));
        Assert.Equal(MenuPane.TitleMarkup("Settings"), MenuPane.TopMarkup(Page("one")));
        Assert.Equal(MenuPane.TitleMarkup("Settings"), MenuPane.TopMarkup(Page("one") with { Buttons = [] }));
        Assert.Equal(0, MenuPane.ButtonFor(page.Buttons!, 'c'));
        Assert.Equal(0, MenuPane.ButtonFor(page.Buttons!, 'C'));
        Assert.Null(MenuPane.ButtonFor(page.Buttons!, 'e'));

        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        menu.Notice("a status");
        input.Push(Keys.Down);                           // the cursor on "two"
        input.PushClick(3, 100);                         // the label
        input.PushClick(19, 100);                        // the bar between
        input.Push(Keys.Char('e'));                      // a keyless button's letter: swallowed
        input.PushClick(25, 100);                        // ✎ edit

        int mark = Output.Length;
        Assert.Equal(new MenuPick(0, 1, Button: 1), await menu.PickAsync(page, 0, CancellationToken.None));
        PaneMessage.AssertOnRule(Output[mark..], "a status", "\n" + Titled("Settings │ ⊠ clear │ ✎ edit ") + "\n \n  one\n▸ two\n");
        Assert.Empty(menu.Status);

        input.PushClick(12, 100);                        // ⊠ clear
        Assert.Equal(new MenuPick(0, 1, Button: 0), await menu.PickAsync(page, 1, CancellationToken.None));
        input.Push(Keys.Char('C'));
        Assert.Equal(new MenuPick(0, 0, Button: 0), await menu.PickAsync(page, 0, CancellationToken.None));

        // A tabbed page: the strip is the tabs', the key a plain swallow, Enter the row.
        input.Push(Keys.Char('c'), Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Tabbed() with { Buttons = page.Buttons }, 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>
    /// A notes row (2026-12-06, <see cref="MenuPage.Notes"/>, <c>/server</c>'s legend): drawn as plain text with no pointer and no rule, never a stop:
    /// ↓ passes it and a click on it is a miss. A blank row is no stop on such a page either; a section's top shows its notes too (<see cref="MenuPage.LeadRow"/>).
    /// </summary>
    [Fact]
    public async Task ANotesRow_IsPlainText_TheArrowsAndAClickPassIt()
    {
        var page = Page("one", "a note", "two") with { Notes = new HashSet<int> { 1 } };
        Assert.True(page.IsStop(0));
        Assert.False(page.IsStop(1));
        Assert.True(page.IsStop(2));
        Assert.Equal(1, page.LeadRow(2));
        Assert.False((Page("one", "", "two") with { Notes = new HashSet<int>() }).IsStop(1));
        Assert.True(Page("one", "", "two").IsStop(1));   // a page with neither: every row a stop, as ever

        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(4, 103);                         // the note: a miss
        input.Push(Keys.Down);                           // past the note, onto two
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(page, 0, CancellationToken.None));
        Assert.Contains("\n▸ one\n  a note\n  two\n", Output);
        Assert.Contains("\n  one\n  a note\n▸ two\n", Output);
        menu.Close();
    }

    /// <summary>
    /// Pinned rows (2026-12-12, the user's ask: Settings › Embedded models' KV and filter rows scrolled off with the models): the first rows hold still at
    /// the top, the window scrolls under them, the cursor never lands on them, their button keeps its key, and the more line counts the scrolled rows
    /// alone; a room too short for them and three rows draws the page as with none.
    /// </summary>
    [Fact]
    public async Task PinnedRows_HoldStill_TheModelsScrollUnderThem()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        string[] rows = ["", "pinned note", .. Enumerable.Range(1, 10).Select(i => "m" + i)];
        var page = Page(rows) with { Buttons = [new MenuButton("clear", 'c')], Notes = new HashSet<int> { 0, 1 }, ButtonsAt = 0, PinnedRows = 2 };
        Push(Keys.Up, Keys.Enter);   // from m1 up: wraps to the last model, never onto the pinned rows

        Assert.Equal(new MenuPick(0, 11), await menu.PickAsync(page, 2, CancellationToken.None));
        Assert.Contains("  pinned note\n▸ m1\n  m2\n  m3\n  " + MenuPane.MoreHint(0, 3, 10) + "\n", Output);   // opened: the pinned rows over the first models
        Assert.Contains("  pinned note\n  m8\n  m9\n▸ m10\n  " + MenuPane.MoreHint(7, 3, 10) + "\n", Output);   // scrolled: still on top
        Assert.Contains("clear", Output);

        Push(Keys.Char('c'));   // the pinned row's button, by its key
        Assert.Equal(new MenuPick(0, 11, Button: 0), await menu.PickAsync(page, 11, CancellationToken.None));

        Push(Keys.Enter);   // four pinned rows and three more don't fit the room: the page as with none, the more line counting every row
        Assert.Equal(new MenuPick(0, 11), await menu.PickAsync(page with { PinnedRows = 4 }, 11, CancellationToken.None));
        Assert.Contains("▸ m10\n  " + MenuPane.MoreHint(7, 5, 12) + "\n", Output);
        menu.Close();
    }

    /// <summary>
    /// The buttons on a list row (2026-12-06, <see cref="MenuPage.ButtonsAt"/>, <c>/server</c>'s filters under its Embedded heading): the title keeps the
    /// title alone, the row draws them from the pointer's column (" clear " columns 2–8, the dot 9, " edit " 10–15 on the screen), one click
    /// presses one, a click between them or on the title is nothing, the key still presses it, and the cursor passes the row.
    /// </summary>
    [Fact]
    public async Task ButtonsOnARow_DrawThere_AClickPressesOne_TheTitleHasNone()
    {
        var page = Page("one", "", "two") with { Buttons = [new MenuButton("clear", 'c'), new MenuButton("edit", null, On: true)], Notes = new HashSet<int> { 1 }, ButtonsAt = 1 };
        Assert.Equal(MenuPane.TitleMarkup("Settings"), MenuPane.TopMarkup(page));
        Assert.Equal([MenuPane.TitleMarkup("Settings")], MenuPane.TopRows(page, 40));
        Assert.Contains($"[{Theme.TabLit.ToMarkup()}]edit[/]", InfoPane.ButtonRowMarkup(["clear", "edit"], new HashSet<int> { 1 }));
        Assert.Equal(" clear · edit ", Markup.Remove(InfoPane.ButtonRowMarkup(["clear", "edit"], new HashSet<int>())));
        Assert.Equal(0, InfoPane.ButtonRowAt(["clear", "edit"], 0));
        Assert.Equal(0, InfoPane.ButtonRowAt(["clear", "edit"], 6));
        Assert.Null(InfoPane.ButtonRowAt(["clear", "edit"], 7));   // the dot
        Assert.Equal(1, InfoPane.ButtonRowAt(["clear", "edit"], 8));
        Assert.Equal(1, InfoPane.ButtonRowAt(["clear", "edit"], 13));
        Assert.Null(InfoPane.ButtonRowAt(["clear", "edit"], 14));

        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(12, 100);                        // the title: no buttons there now
        input.PushClick(8, 103);                         // the dot between: a miss (one cell's lead since 2026-12-10)
        input.PushClick(12, 103);                        // edit
        Assert.Equal(new MenuPick(0, 0, Button: 1), await menu.PickAsync(page, 0, CancellationToken.None));
        Assert.Contains("\n" + Titled("Settings") + "\n", Output);
        Assert.Contains("\n▸ one\n  clear · edit", Output);   // the first title in the rows' first column (2026-12-10, the user's ask)

        input.PushClick(5, 103);                         // clear
        Assert.Equal(new MenuPick(0, 0, Button: 0), await menu.PickAsync(page, 0, CancellationToken.None));
        input.Push(Keys.Char('c'));                      // its key, wherever the cursor is
        Assert.Equal(new MenuPick(0, 2, Button: 0), await menu.PickAsync(page, 2, CancellationToken.None));
        input.Push(Keys.Down, Keys.Enter);               // past the buttons' row
        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(page, 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>
    /// A button tied to one tab (2026-11-20, plan idempotent-mixing-ripple: <c>/mcp</c> › Servers' <c>a</c>): its key presses it on that tab
    /// of a page without <see cref="MenuPage.TabButtons"/>, and on another tab, one with a filter, the letter goes into the filter. The
    /// strip is the tabs' alone, its badge kept.
    /// </summary>
    [Fact]
    public async Task AButtonTiedToATab_IsAKeyThereAlone_AndTheStripKeepsItsBadges()
    {
        var tabs = new MenuTab[] { new("One", ["a", "b"]), new("Two", ["c"]) { Filter = "" }, new("Three", ["d"]) { Badge = "¹" } };
        MenuPage Shown(int tab) => MenuPage.Tabbed("Settings", tabs, tab, "h") with { Buttons = [new MenuButton("ask", 'a') { Hidden = true, Tab = 0 }] };
        Assert.Equal(MenuPane.TopMarkup(MenuPage.Tabbed("Settings", tabs, 0, "h")), MenuPane.TopMarkup(Shown(0)));
        Assert.Equal(0, MenuPane.ButtonFor(Shown(0).Buttons!, 'a', 0));
        Assert.Null(MenuPane.ButtonFor(Shown(0).Buttons!, 'a', 1));
        Assert.Equal(0, MenuPane.ButtonFor(Shown(0).Buttons!, 'a', null));   // a one-list page passes none over

        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.Push(Keys.Down, Keys.Char('a'));
        Assert.Equal(new MenuPick(0, 1, Button: 0), await menu.PickAsync(Shown(0), 0, CancellationToken.None));

        input.Push(Keys.Char('a'));
        Assert.Equal(new MenuPick(1, 0, Filter: "a"), await menu.PickAsync(Shown(1), 0, CancellationToken.None));

        input.Push(Keys.Char('a'), Keys.Enter);   // the third tab: no filter, the button not its own, the letter swallowed
        Assert.Equal(new MenuPick(2, 0), await menu.PickAsync(Shown(2), 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>The × at the first row's right edge (columns 37–39 at width 40) is ESC: null, the pane still open; a click just left of it is the title, nothing (2026-09-18).</summary>
    [Fact]
    public async Task AClickOnTheCloseGlyph_IsEsc_OnAFlatAndATabbedPage()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(36, 100);                        // the last cell of the padding: nothing
        input.PushClick(38, 100);                        // the glyph
        input.Push(Keys.Enter);                          // never read

        Assert.Null(await menu.PickAsync(Page("one", "two"), 1, CancellationToken.None));
        Assert.True(pane.OverlayOpen);
        Assert.True(input.IsAvailable);
        input.Read();                                    // the Enter

        input.Push(Keys.Down);
        input.PushClick(39, 100);                        // the last column counts too
        Assert.Null(await menu.PickAsync(Tabbed(), 0, CancellationToken.None));
        Assert.Contains("\n" + Titled("Settings │ One · Two · Three ") + "\n \n  a\n▸ b\n", Output);
        Assert.True(pane.OverlayOpen);
        menu.Close();
        Assert.False(pane.OverlayOpen);
    }

    /// <summary>Under a typed edit the line reads the clicks: the × is the ESC key there too — Cancelled, the saved value kept (2026-09-18).</summary>
    [Fact]
    public async Task EditAsync_AClickOnTheCloseGlyph_CancelsLikeEsc()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var line = new InputLine(pane, keys);
        // The overlay's five rows (title, spacer, one, two, the blank over the slot since 2026-12-09) sit above the input row the cursor is on: the title at 95.
        input.Push(Keys.Char('x'));
        input.PushClick(38, 95);
        input.Push(Keys.Enter);                          // never read

        Assert.IsType<InputResult.Cancelled>(await menu.EditAsync(Page("one", "two"), 1, line, "old", allowEmpty: false, CancellationToken.None));
        Assert.True(menu.IsOpen);
        Assert.True(input.IsAvailable);
        input.Read();

        // A click on the title's text, or on the row above the slot, is not the glyph: the edit goes on and Enter submits.
        input.PushClick(3, 95);
        input.PushClick(38, 99);
        input.Push(Keys.Enter);
        Assert.Equal("old", Assert.IsType<InputResult.Submitted>(await menu.EditAsync(Page("one", "two"), 1, line, "old", allowEmpty: false, CancellationToken.None)).Text);
        menu.Close();
    }

    /// <summary>The more row pages (2026-10-14, the user's ask): no ▲ on the first page, so its cell is nothing; the ▼'s side a page down.</summary>
    [Fact]
    public async Task AClickOnTheMoreRow_Pages_ABlankArrowIsNothing()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var rows = Enumerable.Range(1, 10).Select(i => "row " + i).ToArray();
        // Opened on row 1: rows 1–5 at 102–106, the more row "  ▼ 1–5 of 10" at 107 ("▲"'s place a space).
        input.PushClick(2, 107);                         // the ▲'s blank: nothing
        input.PushClick(6, 107);                         // the count, the ▼'s side: a page down, row 6
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 5), await menu.PickAsync(Page(rows), 0, CancellationToken.None));
        Assert.Contains(MenuPane.MoreHint(0, 5, 10), Output);
        menu.Close();
    }

    /// <summary>A right-click on a page with a filter pastes the clipboard's first line there, as Ctrl+V's paste does (2026-10-14, the user's call); without a filter it is nothing.</summary>
    [Fact]
    public async Task ARightClick_PastesIntoTheFilter_OnlyWhereThereIsOne()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys, clipboard: () => "fox\nbar");
        input.PushClick(5, 102, MouseButton.Right);

        var picked = await menu.PickAsync(Page("one", "two") with { Filter = "" }, 0, CancellationToken.None);

        Assert.Equal("fox", picked!.Value.Filter);
        input.PushClick(5, 102, MouseButton.Right);      // no filter on this page: nothing
        input.Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));
        menu.Close();
    }

    [Theory]
    [InlineData(0, 2, null)]    // the first page: no ▲, the pointer's blank and its cell are nothing
    [InlineData(0, 3, 1)]       // the ▼
    [InlineData(0, 12, 1)]      // the count after it
    [InlineData(5, 0, -1)]      // a middle page: the lead and the ▲ page up
    [InlineData(5, 2, -1)]
    [InlineData(5, 3, 1)]
    [InlineData(15, 3, null)]   // the last page: no ▼
    [InlineData(15, 1, -1)]
    public void MoreStep_IsTheArrowsColumns(int first, int x, int? step) =>
        Assert.Equal(step, MenuPane.MoreStep(x, MenuPane.NoPointer, first, 5, 20));

    [Fact]
    public void MoreStep_WithNoLead_StartsAtColumnZero()
    {
        Assert.Equal(-1, MenuPane.MoreStep(0, "", 5, 5, 20));   // the info panes' row: the ▲ at 0
        Assert.Equal(1, MenuPane.MoreStep(1, "", 5, 5, 20));
        Assert.Null(MenuPane.MoreStep(0, "", 0, 5, 20));
    }

    // ── The mouse ───────────────────────────────────────────────────────────

    /// <summary>A pane whose cursor row the geometry reports (the click's frame) over a scripted source that carries clicks.</summary>
    private (ScreenPane Pane, ScriptedInput Input, KeySource Keys) ClickablePane(int cursorTop)
    {
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => cursorTop), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        return (pane, input, new KeySource(input, TimeSpan.FromMilliseconds(1)));
    }

    // ── The side column (2026-10-02, the theme pickers' preview) ─────────────

    /// <summary>A side that names the row it was asked for and each of its own rows: "side 1:2" is the third row beside row 1.</summary>
    private static MenuPage Sided(params string[] rows) =>
        Page(rows) with { Side = (row, width, count) => Enumerable.Range(0, count).Select(i => (IRenderable)new Text($"side {row}:{i} w{width}")).ToList() };

    [Fact]
    public void SideWidth_LeavesTheListItsCells_UpToTheCap_AndNoneWhenNarrow()
    {
        Assert.Equal(0, MenuPane.SideWidth(40));
        Assert.Equal(0, MenuPane.SideWidth(1 + MenuPane.SideMinListWidth + MenuPane.SideGap + MenuPane.SideMinWidth - 1));
        Assert.Equal(MenuPane.SideMinWidth, MenuPane.SideWidth(1 + MenuPane.SideMinListWidth + MenuPane.SideGap + MenuPane.SideMinWidth));
        Assert.Equal(61, MenuPane.SideWidth(100));
        Assert.Equal(MenuPane.SideMaxWidth, MenuPane.SideWidth(240));
    }

    /// <summary>At 100 columns the side is 61 cells and the list 36: each row under the title is the list's part, two blanks, the side's line.</summary>
    [Fact]
    public async Task ASideColumn_ShowsBesideTheList_FollowsTheCursor_AndFillsItsRows()
    {
        _console.Profile.Width = 100;
        _console.Profile.Height = 30;
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Down, Keys.Enter);

        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Sided("one", "two", "three"), 0, CancellationToken.None));

        static string Beside(string list, string side) => list + new string(' ', 36 - TextCells.Width(list) + MenuPane.SideGap) + side + " w61";
        Assert.Contains(Titled("Settings", 100) + "\n" + Beside(" ", "side 0:0") + "\n" + Beside("▸ one", "side 0:1") + "\n" + Beside("  two", "side 0:2") + "\n", Output);
        Assert.Contains(Beside("  one", "side 1:1") + "\n" + Beside("▸ two", "side 1:2") + "\n", Output);
        // Three rows and the spacer, padded to SideMinRows for the side.
        Assert.Contains("side 1:" + (MenuPane.SideMinRows - 1) + " w61", Output);
        Assert.DoesNotContain("side 1:" + MenuPane.SideMinRows + " ", Output);
        menu.Close();
    }

    /// <summary>
    /// <see cref="MenuPage.SideAtList"/> (2026-12-20, the user's ask: the picture's top in line with the list's first row): the column's first line is
    /// beside the list's first row, the spacer row over it has none, and the column gets the rows from there; a status line in the spacer's place
    /// moves nothing.
    /// </summary>
    [Fact]
    public async Task ASideColumnAtTheList_StartsBesideItsFirstRow_AndAStatusMovesNothing()
    {
        _console.Profile.Width = 100;
        _console.Profile.Height = 30;
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var asked = new List<int>();
        var page = Page("one", "two", "three") with
        {
            SideAtList = true,
            Side = (row, width, count) =>
            {
                asked.Add(count);
                return Enumerable.Range(0, count).Select(i => (IRenderable)new Text($"side {row}:{i} w{width}")).ToList();
            },
        };
        Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page, 0, CancellationToken.None));

        static string Beside(string list, string side) => list + new string(' ', 36 - TextCells.Width(list) + MenuPane.SideGap) + side + " w61";
        Assert.Contains(Titled("Settings", 100) + "\n \n" + Beside("▸ one", "side 0:0") + "\n" + Beside("  two", "side 0:1") + "\n", Output);
        Assert.Equal(MenuPane.SideMinRows - 1, asked[0]);   // SideMinRows under the title, less the spacer over the list
        menu.Close();

        asked.Clear();
        menu.Notice("saved");
        Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page, 0, CancellationToken.None));
        Assert.Contains(Beside("▸ one", "side 0:0"), Output[Output.LastIndexOf("saved", StringComparison.Ordinal)..]);
        Assert.All(asked, count => Assert.Equal(MenuPane.SideMinRows - 1, count));
        menu.Close();
    }

    /// <summary>
    /// A double-click on what the side column shows (2026-12-20, <see cref="MenuPage.SideHit"/>, the user's ask) is a pick of its own, the row still the
    /// cursor's. One click, a second too late, one on the list first, a cell the page doesn't say and a page that says none are nothing: the Enter
    /// after them is what comes back. At 100 columns the list is 36 cells, so the column starts at 38; the strip is buffer row 100.
    /// </summary>
    [Theory]
    [InlineData("twice", true)]
    [InlineData("once", false)]
    [InlineData("late", false)]
    [InlineData("list first", false)]
    [InlineData("miss", false)]
    [InlineData("a miss between", false)]
    [InlineData("the gap", false)]
    [InlineData("no hit test", false)]
    public async Task ADoubleClick_OnTheSideColumn_IsAPick_WhereThePageSaysSo(string clicks, bool picked)
    {
        _console.Profile.Width = 100;
        _console.Profile.Height = 30;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var asked = new List<(int X, int Y)>();
        var page = Sided("one", "two", "three") with
        {
            SideHit = clicks == "no hit test" ? null : (x, y) =>
            {
                asked.Add((x, y));
                return x is >= 0 and < 10 && y == 3;
            },
        };
        const int x = 38 + 4, y = 100 + 1 + 3;   // the column's fifth cell, its fourth row under the strip
        bool waited = false;
        input.OnWait = () =>
        {
            if (clicks == "late" && !waited)
            {
                waited = true;
                _time.Advance(DoubleClick.Interval + TimeSpan.FromMilliseconds(1));
                input.PushClick(x, y);
                input.Push(Keys.Enter);
            }
        };
        input.Push(Keys.Down);
        switch (clicks)
        {
            case "twice" or "no hit test":
                input.PushClick(x, y).PushClick(x + 1, y);
                break;
            case "once" or "late":
                input.PushClick(x, y);
                break;
            case "list first":
                input.PushClick(2, 103).PushClick(x, y);   // "two", the cursor's own row
                break;
            case "miss":
                input.PushClick(x + 10, y).PushClick(x + 10, y).PushClick(x, y + 1).PushClick(x, y + 1);
                break;
            case "the gap":
                input.PushClick(37, y).PushClick(37, y);
                break;
            default:
                input.PushClick(x, y).PushClick(x, y + 1).PushClick(x, y);
                break;
        }

        if (clicks != "late")
        {
            input.Push(Keys.Enter);
        }

        Assert.Equal(new MenuPick(0, 1, OnSide: picked), await menu.PickAsync(page, 0, CancellationToken.None));

        if (clicks == "twice")
        {
            Assert.Equal([(4, 3), (5, 3)], asked);
        }

        menu.Close();
    }

    /// <summary>
    /// A page's own SideRows (2026-11-24, the /theme edit pane's preview fills the pane): the side is asked for that many rows under the title,
    /// the footer band included, within the cap; a smaller window clamps it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SideRows_AsksTheSideForThem_BandIncluded_WithinTheCap(bool footer)
    {
        _console.Profile.Width = 100;
        _console.Profile.Height = 50;
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Enter);
        var page = Sided("one", "two", "three") with { SideRows = 20, Footer = footer ? (_, _) => new MenuFooter("band") : null, FooterRows = footer ? 8 : 0 };

        await menu.PickAsync(page, 0, CancellationToken.None);

        Assert.Contains("side 0:19 w61", Output);
        Assert.DoesNotContain("side 0:20 ", Output);   // not 20 plus the band's 9
        menu.Close();
    }

    [Fact]
    public async Task SideRows_AreClampedByASmallWindow()
    {
        _console.Profile.Width = 100;
        _console.Profile.Height = 20;
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Enter);

        await menu.PickAsync(Sided("one", "two", "three") with { SideRows = 40 }, 0, CancellationToken.None);

        Assert.DoesNotContain("side 0:39 ", Output);
        menu.Close();
    }

    /// <summary>A page's FooterRows (2026-11-24, the /theme edit pane's taller band): that many slab rows; 0 is the pane's five.</summary>
    [Theory]
    [InlineData(8, 8)]
    [InlineData(0, MenuPane.FooterRows)]
    public async Task FooterRows_SetTheBandsSlabRows(int asked, int drawn)
    {
        _console.Profile.Height = 40;
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Enter);
        string text = string.Join('\n', Enumerable.Range(1, 8).Select(i => "band" + i));

        await menu.PickAsync(Page("one", "two") with { Footer = (_, _) => new MenuFooter(text) { KeepLines = true }, FooterRows = asked }, 0, CancellationToken.None);

        int shown = Enumerable.Range(1, 8).Count(i => Output.Contains("band" + i + " ", StringComparison.Ordinal));
        Assert.Equal(drawn == 8 ? 8 : drawn - 1, shown);   // five rows: four lines and the pane's "+4 more"
        Assert.Equal(drawn < 8, Output.Contains(MenuPane.MoreLines(8 - (drawn - 1)), StringComparison.Ordinal));
        menu.Close();
    }

    /// <summary>
    /// The last-7 review's #55: on a short pane the footer band gives way so the list keeps three rows and the more row; never under one slab
    /// row, and never more than the page asks for.
    /// </summary>
    [Fact]
    public void SlabRows_GiveWayToTheList_OnAShortPane()
    {
        var page = Page("1", "2", "3", "4", "5") with { Footer = (_, _) => new MenuFooter("x") };
        Assert.Equal(MenuPane.FooterRows, MenuPane.SlabRows(page, 40, 3));
        Assert.Equal(8, MenuPane.SlabRows(page with { FooterRows = 8 }, 40, 3));
        Assert.Equal(2, MenuPane.SlabRows(page, 10, 3));   // 10 − 3 header − 1 rule − 4 kept
        Assert.Equal(1, MenuPane.SlabRows(page, 6, 3));
        Assert.Equal(4, MenuPane.SlabRows(Page("one", "two") with { Footer = (_, _) => new MenuFooter("x") }, 10, 3));   // a two-row list keeps two
    }

    [Fact]
    public async Task AShortPane_KeepsTheListsRows_UnderAFooterPage()
    {
        _console.Profile.Height = 14;
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Enter);

        await menu.PickAsync(Page("one", "two", "three") with { Footer = (_, _) => new MenuFooter("band") }, 0, CancellationToken.None);

        Assert.Contains("▸ one", Output);
        Assert.Contains("  two", Output);
        Assert.Contains("band", Output);
        menu.Close();
    }

    [Fact]
    public async Task ANarrowWindow_DrawsASidedPage_AsOneWithout()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Sided("one", "two", "three"), 0, CancellationToken.None));

        Assert.Contains(Rule(40) + "\n" + Titled("Settings") + "\n \n▸ one\n  two\n  three\n" + Rule(40) + "\nEnter = choose · Esc = back", Output);
        Assert.DoesNotContain("side", Output);
        menu.Close();
    }

    /// <summary>
    /// A status line beside the side column wraps at the list's width (2026-11-20, the memory-remember review's #40: cut there until then), the
    /// editor's save failure among them: every word shows, and a click on a list row still lands on it under the taller status.
    /// </summary>
    [Fact]
    public async Task AStatusLine_BesideTheSideColumn_Wraps_AndClicksStillLand()
    {
        _console.Profile.Width = 100;
        _console.Profile.Height = 30;
        string error = ThemeText.EditFailed("Access to the path '" + Path.Combine("themes", "mine.json") + "' is denied by the system.");
        var probe = new TestConsole();
        probe.Profile.Width = 36;
        probe.Write(new Markup(MenuPane.StatusMarkup(MenuPane.NoticeKind.Error, error)));
        int statusRows = probe.Lines.Count;
        Assert.True(statusRows > 1);

        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        menu.Error(error);
        input.PushClick(3, 100 + 1 + 1 + statusRows + 1 + 2);   // "three": the title row, a blank, the status's rows, a blank, then one, two
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(Sided("one", "two", "three"), 0, CancellationToken.None));
        Assert.All(error.Split(' '), word => Assert.Contains(word, Output));
        Assert.DoesNotContain("…", Output);
        menu.Close();
    }

    [Fact]
    public async Task AClickOnTheSideColumn_DoesNothing_OneOnTheList_StillMoves()
    {
        _console.Profile.Width = 100;
        _console.Profile.Height = 30;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(50, 103);                        // beside "two": the side
        input.PushClick(50, 103);                        // and again: no double-click either
        input.PushClick(3, 104);                         // "three"
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(Sided("one", "two", "three"), 0, CancellationToken.None));
        Assert.DoesNotContain("side 1:", Output);
        menu.Close();
    }

    /// <summary>The overlay's first row is the cursor's (buffer row 100): title 100, spacer 101, the rows from 102.</summary>
    [Fact]
    public async Task ALeftClickOnARow_MovesTheCursorThere_EnterPicksIt()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(7, 104);
        input.Push(Keys.Enter);

        MenuPick? picked = await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None);

        Assert.Equal(new MenuPick(0, 2), picked);
        Assert.Contains("\n▸ one\n  two\n  three\n", Output);
        Assert.Contains("\n  one\n  two\n▸ three\n", Output);
        menu.Close();
    }

    /// <summary>The highlight hook hears every row move that lands somewhere new: the keys and a click on another row; never the opening row, Enter, a click on the cursor's own row or a wrap onto the same one-row list.</summary>
    [Fact]
    public async Task TheHighlightHook_HearsEveryRowMove_NotTheOpeningRowOrEnter()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var heard = new List<int>();
        input.Push(Keys.Down, Keys.Down, Keys.Up, Keys.End);
        input.PushClick(0, 102);                         // "one": another row
        input.OnWait = () =>
        {
            // Well past DoubleClick.Interval: the cursor's own row again is nothing, not the pair.
            _time.Advance(TimeSpan.FromSeconds(1));
            input.PushClick(0, 102);
            input.Push(Keys.Enter);
            input.OnWait = null;
        };

        MenuPick? picked = await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None, heard.Add);

        Assert.Equal(new MenuPick(0, 0), picked);
        Assert.Equal([1, 2, 0], heard);   // the queued Down, Down, Up one move to row 1 (2026-10-03), End, the click

        heard.Clear();
        input.Push(Keys.Down, Keys.Up, Keys.Escape);
        Assert.Null(await menu.PickAsync(Page("only"), 0, CancellationToken.None, heard.Add));
        Assert.Empty(heard);
        menu.Close();
    }

    /// <summary>The title, the spacer, the rules, a right click, a drag and a paste are nothing; a click on the cursor's own row draws nothing new. (A rule click is off the pane: the right click between the two keeps them from pairing, 2026-09-18.)</summary>
    [Fact]
    public async Task AClickOffTheRows_ARightClick_ADrag_APaste_ChangeNothing()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(0, 100);                         // the title
        input.PushClick(0, 101);                         // the spacer
        input.PushClick(0, 99);                          // the upper rule
        input.PushClick(0, 104, MouseButton.Right);      // a right click on "three"
        input.PushClick(0, 105);                         // the lower rule
        input.PushDrag(0, 104);                          // a drag over "three"
        input.PushPaste("two\r\nthree\r\n");                // a paste has no slot here: the menu stays, nothing is picked
        input.PushClick(0, 102);                         // the cursor's own row
        input.Push(Keys.Enter);

        int mark = Output.Length;
        MenuPick? picked = await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None);

        Assert.Equal(new MenuPick(0, 0), picked);
        // One draw (the open), nothing redrawn for any of the eight events.
        Assert.Equal(1, CountOf(Output[mark..], "\n▸ one\n"));
        Assert.DoesNotContain("▸ three", Output);
        menu.Close();
    }

    /// <summary>A cut list: the click names the shown row, which is the viewport's row, not the list's.</summary>
    [Fact]
    public async Task AClickOnAScrolledList_PicksTheRowInView()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var rows = Enumerable.Range(1, 10).Select(i => "row " + i).ToArray();
        // Opened on row 10: the viewport shows rows 6–10 (buffer rows 102–106), the more row at 107.
        input.PushClick(0, 103);                         // the second shown row = "row 7"
        input.PushClick(30, 107);                        // the more row past its text, no ▼ on the last page: nothing (its ▲ pages since 2026-10-14)
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 6), await menu.PickAsync(Page(rows), 9, CancellationToken.None));
        Assert.Contains("\n  row 6\n▸ row 7\n  row 8\n", Output);
        menu.Close();
    }

    /// <summary>Two clicks on the same row within DoubleClick.Interval are Enter: the first moves the highlight (reported once), the second picks — Enter's pick, never Space's toggle, the pane still open (2026-09-18).</summary>
    [Fact]
    public async Task ADoubleClickOnARow_PicksIt_AsEnterWould()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var heard = new List<int>();
        input.PushClick(7, 104);                         // "three": the highlight moves
        input.PushClick(9, 104);                         // again, a few cells over: the pair
        input.Push(Keys.Escape);                         // never read: the pick ends the read

        MenuPick? picked = await menu.PickAsync(Page("one", "two", "three") with { SpaceToggles = true }, 0, CancellationToken.None, heard.Add);

        Assert.Equal(new MenuPick(0, 2), picked);
        Assert.Equal([2], heard);
        Assert.True(pane.OverlayOpen);
        Assert.Contains("\n  one\n  two\n▸ three\n", Output);
        Assert.True(input.IsAvailable);                  // the ESC still queued
        menu.Close();
    }

    /// <summary>A second click past the interval, on another row, or with a key between the two is a first again: the highlight moves, Enter still picks.</summary>
    [Fact]
    public async Task TwoClicksApart_OnDifferentRows_OrAroundAKey_OnlyMoveTheCursor()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var heard = new List<int>();
        input.PushClick(0, 103);                         // "two"
        input.OnWait = () =>
        {
            _time.Advance(DoubleClick.Interval + TimeSpan.FromMilliseconds(1));
            input.PushClick(0, 103);                     // too late: a first again
            input.PushClick(0, 104);                     // "three": another row
            input.PushClick(0, 103);                     // "two": another row again
            input.Push(Keys.Up);                         // "one": a key ends the pair
            input.PushClick(0, 103);                     // "two": a first
            input.Push(Keys.Enter);
            input.OnWait = null;
        };

        MenuPick? picked = await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None, heard.Add);

        Assert.Equal(new MenuPick(0, 1), picked);
        Assert.Equal([1, 2, 1, 0, 1], heard);
        menu.Close();
    }

    /// <summary>Two left clicks off the pane — the upper rule then the hint row — within the interval dismiss it (later on 2026-09-18): null with the pane still drawn, ScreenPane.Dismissed set, the next PickAsync null at once without a draw or a read, and Close clearing it so a fresh visit reads again.</summary>
    [Fact]
    public async Task TwoClicksOffThePane_WithinTheInterval_DismissIt_TheNextPickIsNullWithoutADraw_AndCloseClearsIt()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(3, 99);                          // the upper rule
        input.PushClick(20, 106);                        // the hint row: another part (later on 2026-09-21), no pair
        input.PushClick(20, 106);                        // the hint row again: the pair
        input.Push(Keys.Escape);                         // never read

        Assert.Null(await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None));
        Assert.True(pane.Dismissed);
        Assert.True(pane.OverlayOpen);
        Assert.True(input.IsAvailable);
        // The dismissing click's part, once: the hint row's blanks (nothing under the hint's zones: no trailer drawn).
        Assert.Equal(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), null), pane.TakeDismissHit());
        Assert.Null(pane.TakeDismissHit());

        // A host re-showing its parent list finds the signal: null, no draw, the ESC still queued.
        int mark = Output.Length;
        Assert.Null(await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));
        Assert.Equal(mark, Output.Length);
        Assert.True(input.IsAvailable);

        menu.Close();
        Assert.False(pane.Dismissed);
        Assert.False(pane.OverlayOpen);

        // A fresh visit reads again.
        input.Read();                                    // the ESC
        input.Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>A click off the pane pairs with nothing else: one on the transcript then one on a row moves the highlight, one past the interval or around a key is a first again; a single one is nothing.</summary>
    [Fact]
    public async Task AClickOffThePane_ThenOneOnARow_PastTheInterval_OrAroundAKey_IsNoPair()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var heard = new List<int>();
        input.PushClick(5, 50);                          // the transcript: a first
        input.PushClick(0, 104);                         // "three": a row, no pair
        input.PushClick(5, 50);                          // a first again
        input.OnWait = () =>
        {
            _time.Advance(DoubleClick.Interval + TimeSpan.FromMilliseconds(1));
            input.PushClick(5, 50);                      // too late: a first
            input.Push(Keys.Up);                         // "two": a key ends the pair
            input.PushClick(5, 50);                      // a first
            input.Push(Keys.Enter);
            input.OnWait = null;
        };

        MenuPick? picked = await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None, heard.Add);

        Assert.Equal(new MenuPick(0, 1), picked);
        Assert.Equal([2, 1], heard);
        Assert.False(pane.Dismissed);
        menu.Close();
    }

    /// <summary>Under a typed edit the line reads the clicks: two off the pane are the dismissal there too — Cancelled with Dismissed set, so the host above backs out (later on 2026-09-18); a single one is nothing.</summary>
    [Fact]
    public async Task EditAsync_TwoClicksOffThePane_CancelAndDismiss()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var line = new InputLine(pane, keys);
        // The overlay's four rows sit above the input row the cursor is on: the title at 96, the upper rule at 95, the hint row at 102.
        input.PushClick(3, 95);
        input.Push(Keys.Enter);                          // a single click: the edit goes on
        Assert.Equal("old", Assert.IsType<InputResult.Submitted>(await menu.EditAsync(Page("one", "two"), 1, line, "old", allowEmpty: false, CancellationToken.None)).Text);
        Assert.False(pane.Dismissed);

        input.PushClick(30, 102);                        // the hint row: its own part (later on 2026-09-21)
        input.PushClick(3, 40);                          // the transcript: another part, no pair — a first
        input.PushClick(3, 40);                          // the transcript again: the pair
        input.Push(Keys.Enter);                          // never read
        Assert.IsType<InputResult.Cancelled>(await menu.EditAsync(Page("one", "two"), 1, line, "old", allowEmpty: false, CancellationToken.None));
        Assert.True(pane.Dismissed);
        Assert.Null(pane.TakeDismissHit());              // the transcript names no part
        Assert.True(input.IsAvailable);
        Assert.Null(await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));
        menu.Close();
        Assert.False(pane.Dismissed);
    }

    /// <summary>A command chord in the list (2026-10-01, the user's ask): null with every level dismissed and the chord kept for the screen, the keys after it unread.</summary>
    [Fact]
    public async Task AChord_DismissesThePane_AndKeepsItsCommandForTheScreen()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.Push(Keys.Down, Keys.CtrlAltS, Keys.Enter);

        Assert.Null(await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None));
        Assert.True(pane.Dismissed);
        Assert.Equal("/skills", pane.TakeDismissChord());
        Assert.Null(pane.TakeDismissHit());               // a chord is no click
        Assert.True(input.IsAvailable);                  // the Enter, never read
        Assert.Null(await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));
        menu.Close();
        Assert.False(pane.Dismissed);
    }

    /// <summary>
    /// The chord outlives the next overlay (2026-10-01, the review's finding: a handler that showed another pane after the
    /// first closed dropped it, the screen then running nothing), where a click's part does not; taken once.
    /// </summary>
    [Fact]
    public async Task AChord_OutlivesTheNextPane_AndIsTakenOnce()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.Push(Keys.CtrlAltS);
        Assert.Null(await menu.PickAsync(Page("one"), 0, CancellationToken.None));
        menu.Close();

        input.Push(Keys.Enter);                          // the handler's next pane, answered
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page("two"), 0, CancellationToken.None));
        menu.Close();

        Assert.Equal("/skills", pane.TakeDismissChord());
        Assert.Null(pane.TakeDismissChord());
    }

    /// <summary>The pane read with no overlay open (2026-10-01): a chord passes as read, nothing dismissed or kept.</summary>
    [Fact]
    public async Task ReadPaneInputAsync_WithNoOverlay_PassesAChordAsRead()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        input.Push(Keys.CtrlAltC);

        Assert.Equal(new InputEvent.Key(Keys.CtrlAltC), await keys.ReadPaneInputAsync(pane, CancellationToken.None));
        Assert.False(pane.Dismissed);
        Assert.Null(pane.TakeDismissChord());
    }

    /// <summary>
    /// A MIDI button in a list (2026-12-26): <c>esc</c> closes it as the key does, every other action is nothing; under a tool's question
    /// even <c>esc</c> is.
    /// </summary>
    [Fact]
    public async Task AButton_InAPane_OnlyEscWorks_AndNeverUnderAToolsQuestion()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        foreach (var action in ButtonActions.All)
        {
            keys.PostButton(action);
        }

        Assert.Null(await menu.PickAsync(Page("one"), 0, CancellationToken.None));   // the Esc, past the two talks

        // The rest are still queued: none answers the next list, whose Enter does.
        input.Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(Page("two"), 0, CancellationToken.None));

        using (pane.SuppressChords())
        {
            keys.PostButton(ButtonAction.Esc);
            var asked = menu.PickAsync(Page("Deny", "Allow"), 0, CancellationToken.None);
            for (int i = 0; i < 2000 && keys.PendingCommands > 0; i++)
            {
                await Task.Delay(5);
            }

            Assert.Equal(0, keys.PendingCommands);
            await Task.Delay(20);
            Assert.False(asked.IsCompleted);
            input.Push(Keys.Down, Keys.Enter);
            Assert.Equal(new MenuPick(0, 1), await asked.WaitAsync(TimeSpan.FromSeconds(10)));
        }

        menu.Close();
    }

    /// <summary>The kill switch in a list (2026-10-01): the hook runs and the list reads on, nothing dismissed, no chord kept.</summary>
    [Fact]
    public async Task TheKillSwitch_LeavesTheListReading()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        int kills = 0;
        keys.KillSwitch = () => kills++;
        input.Push(Keys.CtrlAlt(ConsoleKey.Z), Keys.Down, Keys.Enter);

        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None));
        Assert.Equal(1, kills);
        Assert.False(pane.Dismissed);
        Assert.Null(pane.TakeDismissChord());
        menu.Close();
    }

    /// <summary>A chord the screen does in place (<c>/perfbar</c>, <c>/toolbar</c>) leaves the list reading; under a tool's question every chord is nobody's.</summary>
    [Fact]
    public async Task AChord_DoneInPlace_OrSuppressed_LeavesTheListReading()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var done = new List<string>();
        pane.ChordInPlace = line =>
        {
            done.Add(line);
            return line == "/explore";   // /perfbar on Ctrl+F until 2026-10-18, when the bar chords went
        };
        input.Push(Keys.CtrlE, Keys.Down, Keys.Enter);

        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None));
        Assert.Equal(["/explore"], done);
        Assert.False(pane.Dismissed);

        using (pane.SuppressChords())
        {
            input.Push(Keys.CtrlAltC, Keys.CtrlE, Keys.Enter);
            Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(Page("one", "two", "three"), 2, CancellationToken.None));
        }

        Assert.Equal(["/explore"], done);                   // never asked while suppressed
        Assert.False(pane.Dismissed);
        Assert.Null(pane.TakeDismissChord());
        menu.Close();
    }

    /// <summary>A chord under a typed edit: Cancelled with every level dismissed and the chord kept, as the double-click off the pane.</summary>
    [Fact]
    public async Task EditAsync_AChord_CancelsAndDismisses_KeepingIt()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var line = new InputLine(pane, keys);
        input.Push(Keys.Char('x'), Keys.CtrlAltN, Keys.Enter);

        Assert.IsType<InputResult.Cancelled>(await menu.EditAsync(Page("one", "two"), 1, line, "old", allowEmpty: false, CancellationToken.None));
        Assert.True(pane.Dismissed);
        Assert.Equal("/new", pane.TakeDismissChord());
        Assert.True(input.IsAvailable);                  // the Enter, never read
        menu.Close();
    }

    /// <summary>A double-click on a tab's title switches once and picks nothing; a click on the strip then one on a row are no pair either.</summary>
    [Fact]
    public async Task ADoubleClickOnATabTitle_SwitchesOnce_AndPicksNothing()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.PushClick(18, 100);                        // Two
        input.PushClick(18, 100);                        // again: nothing
        input.PushClick(0, 102);                         // "c": the highlight's own row, a first
        input.Push(Keys.Escape);

        int mark = Output.Length;
        Assert.Null(await menu.PickAsync(Tabbed(), 0, CancellationToken.None));

        // Two draws: the open and Two.
        Assert.Equal(2, CountOf(Output[mark..], "\n" + Titled("Settings │ One · Two · Three ") + "\n"));
        Assert.Contains("\n \n▸ c\n \n \n" + Rule(40), Output);
        menu.Close();
    }

    /// <summary>A notch on the list is the arrow's move — down a row for a notch towards the user — reported like one, and it never wraps; Enter picks where it stopped.</summary>
    [Fact]
    public async Task TheWheel_MovesTheCursorARowANotch_AndStopsAtTheEnds()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var highlighted = new List<int>();
        // The overlay's rows are 100 (the title) to 104; a notch anywhere on them is the list's (2026-09-26: off them it scrolls the transcript).
        input.PushWheel(1, 0, 102);     // at the top: nothing, no wrap
        input.PushWheel(-1, 30, 100);   // "two", from the title row too
        input.PushWheel(-3, 0, 104);    // three notches, clamped at "three"
        input.PushWheel(-1, 0, 102);    // at the end: nothing
        input.PushWheel(1, 0, 103);     // back to "two"
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None, highlighted.Add));
        Assert.Equal([1, 2, 1], highlighted);
        Assert.Contains("\n  one\n  two\n▸ three\n", Output);
        menu.Close();

        // An empty page: a notch is nothing, and ESC still leaves.
        input.PushWheel(-1, 0, 100).Push(Keys.Escape);
        Assert.Null(await menu.PickAsync(Page(), 0, CancellationToken.None, highlighted.Add));
        Assert.Equal([1, 2, 1], highlighted);
        menu.Close();
    }

    /// <summary>
    /// A notch off the pane — over the transcript above it (2026-09-26, the user's ask: the chat read back while the
    /// plan's approval waits) — scrolls the transcript, never the list: no row move is reported, and Enter picks the opening row.
    /// </summary>
    [Fact]
    public async Task TheWheel_OffThePane_ScrollsTheTranscript_AndLeavesTheCursor()
    {
        _console.Profile.Height = 20;
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Open();
        pane.Show();
        for (int i = 1; i <= 40; i++)
        {
            pane.Write(new Markup("L" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + Environment.NewLine));
        }

        var menu = new MenuPane(pane, keys);
        var highlighted = new List<int>();
        int below = -1;
        input.PushWheel(2, 5, 90);      // two notches away from the user, over the transcript: up six rows
        input.OnWait = () =>
        {
            if (below < 0)
            {
                below = pane.RowsBelow;
                input.PushWheel(-2, 5, 99);   // back down, from the upper rule: the bottom again
                input.OnWait = () => input.Push(Keys.Enter);
            }
        };

        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Page("one", "two", "three"), 1, CancellationToken.None, highlighted.Add));
        Assert.Equal(2 * ScreenPane.WheelRows, below);
        Assert.False(pane.Scrolled);
        Assert.Empty(highlighted);
        menu.Close();
    }

    /// <summary>The list takes the mouse on every pick and hands it back on Close; an edit between two picks takes nothing itself (the input line owns the mouse by its draft).</summary>
    [Fact]
    public async Task TheMouse_IsTakenPerPick_AndHandedBackOnClose()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var owned = new List<bool>();
        var menu = new MenuPane(pane, keys, owned.Add);
        var line = new InputLine(pane, keys);
        var page = Page("one", "two");

        input.Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page, 0, CancellationToken.None));
        Assert.Equal(new[] { true }, owned);

        input.Push(Keys.Char('x'), Keys.Enter);
        Assert.IsType<InputResult.Submitted>(await menu.EditAsync(page, 0, line, "", allowEmpty: false, CancellationToken.None));
        Assert.Equal(new[] { true }, owned);   // the line has no hook of its own (the screen holds the mouse, 2026-09-17)

        input.Push(Keys.Escape);
        Assert.Null(await menu.PickAsync(page, 0, CancellationToken.None));
        Assert.Equal(new[] { true, true }, owned);   // the list takes it again

        menu.Close();
        Assert.Equal(new[] { true, true, false }, owned);
        menu.Close();   // a second Close is nothing
        Assert.Equal(3, owned.Count);
    }

    private static int CountOf(string text, string part)
    {
        int count = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    [Fact]
    public async Task NoKeyboard_ReturnsNull()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);

        // A drained TestConsoleInput throws: the read ran dry, nothing is thrown on.
        Assert.Null(await menu.PickAsync(Page("one"), 0, CancellationToken.None));
        menu.Close();
        Assert.False(pane.OverlayOpen);
    }

    [Fact]
    public async Task ACancelledToken_ReturnsNull()
    {
        using var pane = Pane();
        pane.Show();
        var input = new ScriptedInput();
        var menu = new MenuPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1)));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Null(await menu.PickAsync(Page("one"), 0, cts.Token));
        menu.Close();
    }

    [Fact]
    public async Task ADisabledPane_HostsNothing()
    {
        using var pane = Pane(geometry: false);
        var menu = new MenuPane(pane, _keys);
        Assert.False(menu.Enabled);
        Push(Keys.Enter);

        await Assert.ThrowsAsync<InvalidOperationException>(() => menu.PickAsync(Page("one"), 0, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => menu.EditAsync(Page("one"), 0, new InputLine(pane, _keys), "", false, CancellationToken.None));
        Assert.True(_keys.IsKeyAvailable());
        Assert.Equal("", Output);
        menu.Close();   // nothing to close: no throw
    }

    // ── The question pane's additions (2026-09-15): a caption, Space, per-tab cursors, hints and captions ──

    private static MenuPage Questions(int tab = 0) => MenuPage.Tabbed(
        "Questions",
        [
            new MenuTab("One", ["( ) red", "( ) blue"]) { Caption = "Which color do you like best of all?", Hint = "Enter = choose" },
            new MenuTab("Two", [Markup.Escape("[ ] a"), Markup.Escape("[ ] b"), Markup.Escape("[ ] c")]) { Caption = "Toppings?" },
            new MenuTab("Submit", ["One — (no answer)", "Submit"]),
        ],
        tab,
        "←/→ = tabs · Esc = back") with { SpaceToggles = true, TabCursors = [1, 2, 1] };

    [Fact]
    public void Tabbed_TakesTheTabsCaptionAndHint_TheBaseHintKept()
    {
        var page = Questions();
        Assert.Equal("Which color do you like best of all?", page.Caption);
        Assert.Equal("Enter = choose", page.Hint);
        Assert.Equal("←/→ = tabs · Esc = back", page.BaseHint);
        Assert.Equal("Toppings?", Questions(1).Caption);
        Assert.Equal("←/→ = tabs · Esc = back", Questions(1).Hint);
        Assert.Null(Questions(2).Caption);
        Assert.Null(Tabbed().Caption);
        Assert.Null(Page("one").BaseHint);
        Assert.False(Tabbed().SpaceToggles);
        Assert.Null(Tabbed().TabCursors);
        Assert.Equal(new MenuPick(1, 2), new MenuPick(1, 2, Toggle: false));
        Assert.False(new MenuPick(0, 0).Toggle);
    }

    [Fact]
    public async Task Caption_IsDrawnUnderTheStrip_WrappedAndCountedInTheHeader_AndFollowsATabSwitch()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Right, Keys.Enter);

        Assert.Equal(new MenuPick(1, 2), await menu.PickAsync(Questions(), 0, CancellationToken.None));

        // The strip, the caption row (37 cells fit the 40), the spacer, the rows, the tab's own hint.
        Assert.Contains(Rule(40) + "\n" + Titled("Questions │ One · Two · Submit ") + "\nWhich color do you like best of all?\n \n▸ ( ) red\n  ( ) blue\n \n" + Rule(40) + "\nEnter = choose\n", Output);
        // The switch: the other tab's caption, its cursor on the page's row for it (2), the base hint.
        Assert.Contains("\n" + Titled("Questions │ One · Two · Submit ") + "\nToppings?\n \n  [ ] a\n  [ ] b\n▸ [ ] c\n" + Rule(40) + "\n←/→ = tabs · Esc = back", Output);
        menu.Close();
    }

    /// <summary>
    /// A caption's dim note (the embedded models' estimate) sits a blank row under the title, over the legend (2026-11-27, the user's ask).
    /// </summary>
    [Fact]
    public async Task CaptionNote_IsDrawnABlankRowUnderTheTitle_OverTheCaption()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Enter);

        var page = new MenuPage("Models", ["a", "b"], "Enter = choose · Esc = back") { Caption = "the legend", CaptionNote = "an estimate" };
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page, 0, CancellationToken.None));

        Assert.Contains(Titled("Models") + "\n \nan estimate\nthe legend\n \n▸ a\n  b\n", Output);
        menu.Close();
    }

    [Fact]
    public async Task Space_WithSpaceToggles_ReturnsAToggle_ClearsTheStatus_AndTheSameTabKeepsItsViewport()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        menu.Notice("saved");
        Push(Keys.Down, Keys.Char(' '));

        Assert.Equal(new MenuPick(0, 1, Toggle: true), await menu.PickAsync(Questions(), 0, CancellationToken.None));
        Assert.Empty(menu.Status);
        PaneMessage.AssertOnRule(Output, "saved");

        // The host re-shows the same tab with the row marked: no tab change, Enter picks as ever.
        Push(Keys.Enter);
        var marked = Questions() with { Rows = ["( ) red", "(x) blue"] };
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(marked, 1, CancellationToken.None));
        Assert.Contains("\n  ( ) red\n▸ (x) blue\n", Output);
        menu.Close();
    }

    // ── The type-to-filter (2026-10-03, the user's ask: /tools', /skills' and /mcp's tool lists) ──

    private static MenuPage Filtering(string filter, bool spaceToggles = false) =>
        Page("alpha", "beta", "gamma") with { Filter = filter, SpaceToggles = spaceToggles };

    [Fact]
    public async Task AFilterPage_ATypedCharacter_ReturnsTheFilterWithIt_TheQueuedOnesFoldedIn()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        menu.Notice("saved");
        Push(Keys.Down, Keys.Char('h'), Keys.Char('a'), Keys.Char('i'));

        // The keys already waiting go on the filter with the first: one pick, one rebuild; the cursor's row is reported as ever.
        Assert.Equal(new MenuPick(0, 1, Filter: "hai"), await menu.PickAsync(Filtering(""), 0, CancellationToken.None));
        Assert.Empty(menu.Status);

        Push(Keys.Char('k'));
        Assert.Equal(new MenuPick(0, 0, Filter: "haik"), await menu.PickAsync(Filtering("hai"), 0, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public async Task AFilterPage_Backspace_TakesTheLastCharacterOff_AndEscClearsIt_BeforeItCloses()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Backspace);
        Assert.Equal(new MenuPick(0, 0, Filter: "ha"), await menu.PickAsync(Filtering("hai"), 0, CancellationToken.None));

        Push(Keys.Escape);
        Assert.Equal(new MenuPick(0, 0, Filter: ""), await menu.PickAsync(Filtering("ha"), 0, CancellationToken.None));

        // Nothing typed: Backspace is nothing, ESC backs out as on every page.
        Push(Keys.Backspace, Keys.Escape);
        Assert.Null(await menu.PickAsync(Filtering(""), 0, CancellationToken.None));

        // Ctrl+C backs out at once, a filter or not.
        Push(Keys.CtrlC);
        Assert.Null(await menu.PickAsync(Filtering("ha"), 0, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public async Task AFilterPage_SpaceStaysAFlip_TheArrowsAndEnterAreTheirOwn()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Char(' '));
        Assert.Equal(new MenuPick(0, 0, Toggle: true), await menu.PickAsync(Filtering("a", spaceToggles: true), 0, CancellationToken.None));

        // Without the flip a space goes on a filter that has text, never first.
        Push(Keys.Char(' '), Keys.Down, Keys.Enter);
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Filtering(""), 0, CancellationToken.None));
        Push(Keys.Char(' '));
        Assert.Equal(new MenuPick(0, 0, Filter: "a "), await menu.PickAsync(Filtering("a"), 0, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public async Task APageWithoutAFilter_SwallowsTheLetters_AndATabSwitchTakesTheTabsFilter()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Char('b'), Keys.Down, Keys.Enter);
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Page("alpha", "beta"), 0, CancellationToken.None));

        // Tab 0 filters, tab 1 does not: a letter there is nothing, and back on tab 0 it types.
        var tabs = new[] { new MenuTab("Offered", ["alpha", "beta"]) { Filter = "" }, new MenuTab("Options", ["one", "two"]) };
        Push(Keys.Right, Keys.Char('x'), Keys.Right, Keys.Char('x'));
        Assert.Equal(new MenuPick(0, 0, Filter: "x"), await menu.PickAsync(MenuPage.Tabbed("Tools", tabs, 0, "Enter = pick"), 0, CancellationToken.None));
        Assert.Equal("", MenuPage.Tabbed("Tools", tabs, 0, "Enter = pick").Filter);
        Assert.Null(MenuPage.Tabbed("Tools", tabs, 1, "Enter = pick").Filter);
        menu.Close();
    }

    /// <summary>
    /// An emoji typed one short of the cap (2026-12-08, review fix #127): its high half would fit and the low half not, so the pair is refused
    /// whole, at the end and at a caret; one more unit of room takes both halves.
    /// </summary>
    [Fact]
    public void MenuFilter_AnEmojiOneShortOfTheCap_IsRefusedWhole()
    {
        string thumbs = "👍";
        var high = new ConsoleKeyInfo(thumbs[0], 0, false, false, false);
        var low = new ConsoleKeyInfo(thumbs[1], 0, false, false, false);
        Assert.Null(MenuFilter.Edit("abc", high, spaceToggles: false, maxLength: 4));
        Assert.Null(MenuFilter.EditAt("abc", 1, high, spaceToggles: false, maxLength: 4));
        string? first = MenuFilter.Edit("ab", high, spaceToggles: false, maxLength: 4);
        Assert.Equal("ab" + thumbs, MenuFilter.Edit(first!, low, spaceToggles: false, maxLength: 4));
        var at = MenuFilter.EditAt("ab", 1, high, spaceToggles: false, maxLength: 4);
        Assert.Equal(("a" + thumbs + "b", 3), MenuFilter.EditAt(at!.Value.Filter, at.Value.Caret, low, spaceToggles: false, maxLength: 4));
    }

    /// <summary>
    /// The band's whole value (<see cref="MenuFooter.First"/>): it leaves the brief a row and takes none when the slab has one row or fewer
    /// (2026-12-08, review fix #15), and wraps by cells, its own runs of blanks kept (review fix #86).
    /// </summary>
    [Fact]
    public void FooterLines_TheWholeValue_LeavesTheBriefARow_AndKeepsItsSpacing()
    {
        var footer = new MenuFooter("brief", "Default: x") { First = "a  bcdef  g" };
        Assert.Equal(["a  bcde", "f  g", "brief", "Defaul…"], MenuPane.FooterLines(footer, 7, slabRows: 4));
        Assert.Equal(["brief", "Defaul…"], MenuPane.FooterLines(footer, 7, slabRows: 2));   // one row for the text: the value gives way
        Assert.Equal(["Defaul…"], MenuPane.FooterLines(footer, 7, slabRows: 1));
        Assert.Equal(["brief"], MenuPane.FooterLines(footer with { Last = null }, 7, slabRows: 1));
        Assert.Equal(["a  bcd…", "brief", "Defaul…"], MenuPane.FooterLines(footer, 7, slabRows: 3));   // more than its row: the ellipsis

        // Review #12 (2026-12-08): the lead's rows are kept before the value takes what is left, so a long value never pushes it out.
        var led = new MenuFooter("brief") { First = new string('v', 40), Lead = "Default: on" };
        Assert.Equal(["Default: o", "n", "brief"], MenuPane.FooterLines(led, 10, slabRows: 3));   // the value gives way first
        Assert.Equal(["vvvvvvvvvv", "vvvvvvvvv…", "Default: o", "n", "brief"], MenuPane.FooterLines(led, 10, slabRows: 5));

        Assert.Equal(["abcd", "ef", "xy"], MenuPane.CellRows("abcdef\nxy", 4, 5));
        Assert.Equal(["ab  ", "  cd"], MenuPane.CellRows("ab    cd", 4, 5));
        Assert.Empty(MenuPane.CellRows("abc", 0, 5));
        Assert.Empty(MenuPane.CellRows("abc", 4, 0));
    }

    [Fact]
    public void MenuFilter_MatchesNameOrDescription_EditsByTheKey_AndTheWordingIsPinned()
    {
        Assert.True(MenuFilter.Matches("", "anything", null));
        Assert.True(MenuFilter.Matches("HAIKU", "write_haiku", null));
        Assert.True(MenuFilter.Matches("poem", "write_haiku", "Writes a short poem"));
        Assert.False(MenuFilter.Matches("sonnet", "write_haiku", "Writes a short poem"));

        Assert.Equal("ab", MenuFilter.Edit("a", Keys.Char('b'), spaceToggles: false));

        // At a caret (2026-12-06, /hf's search): typed in, Backspace before it, Del after it, the ends no edit, emoji whole, the old rules.
        Assert.Equal(("axb", 2), MenuFilter.EditAt("ab", 1, Keys.Char('x'), spaceToggles: false));
        Assert.Equal(("b", 0), MenuFilter.EditAt("ab", 1, Keys.Backspace, spaceToggles: false));
        Assert.Equal(("a", 1), MenuFilter.EditAt("ab", 1, Keys.Delete, spaceToggles: false));
        Assert.Null(MenuFilter.EditAt("ab", 0, Keys.Backspace, spaceToggles: false));
        Assert.Null(MenuFilter.EditAt("ab", 2, Keys.Delete, spaceToggles: false));
        Assert.Null(MenuFilter.EditAt("ab", 0, Keys.Char(' '), spaceToggles: false));
        Assert.Equal(("a b", 2), MenuFilter.EditAt("ab", 1, Keys.Char(' '), spaceToggles: false));
        Assert.Null(MenuFilter.EditAt("ab", 1, Keys.Char(' '), spaceToggles: true));
        Assert.Null(MenuFilter.EditAt("ab", 1, Keys.Char('x'), spaceToggles: false, maxLength: 2));
        Assert.Equal(("a👍b", 3), MenuFilter.EditAt("a👍👍b", 5, Keys.Backspace, spaceToggles: false));
        Assert.Equal(("ab", 1), MenuFilter.EditAt("a👍b", 1, Keys.Delete, spaceToggles: false));
        Assert.Equal(("ab", 2), MenuFilter.EditAt("ab", 9, Keys.Char('x'), spaceToggles: false) is { } clamped ? ("ab", clamped.Caret - 1) : ("", 0));
        Assert.Equal(3, MenuFilter.CaretStep("a👍b", 1, 1));
        Assert.Equal(1, MenuFilter.CaretStep("a👍b", 3, -1));
        Assert.Equal(0, MenuFilter.CaretStep("ab", 0, -1));
        Assert.Equal(2, MenuFilter.CaretStep("ab", 2, 1));
        Assert.Equal(("a12b", 3), MenuFilter.PastedAt("ab", 1, "12\r\nmore"));
        Assert.Equal(("xab", 1), MenuFilter.PastedAt("ab", 0, "  x"));
        Assert.Equal(("a1b", 2), MenuFilter.PastedAt("ab", 1, "123", maxLength: 3));
        Assert.Null(MenuFilter.PastedAt("ab", 1, "123", maxLength: 2));
        Assert.Equal(("a x b", 3), MenuFilter.PastedAt("a  b", 2, " x "));   // one space each side (2026-12-07, review #77)
        Assert.Equal(("ab x ", 5), MenuFilter.PastedAt("ab", 2, " x "));     // at the end, the paste's own blanks stay
        Assert.Equal("a", MenuFilter.Edit("ab", Keys.Backspace, spaceToggles: false));
        Assert.Null(MenuFilter.Edit("", Keys.Backspace, spaceToggles: false));
        Assert.Null(MenuFilter.Edit("", Keys.Char(' '), spaceToggles: false));
        Assert.Null(MenuFilter.Edit("a", Keys.Char(' '), spaceToggles: true));
        Assert.Null(MenuFilter.Edit("a", Keys.Down, spaceToggles: false));
        Assert.Null(MenuFilter.Edit("a", Keys.Enter, spaceToggles: false));
        Assert.Null(MenuFilter.Edit("a", Keys.CtrlE, spaceToggles: false));
        Assert.Null(MenuFilter.Edit(new string('a', MenuFilter.MaxLength), Keys.Char('b'), spaceToggles: false));

        Assert.Equal("Filter: haiku · 3 of 128", MenuFilter.Caption("haiku", 3, 128));
        Assert.Null(MenuFilter.CaptionOrNull("", 3, 128));
        Assert.Equal("Nothing here has \"zz\" in its name or description.", MenuFilter.NoMatchLine("zz"));
        Assert.Equal("Enter = on · " + MenuFilter.TypeAndCloseKeys, MenuFilter.Hint("Enter = on · " + MenuFilter.TypeAndCloseKeys, ""));
        Assert.Equal("Enter = on · " + MenuFilter.FilteringKeys, MenuFilter.Hint("Enter = on · " + MenuFilter.TypeAndCloseKeys, "x"));
        Assert.Equal("type = filter · Esc = close", MenuFilter.TypeAndCloseKeys);
        Assert.Equal("Backspace = erase · Esc = clear filter", MenuFilter.FilteringKeys);
    }

    [Fact]
    public async Task Space_WithoutSpaceToggles_IsSwallowed()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Char(' '), Keys.Down, Keys.Enter);

        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public async Task ATabSwitch_KeepsTheToggleAndTheCursors_TheSubmitTabLandsOnItsRow()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Left, Keys.Char(' '));

        // Left from the first tab wraps to Submit, whose cursor is 1; Space still toggles after the switch.
        Assert.Equal(new MenuPick(2, 1, Toggle: true), await menu.PickAsync(Questions(), 0, CancellationToken.None));
        Assert.Contains("\n  One — (no answer)\n▸ Submit\n \n \n" + Rule(40) + "\n←/→ = tabs · Esc = back", Output);
        menu.Close();
    }

    [Fact]
    public void CaptionRows_WrapOnWords_BreakAnOverWideWord_AndJoinTheRestIntoTheLastRow()
    {
        Assert.Equal(["Which color do you", "like best?"], MenuPane.CaptionRows("Which color  do you\nlike best?", 20, 3));
        Assert.Equal(["short"], MenuPane.CaptionRows("short", 20, 3));
        Assert.Empty(MenuPane.CaptionRows("   ", 20, 3));
        Assert.Empty(MenuPane.CaptionRows("x", 0, 3));
        Assert.Empty(MenuPane.CaptionRows("x", 20, 0));
        Assert.Equal(["abcdefghij", "kl next"], MenuPane.CaptionRows("abcdefghijkl next", 10, 3));   // broken, never cut (2026-10-20)
        Assert.Equal(["ab", "cdefghijkl", "mnopqrstuv", "wx"], MenuPane.CaptionRows("ab cdefghijklmnopqrstuvwx", 10, 4));
        Assert.Equal(["abcdefghij", "klmnopqrs…"], MenuPane.CaptionRows("abcdefghijklmnopqrstuvwxyz", 10, 2));   // the rows past the most still end on the ellipsis
        Assert.Equal(["one two", "three fo…"], MenuPane.CaptionRows("one two three four five six", 9, 2));
        Assert.Equal(3, MenuPane.CaptionMaxRows);
    }

    /// <summary>
    /// A caption's lines kept apart and a dim note over them (2026-11-20, the embedded models' legend; over since later that day): each
    /// line wrapped by itself, the note first to go when the rows run out, a legend that alone overflows ending on the ellipsis; a page
    /// with neither reads as before.
    /// </summary>
    [Fact]
    public void CaptionLines_KeptLines_BlankRowsAndANoteOfTwoLines_CutNoteFirstThenTheBlanks()
    {
        // 2026-12-06 (/hf's caption, the user's layout): an empty line a blank row, the note line by line; the blanks go before the legends return.
        var page = new MenuPage("t", ["a"], "h") { CaptionKeepLines = true, Caption = "\nSearch: x\n\n2 found", CaptionNote = "fit legend\ncap legend" };
        Assert.Equal([("", true), ("fit legend", true), ("cap legend", true), ("", false), ("Search: x", false), ("", false), ("2 found", false)], MenuPane.CaptionLines(page, 40, 6));
        Assert.Equal([("", true), ("fit legend", true), ("", false), ("Search: x", false), ("", false), ("2 found", false)], MenuPane.CaptionLines(page, 40, 5));
        Assert.Equal([("", false), ("Search: x", false), ("", false), ("2 found", false)], MenuPane.CaptionLines(page, 40, 4));
        Assert.Equal([("Search: x", false), ("2 found", false)], MenuPane.CaptionLines(page, 40, 3));
        int last = int.MaxValue;
        for (int room = 8; room >= 1; room--)
        {
            int count = MenuPane.CaptionLines(page, 40, room).Count;
            Assert.True(count <= last, room.ToString(System.Globalization.CultureInfo.InvariantCulture));   // never grows as the room shrinks
            last = count;
        }

        // The catalog's shape, one line and a note with CaptionGap, as today.
        var catalog = new MenuPage("t", ["a"], "h") { CaptionKeepLines = true, CaptionGap = true, Caption = "legend", CaptionNote = "why none" };
        Assert.Equal([("", true), ("why none", true), ("legend", false)], MenuPane.CaptionLines(catalog, 40, 2));
        Assert.Equal([("", false), ("legend", false)], MenuPane.CaptionLines(catalog, 40, 1));
    }

    [Fact]
    public void CaptionLayout_LegendButtons_AreOneRowEach_NumberedAfterTheTitlesButtons()
    {
        // 2026-12-06 (/hf's legend items as filters): a note line with buttons is a row of them, the first's index among all the legend's.
        IReadOnlyList<MenuButton> fit = [new("✅ fits", null, On: true), new("🚫 won't fit", null)];
        IReadOnlyList<MenuButton> caps = [new("👁️ vision", null), new("🔒 gated", null)];
        var page = new MenuPage("t", ["a"], "h") { CaptionKeepLines = true, Caption = "Search: x", CaptionNote = "fit\ncaps", CaptionButtons = [fit, caps] };
        var rows = MenuPane.CaptionLayout(page, 40, 6);
        Assert.Same(fit, rows[1].Buttons);
        Assert.Equal(0, rows[1].FirstButton);
        Assert.Same(caps, rows[2].Buttons);
        Assert.Equal(2, rows[2].FirstButton);
        Assert.Equal(MenuPane.ButtonRowText(caps), rows[2].Text);
        Assert.Equal(" 👁️ vision · 🔒 gated ", MenuPane.ButtonRowText(caps));
        Assert.Null(rows[3].Buttons);
    }

    [Fact]
    public void CaptionLayout_BlanksRuled_TheCaptionsBlanksAreRules_TheNotesLeadingBlankIsNot()
    {
        // 2026-12-06 (/hf's search line, the user's ask): the blanks around Search: draw as rules, no row added; a short room drops them alike.
        var plain = new MenuPage("t", ["a"], "h") { CaptionKeepLines = true, Caption = "\nSearch: x\n\n2 found", CaptionNote = "fit\ncaps" };
        var ruled = plain with { CaptionBlanksRuled = true };
        var rows = MenuPane.CaptionLayout(ruled, 40, 7);
        Assert.Equal(MenuPane.CaptionLayout(plain, 40, 7).Select(r => r.Text), rows.Select(r => r.Text));
        Assert.Equal([false, false, false, true, false, true, false], rows.Select(r => r.Rule));
        Assert.All(MenuPane.CaptionLayout(plain, 40, 7), r => Assert.False(r.Rule));
        Assert.Equal(["Search: x", "2 found"], MenuPane.CaptionLayout(ruled, 40, 3).Select(r => r.Text));
        Assert.All(MenuPane.CaptionLayout(ruled, 40, 3), r => Assert.False(r.Rule));
    }

    [Fact]
    public void CaptionLayout_TheLink_OnTheLastRowHoldingIt_DrawnAsAButton_ClickedOnItsCells()
    {
        // 2026-12-06 (/hf's "sorted by …", the user's ask): a search typed with the same words above never takes it.
        var page = new MenuPage("t", ["a"], "h")
        {
            CaptionKeepLines = true,
            Caption = "Search: sorted by name\n2 found · sorted by name",
            CaptionLink = ("sorted by name", 4),
        };
        var rows = MenuPane.CaptionLayout(page, 60, 4);
        Assert.Equal(-1, rows[0].LinkStart);
        Assert.Equal("2 found · ".Length, rows[1].LinkStart);
        Assert.False(MenuPane.OnLink(rows[1], "sorted by name", 9));
        Assert.True(MenuPane.OnLink(rows[1], "sorted by name", 10));
        Assert.True(MenuPane.OnLink(rows[1], "sorted by name", 23));
        Assert.False(MenuPane.OnLink(rows[1], "sorted by name", 24));
        Assert.False(MenuPane.OnLink(rows[0], "sorted by name", 12));
        Assert.Equal("2 found · " + Theme.StyleMarkup(Theme.TabIdle, "sorted by name"), MenuPane.CaptionRowMarkup(rows[1], "sorted by name"));
        Assert.Equal("Search: sorted by name", MenuPane.CaptionRowMarkup(rows[0], "sorted by name"));
        Assert.All(MenuPane.CaptionLayout(page with { CaptionLink = ("sorted by size", 4) }, 60, 4), r => Assert.Equal(-1, r.LinkStart));
    }

    /// <summary>
    /// The link is the last line's first match (2026-12-07, review #62): the reading's word echo after the counts never takes it; on a pane too
    /// short for the blanks it still links (review #63).
    /// </summary>
    [Fact]
    public void CaptionLayout_TheLink_IsTheLastLinesFirstMatch_OnAShortPaneToo()
    {
        var page = new MenuPage("t", ["a"], "h")
        {
            CaptionKeepLines = true,
            Caption = "Search: sorted by trending\n2 found · sorted by trending · words sorted by trending",
            CaptionLink = ("sorted by trending", 4),
        };
        var rows = MenuPane.CaptionLayout(page, 100, 4);
        Assert.Equal(-1, rows[0].LinkStart);
        Assert.Equal("2 found · ".Length, rows[1].LinkStart);

        var spaced = page with { Caption = "Search: x\n\n2 found · sorted by trending" };
        var shortRows = MenuPane.CaptionLayout(spaced, 100, 2);   // too short for the blank: dropped
        Assert.Equal(["Search: x", "2 found · sorted by trending"], shortRows.Select(r => r.Text));
        Assert.Equal("2 found · ".Length, shortRows[1].LinkStart);
    }

    [Fact]
    public async Task AFilterCaret_ArrowsMoveIt_KeysDelAndAPasteActAtIt_WithoutItTheFilterAppends()
    {
        // 2026-12-06 (/hf's search, the user's ask: ←/→ move in it).
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var page = Page("one", "two") with { Filter = "qwen", FilterCaret = 4 };

        input.Push(Keys.Left);
        Assert.Equal(new MenuPick(0, 0, FilterCaret: 3), await menu.PickAsync(page, 0, CancellationToken.None));
        input.Push(Keys.Right, Keys.Escape);   // at the end already: nothing, then Esc clears the filter
        Assert.NotEqual(4, (await menu.PickAsync(page, 0, CancellationToken.None))?.FilterCaret);
        input.Push(Keys.Char('x'));
        Assert.Equal(new MenuPick(0, 0, Filter: "qwxen", FilterCaret: 3), await menu.PickAsync(page with { FilterCaret = 2 }, 0, CancellationToken.None));
        input.Push(Keys.Delete);
        Assert.Equal(new MenuPick(0, 0, Filter: "qwn", FilterCaret: 2), await menu.PickAsync(page with { FilterCaret = 2 }, 0, CancellationToken.None));
        input.Push(Keys.Backspace);
        Assert.Equal(new MenuPick(0, 0, Filter: "qen", FilterCaret: 1), await menu.PickAsync(page with { FilterCaret = 2 }, 0, CancellationToken.None));
        input.PushPaste("3 ");
        Assert.Equal(new MenuPick(0, 0, Filter: "q3 wen", FilterCaret: 3), await menu.PickAsync(page with { FilterCaret = 1 }, 0, CancellationToken.None));

        // Without a caret: the arrows aren't the filter's, a key goes on the end.
        input.Push(Keys.Char('x'));
        Assert.Equal(new MenuPick(0, 0, Filter: "qwenx"), await menu.PickAsync(page with { FilterCaret = null }, 0, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public async Task AClickOnTheCaptionLink_PressesItsButton_ElsewhereOnTheRowNothing()
    {
        // 2026-12-06 (/hf's "sorted by …"): the link's cells press its hidden button.
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var page = Page("one", "two") with
        {
            CaptionKeepLines = true,
            Caption = "2 found · sorted by name",
            CaptionLink = ("sorted by name", 0),
            Buttons = [new MenuButton("sort", null) { Hidden = true }],
        };
        int row = -1;
        for (int y = 100; y < 106 && row < 0; y++)
        {
            input.PushClick(12, y);
            input.Push(Keys.Escape);
            if (await menu.PickAsync(page, 0, CancellationToken.None) is { Button: 0 })
            {
                row = y;
            }
        }

        Assert.True(row > 100, "the link's row");
        input.PushClick(3, row);   // "found": nothing
        input.Push(Keys.Escape);
        Assert.Null(await menu.PickAsync(page, 0, CancellationToken.None));
        Assert.Contains(Theme.StyleMarkup(Theme.TabIdle, "sorted by name"), MenuPane.CaptionRowMarkup(MenuPane.CaptionLayout(page, 40, 3)[0], "sorted by name"));
        menu.Close();
    }

    /// <summary>
    /// The search row's ✕ (2026-12-10, the user's ask: as the draft row's): drawn at the row's right end, one blank after it, while the filter has text;
    /// a click on it clears the filter as Esc's first press does; a click elsewhere on the row is nothing; none with the filter empty.
    /// </summary>
    [Fact]
    public async Task TheCaptionClear_DrawsAtTheSearchRowsEnd_AndAClickClearsTheFilter()
    {
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        var page = Page("one", "two") with
        {
            CaptionKeepLines = true,
            Caption = "\nSearch: qwen" + MenuPane.GhostCaret + "\n\n2 found",
            Filter = "qwen",
            FilterCaret = 4,
            CaptionClear = true,
        };
        int x = _console.Profile.Width - 2;   // as the draft row's: the ✕, one blank after it
        int row = -1;
        for (int y = 100; y < 106 && row < 0; y++)
        {
            input.PushClick(x, y);
            input.Push(Keys.Char('x'));
            if (await menu.PickAsync(page, 0, CancellationToken.None) is { Filter: "" })
            {
                row = y;
            }
        }

        Assert.True(row > 100, "the search row");
        string drawn = _console.Output.Split('\n').Last(l => l.Contains("Search: qwen", StringComparison.Ordinal));
        Assert.Equal(x, TextCells.Width(drawn[..drawn.IndexOf(ScreenPane.ClearGlyph, StringComparison.Ordinal)]));
        input.PushClick(3, row);   // "Search": nothing, so the typed x lands
        input.Push(Keys.Char('x'));
        Assert.Equal("qwenx", (await menu.PickAsync(page, 0, CancellationToken.None))?.Filter);

        int before = _console.Output.Length;
        input.Push(Keys.Escape);
        await menu.PickAsync(page with { Filter = "", FilterCaret = 0, Caption = "\nSearch: " + MenuPane.GhostCaret + "\n\n2 found" }, 0, CancellationToken.None);
        Assert.DoesNotContain(ScreenPane.ClearGlyph, _console.Output[before..]);   // nothing typed: no ✕
        menu.Close();
    }

    /// <summary>The tab on show is underlined on a strip with buttons too (2026-12-20; the accent alone until then), and a lit button never is.</summary>
    [Fact]
    public void ATabButtonsPage_UnderlinesItsTab_AndNeverALitButton()
    {
        var page = MenuPage.Tabbed("Pets", [new MenuTab("All", ["a"]), new MenuTab("Cats", ["b"])], 1, "h") with
        {
            Buttons = [new MenuButton("lit", '1', On: true), new MenuButton("plain", '2')],
            TabButtons = true,
        };

        string top = MenuPane.TopMarkup(page);

        Assert.Equal(TabStrips.Row("Pets", ["All", "Cats"], ["lit", "plain"]), Markup.Remove(top));
        Assert.Contains($"[{Theme.TabActive.ToMarkup()}]Cats[/]", top);
        Assert.Contains($"[{Theme.TabLit.ToMarkup()}]lit[/]", top);
        Assert.Contains($"[{Theme.TabIdle.ToMarkup()}]plain[/]", top);
        Assert.Equal([top], MenuPane.TopRows(page, 200));
    }

    [Fact]
    public void ALoneTab_UnderTabButtons_DrawsTheTitleAndButtons_NoSubStrip()
    {
        // 2026-12-06 (/hf's one tab): its title off the strip, ⟳ never lit by the tab's index; no sub strip drawn or counted (it took clicks).
        var subs = new[] { "a", "b" }.Select(t => new MenuTab(t, ["row"])).ToList();
        var page = MenuPage.Tabbed("Title", [new MenuTab("Only", ["row"]) { SubTabs = subs, Sub = 1 }], 0, "h") with
        {
            Buttons = [new MenuButton("⟳ refresh", null)],
            TabButtons = true,
            HideLoneTab = true,
        };
        string top = Spectre.Console.Markup.Remove(MenuPane.TopMarkup(page));
        Assert.DoesNotContain("Only", top);
        Assert.Contains("⟳ refresh", top);
        Assert.DoesNotContain(Theme.TabActive.ToMarkup(), MenuPane.TopMarkup(page));
        Assert.Empty(MenuPane.SubStripRows(page, 80));
        Assert.Equal(1, MenuPane.TabBodyRows(page, 80));   // the row alone, no strip row
        Assert.Contains("Only", Spectre.Console.Markup.Remove(MenuPane.TopMarkup(page with { HideLoneTab = false })));
    }

    [Fact]
    public void CaptionLines_PutTheDimNoteFirst_AndCutItFirst()
    {
        var plain = new MenuPage("t", ["a"], "h") { Caption = "Which color  do you\nlike best?" };
        Assert.Equal(MenuPane.CaptionRows(plain.Caption!, 20, 3).Select(row => (row, false)), MenuPane.CaptionLines(plain, 20, 3));
        Assert.Empty(MenuPane.CaptionLines(new MenuPage("t", ["a"], "h"), 20, 3));

        var kept = plain with { CaptionKeepLines = true, Caption = "one two\nthree four five", CaptionNote = "a dim note" };
        Assert.Equal([("", true), ("a dim note", true), ("one two", false), ("three four five", false)], MenuPane.CaptionLines(kept, 20, 3));
        Assert.Equal([("one two", false), ("three four", false), ("five", false)], MenuPane.CaptionLines(kept, 10, 3));   // wrapped; the note cut first
        Assert.Equal([("one two", false), ("three f…", false)], MenuPane.CaptionLines(kept, 8, 2));                      // a legend past the room: the ellipsis
        Assert.Equal([("one two", false), ("three four five…", false)], MenuPane.CaptionLines(kept with { Caption = "one two\nthree four five\nsix" }, 16, 2));
        Assert.Equal([("", true), ("its note", true), ("caption", false)], MenuPane.CaptionLines(new MenuPage("t", ["a"], "h") { Caption = "caption", CaptionNote = "its note" }, 20, 3));
        Assert.Equal([("", true), ("only a note", true)], MenuPane.CaptionLines(new MenuPage("t", ["a"], "h") { CaptionNote = "only a note" }, 20, 3));

        // CaptionGap (2026-12-04, the user's ask): a blank row over the caption, outside its room; one blank with a note too; none with no caption.
        Assert.Equal([("", false), ("one two", false), ("three four five", false)], MenuPane.CaptionLines(kept with { CaptionNote = null, CaptionGap = true }, 20, 2));
        Assert.Equal([("", true), ("a dim note", true), ("one two", false), ("three four five", false)], MenuPane.CaptionLines(kept with { CaptionGap = true }, 20, 3));
        Assert.Empty(MenuPane.CaptionLines(new MenuPage("t", ["a"], "h") { CaptionGap = true }, 20, 3));
    }

    /// <summary>
    /// A button's named key presses it (2026-11-20, MenuButton.NamedKey, the memory-remember review's #19, #20, #37: /theme's → edit): on a stop row,
    /// never on a placeholder page or one with no stop; a tabbed page's by the letter key's rule (a button tied to the tab, or TabButtons), else
    /// → steps the tabs as ever. Delete stays the remove.
    /// </summary>
    [Fact]
    public async Task ANamedKey_PressesItsButton_OnlyWhereItMay()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        MenuButton[] buttons = [new MenuButton("edit", null) { NamedKey = ConsoleKey.RightArrow }, new MenuButton("delete", null)];
        var page = Page("a", "b") with { Buttons = buttons };

        Push(Keys.Down, Keys.Right);
        Assert.Equal(new MenuPick(0, 1, Button: 0), await menu.PickAsync(page, 0, CancellationToken.None));
        Push(Keys.Right, Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page with { Buttons = [new MenuButton("edit", null), buttons[1]] }, 0, CancellationToken.None));   // → nothing, then Enter
        Push(Keys.Delete);
        Assert.Equal(new MenuPick(0, 0, Remove: true), await menu.PickAsync(page with { Removes = true }, 0, CancellationToken.None));
        Push(Keys.Right, Keys.Escape);
        Assert.Null(await menu.PickAsync(page with { Placeholder = true }, 0, CancellationToken.None));   // a placeholder: no press
        Push(Keys.Right, Keys.Escape);
        Assert.Null(await menu.PickAsync(Page(SectionRule.Markup("Only"), "", "") with { Headings = new HashSet<int> { 0 }, Buttons = buttons }, 0, CancellationToken.None));   // no stop

        // A tabbed page: → steps the tabs unless the button is tied to the tab on show.
        Push(Keys.Right, Keys.Enter);
        Assert.Equal(new MenuPick(1, 0), await menu.PickAsync(Tabbed(0) with { Buttons = buttons }, 0, CancellationToken.None));
        Push(Keys.Right);
        Assert.Equal(new MenuPick(0, 0, Button: 0), await menu.PickAsync(Tabbed(0) with { Buttons = [buttons[0] with { Tab = 0 }] }, 0, CancellationToken.None));
        Push(Keys.Right, Keys.Enter);
        Assert.Equal(new MenuPick(2, 0), await menu.PickAsync(Tabbed(1) with { Buttons = [buttons[0] with { Tab = 0 }] }, 0, CancellationToken.None));   // another tab's
        Assert.Equal(0, MenuPane.NamedButtonFor(buttons, ConsoleKey.RightArrow, null));
        Assert.Null(MenuPane.NamedButtonFor(buttons, ConsoleKey.LeftArrow, null));
        Assert.Null(MenuPane.NamedButtonFor(buttons, ConsoleKey.RightArrow, null, ConsoleModifiers.Shift));   // 2026-11-29: modifiers must match
        menu.Close();
    }

    /// <summary>
    /// A named key with modifiers (2026-11-29, MenuButton.NamedModifiers: the favorites pane's Shift+Del = clear): Shift+Del and Shift+Backspace
    /// press it; a plain Del is still the row's remove, and a plain Backspace never presses it.
    /// </summary>
    [Fact]
    public async Task ANamedKeyWithModifiers_PressesOnlyWithThem()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        MenuButton[] buttons = [new MenuButton("clear", null) { NamedKey = ConsoleKey.Delete, NamedModifiers = ConsoleModifiers.Shift }];
        var page = Page("a", "b") with { Buttons = buttons, Removes = true };

        Push(new ConsoleKeyInfo('\0', ConsoleKey.Delete, shift: true, alt: false, control: false));
        Assert.Equal(new MenuPick(0, 0, Button: 0), await menu.PickAsync(page, 0, CancellationToken.None));
        Push(new ConsoleKeyInfo('\b', ConsoleKey.Backspace, shift: true, alt: false, control: false));
        Assert.Equal(new MenuPick(0, 0, Button: 0), await menu.PickAsync(page, 0, CancellationToken.None));
        Push(Keys.Delete);
        Assert.Equal(new MenuPick(0, 0, Remove: true), await menu.PickAsync(page, 0, CancellationToken.None));

        Assert.Equal(0, MenuPane.NamedButtonFor(buttons, ConsoleKey.Backspace, null, ConsoleModifiers.Shift));
        Assert.Null(MenuPane.NamedButtonFor(buttons, ConsoleKey.Backspace, null));
        Assert.Null(MenuPane.NamedButtonFor(buttons, ConsoleKey.Delete, null));
        Assert.Null(MenuPane.NamedButtonFor(buttons, ConsoleKey.Delete, null, ConsoleModifiers.Shift | ConsoleModifiers.Control));
        Assert.Null(MenuPane.NamedButtonFor(buttons, ConsoleKey.Backspace, null, ConsoleModifiers.Shift, backspaceIsDelete: false));

        // Review #4 (2026-11-29): with filter text typed, Shift+Backspace erases a character rather than pressing the button.
        Push(new ConsoleKeyInfo('\b', ConsoleKey.Backspace, shift: true, alt: false, control: false));
        Assert.Equal("a", (await menu.PickAsync(page with { Filter = "ab" }, 0, CancellationToken.None))!.Value.Filter);
        Push(new ConsoleKeyInfo('\b', ConsoleKey.Backspace, shift: true, alt: false, control: false));
        Assert.Equal(new MenuPick(0, 0, Button: 0), await menu.PickAsync(page with { Filter = "" }, 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>A held named key (2026-11-20): its queued presses go with the first, so none reaches the next page; another key queued stays.</summary>
    [Fact]
    public async Task ANamedKey_TakesItsQueuedPresses_AndLeavesTheNextKey()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var page = Page("a", "b") with { Buttons = [new MenuButton("edit", null) { NamedKey = ConsoleKey.RightArrow }] };
        Push(Keys.Right, Keys.Right, Keys.Right, Keys.Down, Keys.Enter);

        Assert.Equal(new MenuPick(0, 0, Button: 0), await menu.PickAsync(page, 0, CancellationToken.None));
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Page("a", "b"), 0, CancellationToken.None));   // → → gone; Down and Enter left
        menu.Close();
    }

    /// <summary>A question over a list (2026-11-20, the memory-remember review's #26): the list comes back on the rows it showed, not scrolled anew.</summary>
    [Fact]
    public async Task AList_AfterAQuestion_GetsItsViewportBack()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var rows = Enumerable.Range(1, 10).Select(i => "row " + i).ToArray();
        var question = new MenuPage("Delete row 10?", ["no", "yes"], "Enter = pick");

        Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 9), await menu.PickAsync(Page(rows), 9, CancellationToken.None));   // rows 6 to 10 on show
        Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(question, 0, CancellationToken.None));
        Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 5), await menu.PickAsync(Page(rows), 5, CancellationToken.None));

        // Rows 6 to 10 again, the cursor on row 6 at the top: without the stash it read rows 2 to 6, row 6 at the bottom.
        Assert.Contains("\n▸ row 6\n  row 7\n  row 8\n  row 9\n  row 10\n  " + MenuPane.MoreHint(5, 5, 10) + "\n", Output);
        Assert.DoesNotContain("\n  row 2\n  row 3\n  row 4\n  row 5\n▸ row 6\n", Output);
        menu.Close();
    }

    /// <summary>Two other pages in turn over a list (→ edit's question, then the editor's page): the list's viewport is the one given back.</summary>
    [Fact]
    public async Task AList_AfterTwoOtherPages_GetsItsOwnViewportBack()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var rows = Enumerable.Range(1, 10).Select(i => "row " + i).ToArray();
        var other = Enumerable.Range(1, 10).Select(i => "cell " + i).ToArray();

        Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 9), await menu.PickAsync(Page(rows), 9, CancellationToken.None));
        Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(new MenuPage("Copy it?", ["no", "yes"], "Enter = pick"), 0, CancellationToken.None));
        Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(new MenuPage("Editor", other, "Enter = pick"), 0, CancellationToken.None));
        Push(Keys.Enter);
        Assert.Equal(new MenuPick(0, 5), await menu.PickAsync(Page(rows), 5, CancellationToken.None));

        Assert.Contains("\n▸ row 6\n  row 7\n  row 8\n  row 9\n  row 10\n  " + MenuPane.MoreHint(5, 5, 10) + "\n", Output);
        menu.Close();
    }

    /// <summary>A growing caption's room (2026-10-10): the content less the strip, the status, a footer and up to four list rows; never under three.</summary>
    [Fact]
    public void CaptionRoom_LeavesTheListItsRows_AndNeverFallsUnderThree()
    {
        Assert.Equal(4, MenuPane.CaptionKeepRows);
        Assert.Equal(16, MenuPane.CaptionRoom(20, 1, 1, 0, 2));    // a short list keeps only its own rows
        Assert.Equal(14, MenuPane.CaptionRoom(20, 1, 1, 0, 10));   // a long one four, the rest scrolling
        Assert.Equal(8, MenuPane.CaptionRoom(20, 1, 1, 6, 4));     // a footer's rows too
        Assert.Equal(MenuPane.CaptionMaxRows, MenuPane.CaptionRoom(5, 1, 1, 0, 4));
    }

    /// <summary>
    /// A long question on a <see cref="MenuPage.CaptionGrows"/> page (2026-10-10, the user's ask: it was cut by the ellipsis) is
    /// drawn whole over its options; the same caption on any other page still stops at three rows.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Caption_Grows_OnlyWhereThePageSays(bool grows)
    {
        _console.Profile.Height = 24;
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Enter);
        // Thirty six-cell words: five to a 40-cell row, six rows.
        string question = string.Join(' ', Enumerable.Range(1, 30).Select(i => "word" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)));
        var page = MenuPage.Tabbed("Questions", [new MenuTab("One", ["( ) red", "( ) blue"]) { Caption = question }, new MenuTab("Submit", ["Submit"])], 0, "h")
            with { CaptionGrows = grows };

        Assert.Equal(new MenuPick(0, 0), await menu.PickAsync(page, 0, CancellationToken.None));

        if (grows)
        {
            Assert.Contains("\nword01 word02 word03 word04 word05\n", Output);
            Assert.Contains("\nword26 word27 word28 word29 word30\n \n▸ ( ) red\n  ( ) blue\n", Output);
            Assert.DoesNotContain("…", Output);
        }
        else
        {
            Assert.Matches(@"\nword11 word12 word13 word14 [^\n]*…\n \n▸ \( \) red\n", Output);
            Assert.DoesNotContain("word30", Output);
        }

        menu.Close();
    }

    [Fact]
    public void Markups_ArePinned()
    {
        Assert.Equal($"[{Theme.Label.ToMarkup()}]Settings › TTS voice[/]", MenuPane.TitleMarkup("Settings › TTS voice"));
        Assert.Equal("a[b]", Markup.Remove(MenuPane.TitleMarkup("a[b]")));   // escaped, not parsed
        Assert.Equal($"[{Theme.MenuHighlight.ToMarkup()}]▸ [#EFE6FF]on[/][/]", MenuPane.RowMarkup("[#EFE6FF]on[/]", active: true));
        Assert.Equal("  [#EFE6FF]on[/]", MenuPane.RowMarkup("[#EFE6FF]on[/]", active: false));
        Assert.Equal(TranscriptRenderer.NoticeMarkup("saved"), MenuPane.StatusMarkup(MenuPane.NoticeKind.Notice, "saved"));
        Assert.Equal(TranscriptRenderer.WarningMarkup("w"), MenuPane.StatusMarkup(MenuPane.NoticeKind.Warning, "w"));
        Assert.Equal(TranscriptRenderer.ErrorMarkup("e"), MenuPane.StatusMarkup(MenuPane.NoticeKind.Error, "e"));
    }

    // ── Headings (2026-10-03, /tools' Offered tab) ──────────────────────────

    /// <summary>Two sections: a heading, two rows, a gap; a heading, one row.</summary>
    private static MenuPage Sectioned() =>
        Page(SectionRule.Markup("Alpha", "2"), "a", "b", "", SectionRule.Markup("Beta", "1"), "c") with { Headings = new HashSet<int> { 0, 4 } };

    /// <summary>A heading as the pane prints it at 40 columns: the text, a space, the rule to the edge.</summary>
    private static string HeadingLine(string text) => text + " " + Rule(40 - TextCells.Width(text) - 1);

    [Fact]
    public void Stops_SkipHeadingsAndGaps_OnlyOnAPageWithHeadings()
    {
        var page = Sectioned();
        Assert.Equal([false, true, true, false, false, true], Enumerable.Range(0, 6).Select(page.IsStop));
        Assert.True(Page("a", "", "b").IsStop(1));   // no headings: an empty row is a row like any other
        Assert.Equal(1, page.StopFrom(0, +1));
        Assert.Equal(5, page.StopFrom(3, +1));
        Assert.Equal(2, page.StopFrom(3, -1));
        Assert.Equal(1, page.StopFrom(0, -1));        // none up from the top: the first down
        Assert.Equal(5, page.StopFrom(-1, -1, wrap: true));
        Assert.Equal(1, page.StopFrom(6, +1, wrap: true));
        Assert.Equal(5, page.StopFrom(99, +1));       // clamped to the last row, a stop
        Assert.Equal(0, Page().StopFrom(3, +1));
        Assert.Equal(2, (Page(SectionRule.Markup("Only"), "", "") with { Headings = new HashSet<int> { 0 } }).StopFrom(2, +1));   // no stop at all: the row itself
        Assert.Equal(2, (Page(SectionRule.Markup("Only"), "", "") with { Headings = new HashSet<int> { 0 } }).StopFrom(9, +1));   // clamped
        Assert.Equal(0, page.LeadRow(1));
        Assert.Equal(2, page.LeadRow(2));
        Assert.Equal(3, page.LeadRow(5));
        Assert.Equal(5, Page("a", "", "b", "c", "d", "e").LeadRow(5));   // no headings: the row itself
    }

    [Fact]
    public async Task Headings_AreRulesWithNoPointer_AndTheKeysStepOverThemAndTheGaps()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Down, Keys.Down, Keys.Enter);   // a (the opening row, past the heading) → b → over the gap and Beta → c
        Assert.Equal(new MenuPick(0, 5), await menu.PickAsync(Sectioned(), 0, CancellationToken.None));
        Assert.Contains("\n \n" + HeadingLine("── Alpha · 2") + "\n▸ a\n  b\n  \n" + HeadingLine("── Beta · 1") + "\n  c\n", Output);

        Push(Keys.Up, Keys.Enter);                // from a up past Alpha: wraps to c
        Assert.Equal(new MenuPick(0, 5), await menu.PickAsync(Sectioned(), 1, CancellationToken.None));
        Push(Keys.Down, Keys.Enter);              // from c down: wraps past Alpha to a
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Sectioned(), 5, CancellationToken.None));
        Push(Keys.End, Keys.Home, Keys.Enter);
        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Sectioned(), 2, CancellationToken.None));
        Push(Keys.PageDown, Keys.Enter);          // the page key lands on the last stop it reaches
        Assert.Equal(new MenuPick(0, 5), await menu.PickAsync(Sectioned(), 1, CancellationToken.None));
        Push(Keys.Enter);                         // opened on the gap: the next stop down
        Assert.Equal(new MenuPick(0, 5), await menu.PickAsync(Sectioned(), 3, CancellationToken.None));
        Assert.DoesNotContain("▸ ──", Output);
        menu.Close();
    }

    [Fact]
    public async Task AClickOnAHeadingOrAGap_IsAMiss_EvenTwice()
    {
        // The strip at 100, the spacer at 101, the rows from 102: Alpha 102, a 103, b 104, the gap 105, Beta 106, c 107.
        var (pane, input, keys) = ClickablePane(cursorTop: 100);
        using var _ = pane;
        pane.Show();
        var menu = new MenuPane(pane, keys);
        input.Push(Keys.Down);                    // b
        input.PushClick(0, 102);                  // Alpha, twice: nothing
        input.PushClick(0, 102);
        input.PushClick(0, 105);                  // the gap
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 2), await menu.PickAsync(Sectioned(), 0, CancellationToken.None));

        input.PushClick(0, 107);                  // c, twice: picked
        input.PushClick(0, 107);
        Assert.Equal(new MenuPick(0, 5), await menu.PickAsync(Sectioned(), 0, CancellationToken.None));
        menu.Close();
    }

    [Fact]
    public async Task ReachingTheTopOfASection_BringsItsHeadingIntoView()
    {
        // Twenty rows under one heading at the fixture's 12 lines: End scrolls the heading away, Home brings it back
        // with the first row (the viewport alone would stop at the row and leave the heading above it).
        var rows = new[] { SectionRule.Markup("Alpha") }.Concat(Enumerable.Range(1, 20).Select(i => "r" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToArray();
        var page = Page(rows) with { Headings = new HashSet<int> { 0 } };
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.End, Keys.Home, Keys.Enter);

        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(page, 0, CancellationToken.None));

        Assert.Contains("\n▸ r20\n", Output);
        Assert.EndsWith(HeadingLine("── Alpha") + "\n", Output[..Output.LastIndexOf("▸ r1\n", StringComparison.Ordinal)]);
        menu.Close();
    }

    [Fact]
    public async Task ATabsHeadings_FollowItsSwitch()
    {
        var tabs = new[]
        {
            new MenuTab("One", ["x", "y"]),
            new MenuTab("Two", Sectioned().Rows) { Headings = Sectioned().Headings },
        };
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Right, Keys.Enter);             // Two: the cursor past its heading

        Assert.Equal(new MenuPick(1, 1), await menu.PickAsync(MenuPage.Tabbed("Settings", tabs, 0, "keys"), 0, CancellationToken.None));
        Assert.Null(MenuPage.Tabbed("Settings", tabs, 0, "keys").Headings);
        Assert.Equal(tabs[1].Headings, MenuPage.Tabbed("Settings", tabs, 1, "keys").Headings);
        menu.Close();
    }

    /// <summary>The more row says where the view is (2026-10-04, the UI review: "↑/↓ for more" said neither): an arrow each way there is more, the rows shown, the count.</summary>
    [Fact]
    public void MoreHint_IsThePosition_WithAnArrowEachWayThereIsMore()
    {
        Assert.Equal(" ▼ 1–5 of 10", MenuPane.MoreHint(0, 5, 10));
        Assert.Equal("▲▼ 4–8 of 10", MenuPane.MoreHint(3, 5, 10));
        Assert.Equal("▲  6–10 of 10", MenuPane.MoreHint(5, 5, 10));
    }

    /// <summary>
    /// A page's footer (2026-10-04, the UI review: no settings row said what it does): the cursor's row described right under the list,
    /// its last line kept whole, the footer's rows kept blank for a row that says nothing, so the pane holds its height. Since
    /// 2026-10-05 a rule over it and its rows padded to the list's edge on the slab; four rows since 2026-10-07 (three before).
    /// </summary>
    [Fact]
    public async Task AFooter_DescribesTheCursorsRow_UnderTheList_AndKeepsItsRows()
    {
        _console.Profile.Height = 15;   // the fixture's 12 leave the two rows no room under five footer rows (four 2026-10-07, five 2026-10-10)
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        Push(Keys.Down, Keys.Escape);
        var page = Page("a", "b") with { Footer = (_, row) => row == 0 ? new MenuFooter("All about a.", "Default: x") : null };

        Assert.Null(await menu.PickAsync(page, 0, CancellationToken.None));

        string Slab(string text) => (MenuPane.NoPointer + text).PadRight(40);
        Assert.Contains("\n▸ a\n  b\n" + Rule(40) + "\n" + Slab("All about a.") + "\n" + Slab("Default: x") + "\n" + Slab("") + "\n" + Slab("") + "\n" + Slab("") + "\n" + Rule(40), Output);
        Assert.Contains("\n  a\n▸ b\n" + Rule(40) + "\n" + Slab("") + "\n" + Slab("") + "\n" + Slab("") + "\n" + Slab("") + "\n" + Slab("") + "\n" + Rule(40), Output);
        // A long text wraps to the rows its last line leaves; the last line keeps its own row.
        Assert.Equal(5, MenuPane.FooterRows);
        Assert.Equal(["one two", "three", "four", "five s…", "Defaul…"], MenuPane.FooterLines(new MenuFooter("one two three four five six seven", "Default: x"), 7));
        Assert.Equal(MenuPane.FooterRows, MenuPane.FooterLines(new MenuFooter("one two three four five six"), 7).Count);
    }

    /// <summary>
    /// The footer's slab (2026-10-05, the user's ask): each row in <see cref="Theme.MenuFooter"/> — the dim text on the panel fill —
    /// padded to the width, an empty row too, its text escaped.
    /// </summary>
    [Fact]
    public void AFooterRow_IsOnTheSlab_ToTheListsEdge()
    {
        Assert.Equal(new Style(Theme.Dim, Theme.PanelBg), Theme.MenuFooter);
        string slab = "[" + Theme.MenuFooter.ToMarkup() + "]";
        Assert.Equal(slab + "  All [[a]].   [/]", MenuPane.FooterSlabMarkup("All [a].", 13));
        Assert.Equal(slab + "     [/]", MenuPane.FooterSlabMarkup("", 5));
        Assert.Equal(slab + "  too long[/]", MenuPane.FooterSlabMarkup("too long", 4));   // FooterLines cuts it first; never negative
    }

    /// <summary>One cursor everywhere (2026-12-20): its highlight runs to the list's edge, as blanks on the row; the other rows end with their text.</summary>
    [Fact]
    public async Task TheCursorsHighlight_RunsToTheListsEdge()
    {
        using var pane = Pane();
        pane.Show();
        Push(Keys.Escape);

        Assert.Null(await new MenuPane(pane, _keys).PickAsync(Page("one", "two"), 0, CancellationToken.None));

        Assert.Contains("\n" + "▸ one".PadRight(40) + "\n  two\n", _console.Output);   // the raw output: the fixture's Output takes the blanks off
    }

    /// <summary>The band keeps its place from tab to tab (2026-12-20): the padding to the tallest tab goes over it, and a tab with nothing to say has none.</summary>
    [Fact]
    public async Task TheBand_StandsAtTheBottom_OnEveryTab_AndATabWithNoTextHasNone()
    {
        _console.Profile.Height = 30;
        using var pane = Pane();
        pane.Show();
        Push(Keys.Right, Keys.Right, Keys.Escape);
        var page = MenuPage.Tabbed("Settings", [new MenuTab("One", ["a", "b", "c"]), new MenuTab("Two", ["d"]), new MenuTab("Mute", ["e"])], 0, "Esc = back")
            with { Footer = (tab, _) => tab == 2 ? null : new MenuFooter("said") };

        Assert.Null(await new MenuPane(pane, _keys).PickAsync(page, 0, CancellationToken.None));

        string band = MenuLayout.Footer(new MenuFooter("said"), 40);
        Assert.Contains("\n▸ a\n  b\n  c\n" + band + Rule(40), Output);
        Assert.Contains("\n▸ d\n \n \n" + band + Rule(40), Output);
        Assert.Contains("\n▸ e\n" + string.Concat(Enumerable.Repeat(" \n", 2 + MenuPane.FooterRuleRows + MenuPane.FooterRows)) + Rule(40), Output);   // as tall, no slab
    }

    /// <summary>A heading at the bottom of a cut list is drawn blank until a row of its section is in view (2026-12-20); the list's count doesn't change.</summary>
    [Fact]
    public async Task AHeadingAtTheBottomOfThePage_WaitsForItsFirstRow()
    {
        _console.Profile.Height = 12;
        using var pane = Pane();
        pane.Show();
        Push(Keys.Escape);
        int room = 0;
        var probe = Numbered(30);
        Assert.Null(await new MenuPane(pane, _keys).PickAsync(Page(probe), 0, CancellationToken.None));
        room = int.Parse(System.Text.RegularExpressions.Regex.Match(Output, "▼ 1–(\\d+) of").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

        // The heading lands on the last row in view.
        var rows = Numbered(30).ToList();
        rows[room - 1] = SectionRule.Markup("Later");
        Push(Keys.Escape);
        int mark = Output.Length;
        Assert.Null(await new MenuPane(pane, _keys).PickAsync(Page([.. rows]) with { Headings = new HashSet<int> { room - 1 } }, 0, CancellationToken.None));

        Assert.DoesNotContain("Later", Output[mark..]);
        Assert.Contains("▼ 1–" + room.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of", Output[mark..]);
    }

    /// <summary>A hint too wide loses pieces, never Enter or Esc (2026-12-20): the scroll keys first, then the move keys, then from the right.</summary>
    [Fact]
    public void AHintTooWide_LosesItsPieces_NeverEnterOrEsc()
    {
        const string hint = "↑/↓ PgUp/PgDn = scroll · ↑/↓ = move · Enter = open · Alt + r refresh · m more · Esc = close";
        Assert.Equal(hint, MenuFilter.Fitted(hint, TextCells.Width(hint)));
        Assert.Equal("↑/↓ = move · Enter = open · Alt + r refresh · m more · Esc = close", MenuFilter.Fitted(hint, TextCells.Width(hint) - 1));
        Assert.Equal("Enter = open · Alt + r refresh · m more · Esc = close", MenuFilter.Fitted(hint, 60));
        Assert.Equal("Enter = open · Alt + r refresh · Esc = close", MenuFilter.Fitted(hint, 45));   // the Alt run's last piece, its prefix kept
        Assert.Equal("Enter = open · Esc = close", MenuFilter.Fitted(hint, 30));
        Assert.Equal("Esc = close", MenuFilter.Fitted(hint, 15));
    }

    /// <summary>The footer takes its rule's row and its text's from the list (2026-10-05): a long list shows that many rows fewer.</summary>
    [Fact]
    public async Task AFooter_TakesItsRuleAndRows_FromTheList()
    {
        _console.Profile.Height = 40;
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var rows = Enumerable.Range(0, 60).Select(i => "row" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Push(Keys.Escape, Keys.Escape);

        Assert.Null(await menu.PickAsync(Page(rows), 0, CancellationToken.None));
        Assert.Null(await menu.PickAsync(Page(rows) with { Footer = (_, row) => row == 0 ? new MenuFooter("said") : null }, 0, CancellationToken.None));

        var shown = System.Text.RegularExpressions.Regex.Matches(Output, "▼ 1–(\\d+) of 60")
            .Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Distinct().ToList();
        Assert.Equal(2, shown.Count);
        Assert.Equal(shown[0] - MenuPane.FooterRuleRows - MenuPane.FooterRows, shown[1]);
    }

    /// <summary>
    /// The caption's ghost (2026-12-05, <c>/hf</c>'s completion): drawn after the caret on whichever row holds it, cut to the room left,
    /// nothing with no caret or no room.
    /// </summary>
    [Fact]
    public void GhostAt_FindsTheCaretsRow_AndCutsTheGhost()
    {
        (string, bool)[] rows = [("legend", true), ("Search: unsloth qwen vi" + MenuPane.GhostCaret, false), ("14 of 100", false)];
        Assert.Equal((1, "sion"), MenuPane.GhostAt(rows, "sion", 60));
        int width = TextCells.Width(rows[1].Item1);
        Assert.Equal((1, "si"), MenuPane.GhostAt(rows, "sion", width + 2));
        Assert.Null(MenuPane.GhostAt(rows, "sion", width));   // a full row
        Assert.Null(MenuPane.GhostAt([("no caret here", false)], "sion", 60));
        Assert.Null(MenuPane.GhostAt(rows, "", 60));
    }

    /// <summary>Tab with a ghost returns <see cref="MenuPick.Complete"/> (2026-12-05); without one it steps the tab; Shift+Tab always steps it.</summary>
    [Fact]
    public async Task Tab_WithAGhost_Completes_ShiftTabStillSteps()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var ghosted = Tabbed(0) with { CaptionGhost = "sion" };

        Push(Keys.Tab);
        Assert.Equal(new MenuPick(0, 0, Complete: true), await menu.PickAsync(ghosted, 0, CancellationToken.None));
        Push(Keys.Tab, Keys.Enter);
        Assert.Equal(new MenuPick(1, 0), await menu.PickAsync(Tabbed(0), 0, CancellationToken.None));
        Push(Keys.ShiftTab, Keys.Enter);
        Assert.Equal(new MenuPick(2, 0), await menu.PickAsync(ghosted, 0, CancellationToken.None));
        menu.Close();
    }

    /// <summary>A named key with <see cref="MenuButton.OnAnyPage"/> (2026-12-05, <c>/hf</c>'s F5) works on a placeholder page; without it, it doesn't.</summary>
    [Fact]
    public async Task ANamedKey_OnAnyPage_WorksOnAPlaceholder()
    {
        using var pane = Pane();
        pane.Show();
        var menu = new MenuPane(pane, _keys);
        var f5 = new ConsoleKeyInfo('\0', ConsoleKey.F5, shift: false, alt: false, control: false);
        var page = Page("Searching…") with { Placeholder = true };

        Push(f5);
        Assert.Equal(new MenuPick(0, 0, Button: 0), await menu.PickAsync(page with { Buttons = [new MenuButton("refresh", null) { NamedKey = ConsoleKey.F5, OnAnyPage = true }] }, 0, CancellationToken.None));
        Push(f5, Keys.Escape);
        Assert.Null(await menu.PickAsync(page with { Buttons = [new MenuButton("refresh", null) { NamedKey = ConsoleKey.F5 }] }, 0, CancellationToken.None));
        menu.Close();
    }
}

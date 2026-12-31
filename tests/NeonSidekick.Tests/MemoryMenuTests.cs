using NeonSidekick.App;
using NeonSidekick.Memory;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public class MemoryMenuTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly TestConsole _console = new();
    private readonly MemoryStore _store;
    private readonly MemoryMenu _menu;

    public MemoryMenuTests()
    {
        _console.Interactive();
        _console.Profile.Width = 100;
        _store = new MemoryStore(_dir);
        _menu = new MemoryMenu(_console, _store, new TranscriptRenderer(_console), NoPane(_console));
    }

    /// <summary>A menu pane over a console without geometry: disabled, so the list is the Spectre prompt.</summary>
    private static MenuPane NoPane(IAnsiConsole console) =>
        new(new ScreenPane(console, null, new ManualTimeProvider()), new KeySource(console.Input, TimeSpan.FromMilliseconds(1)));

    /// <summary>The prompt host's title: the label and the keys joined.</summary>
    private static string PromptTitle => SettingsMenu.PromptTitle(MemoryMenu.Title, MemoryMenu.PlainKeys);   // no input row: no add (2026-10-13)

    public void Dispose()
    {
        _console.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void Push(params ConsoleKeyInfo[] keys)
    {
        foreach (var key in keys)
        {
            _console.Input.PushKey(key);
        }
    }

    private void Seed(params string[] texts)
    {
        foreach (var text in texts)
        {
            _store.Add(text);
        }
    }

    [Fact]
    public async Task Empty_SaysSo_AndOpensNoMenu()
    {
        await _menu.ShowAsync(CancellationToken.None);

        Assert.Contains("  · " + MemoryMenu.EmptyNotice, MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(PromptTitle, MenuLayout.Rows(_console.Output));
    }

    [Fact]
    public async Task Escape_RemovesNothing()
    {
        Seed("one", "two");
        Push(Keys.Escape);

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.Title + "   Enter = choose · Esc = close", MenuLayout.Rows(_console.Output));
        Assert.Contains("one", MenuLayout.Rows(_console.Output));
        Assert.Contains("two", MenuLayout.Rows(_console.Output));
        Assert.Equal(new[] { "one", "two" }, _store.Snapshot());
        Assert.DoesNotContain("(removed:", MenuLayout.Rows(_console.Output));
    }

    [Fact]
    public async Task Enter_RemovesTheHighlightedRow_AndShowsTheListAgain()
    {
        Seed("one", "two", "three");
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the row, forget (the choice since 2026-10-13; no edit without an input row), then Yes (asked since 2026-10-07)

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Contains("  · (💾 removed: two)", MenuLayout.Rows(_console.Output));
        Assert.Equal(new[] { "one", "three" }, _store.Snapshot());
        Assert.Equal(new[] { "one", "three" }, new MemoryStore(_dir).Snapshot());
        // The title was drawn twice: once before the removal and once after.
        Assert.True(MenuLayout.Rows(_console.Output).Split(PromptTitle).Length - 1 >= 2);
    }

    /// <summary>The removal asks (2026-10-07, the consistency pass), No on the cursor: Enter there keeps the memory.</summary>
    [Fact]
    public async Task TheRemovalAsks_AndNoKeepsTheMemory()
    {
        Seed("one", "two");
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Enter, Keys.Escape);   // the row, forget, No, then close

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.RemovePrompt("two"), MenuLayout.Rows(_console.Output));
        Assert.Contains(ChatScreen.KeptNotice, MenuLayout.Rows(_console.Output));
        Assert.Equal(new[] { "one", "two" }, new MemoryStore(_dir).Snapshot());
    }

    [Fact]
    public async Task RemovingTheLastRow_EndsWithTheEmptyNotice()
    {
        Seed("only");
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter);   // the row, forget, then Yes (asked since 2026-10-07)

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Contains("  · (💾 removed: only)", MenuLayout.Rows(_console.Output));
        Assert.Contains("  · " + MemoryMenu.EmptyNotice, MenuLayout.Rows(_console.Output));
        Assert.Equal(0, _store.Count);
    }

    [Fact]
    public async Task TwoRemovals_KeepTheCursorWhereItWas()
    {
        Seed("one", "two", "three");
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Enter, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // remove "two", then the row now under the cursor: "three"; each chosen and asked

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Equal(new[] { "one" }, _store.Snapshot());
        Assert.Contains("(💾 removed: two)", MenuLayout.Rows(_console.Output));
        Assert.Contains("(💾 removed: three)", MenuLayout.Rows(_console.Output));
    }

    [Fact]
    public async Task NonInteractiveConsole_PrintsTheNumberedList_AndRemovesNothing()
    {
        using var plain = new TestConsole();
        plain.Profile.Width = 100;
        Seed("one", "two");
        var menu = new MemoryMenu(plain, _store, new TranscriptRenderer(plain), NoPane(plain));

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("  · 1. ", plain.Output);
        Assert.Contains("  one", plain.Output);
        Assert.Contains("  · 2. ", plain.Output);
        Assert.Contains("  two", plain.Output);
        Assert.DoesNotContain(PromptTitle, plain.Output);
        Assert.Equal(2, _store.Count);
    }

    // ── On the pane ─────────────────────────────────────────────────────────

    /// <summary>The menu over a pane with geometry: the list is a level of the pane, the removal notice its status line.</summary>
    private (MemoryMenu Menu, ScreenPane Pane) PaneMenu()
    {
        _console.Profile.Height = 40;
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        var keys = new KeySource(_console.Input, TimeSpan.FromMilliseconds(1));
        var menu = new MemoryMenu(new ConsoleWithInput(pane, keys), _store, new TranscriptRenderer(pane), new MenuPane(pane, keys));
        pane.Show();
        return (menu, pane);
    }

    /// <summary>The hint of a pane with no buttons and no folder (2026-12-19: it filters, so no longer the plain prompt's).</summary>
    private static readonly string BareKeys = MemoryMenu.ListKeys(any: true, tabs: false, remember: false, mode: false);

    private static string Rule(int width) => new(ScreenPane.RuleGlyph, width);

    /// <summary>A title or strip row as the pane prints it since 2026-09-18: the text, then the × close glyph in column width − 2.</summary>
    private static string Titled(string row, int width = 100) => row + new string(' ', width - 2 - TextCells.Width(row)) + ScreenPane.CloseGlyph;

    /// <summary>A row as the pane prints it: the date, two spaces, the text.</summary>
    private static string Row(MemoryEntry entry) => MemoryMenu.DateLabel(entry) + "  " + entry.Text;

    [Fact]
    public async Task OnThePane_TheListIsTheOverlay_AndEscapeClosesIt()
    {
        Seed("one", "two");
        var (menu, pane) = PaneMenu();
        var rows = _store.EntriesSnapshot().Select(Row).ToList();
        int flow = pane.FlowRow;
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        // The highlighted memory in full under the list (2026-10-07): the footer band.
        Assert.Contains(Rule(100) + "\n" + Titled(MemoryMenu.Title) + "\n \n▸ " + rows[0] + "\n  " + rows[1] + "\n" + MenuLayout.Footer(new MenuFooter("one"), 100) + Rule(100) + "\n" + BareKeys + "\n", MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(PromptTitle, MenuLayout.Rows(_console.Output));
        Assert.False(pane.OverlayOpen);
        Assert.Equal(flow, pane.FlowRow);   // nothing reached the transcript
        Assert.Equal(new[] { "one", "two" }, _store.Snapshot());
        pane.Dispose();
    }

    /// <summary>
    /// A long memory (2026-10-07, the user's ask): its row cut to the line, its whole text in the footer under the list, wrapped to the
    /// band's rows; the cursor moved, the next one's. A memory near the 300-character cap reads whole at 80 columns.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheHighlightedMemory_ShowsWholeUnderTheList()
    {
        string longOne = string.Join(' ', Enumerable.Repeat("the user prefers PowerShell for build.ps1 runs", 6));
        Assert.True(longOne.Length > 270 && longOne.Length <= MemoryStore.MaxTextLength);
        Seed(longOne, "short");
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MenuLayout.Footer(new MenuFooter(longOne), 100), MenuLayout.Rows(_console.Output));
        Assert.Contains(MenuLayout.Footer(new MenuFooter("short"), 100), MenuLayout.Rows(_console.Output));
        Assert.Equal(longOne, string.Join(' ', MenuPane.FooterLines(new MenuFooter(longOne), 80 - MenuPane.NoPointer.Length)));   // whole at 80 columns
        Assert.Null(MemoryMenu.Footer([], 0));
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_EnterRemoves_TheNoticeIsTheStatusLine_AndTheListReshows()
    {
        Seed("one", "two", "three");
        var (menu, pane) = PaneMenu();
        var rows = _store.EntriesSnapshot().Select(Row).ToList();
        int flow = pane.FlowRow;
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the row, forget, then Yes (asked since 2026-10-07)

        await menu.ShowAsync(CancellationToken.None);

        // The re-shown list: the notice on the pane's top rule (2026-12-30), the cursor on the row that slid up.
        PaneMessage.AssertOnRule(MenuLayout.Rows(_console.Output), "(💾 removed: two)", "\n▸ " + rows[2] + "\n");
        HeldRows.AssertContains("\n" + Titled(MemoryMenu.Title) + "\n \n  " + rows[0] + "\n▸ " + rows[2] + "\n" + MenuLayout.Footer(new MenuFooter("three"), 100), Rule(100) + "\n" + BareKeys + "\n", MenuLayout.Rows(_console.Output));
        Assert.Equal(flow, pane.FlowRow);   // the notice was a status line, not a transcript line
        Assert.False(pane.OverlayOpen);
        Assert.Equal(new[] { "one", "three" }, new MemoryStore(_dir).Snapshot());
        pane.Dispose();
    }

    /// <summary>
    /// Delete goes straight to the forget question (2026-10-16, the user's ask), skipping Enter's edit/disable/forget choice: No keeps the
    /// memory, Yes forgets it.
    /// </summary>
    [Fact]
    public async Task OnThePane_DeleteAsksToForget_SkippingTheChoice()
    {
        Seed("one", "two", "three");
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Delete, Keys.Enter,      // two: No (the cursor starts on it)
            Keys.Delete, Keys.Down, Keys.Enter,       // two again: Yes
            Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.RemovePrompt("two"), MenuLayout.Rows(_console.Output));
        Assert.Contains(ChatScreen.KeptNotice, MenuLayout.Rows(_console.Output));
        Assert.Contains("(💾 removed: two)", MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(MemoryMenu.ForgetWord.PadRight(MemoryMenu.ActionWordWidth), MenuLayout.Rows(_console.Output));   // the choice never drawn
        Assert.Equal(new[] { "one", "three" }, new MemoryStore(_dir).Snapshot());
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_RemovingTheLastRow_ClosesThePane_ThenTheEmptyNoticeGoesToTheTranscript()
    {
        Seed("only");
        var (menu, pane) = PaneMenu();
        int flow = pane.FlowRow;
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter);   // the row, forget, then Yes (asked since 2026-10-07)

        await menu.ShowAsync(CancellationToken.None);

        Assert.False(pane.OverlayOpen);
        Assert.Contains("  · " + MemoryMenu.EmptyNotice + "\n", MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain("(💾 removed: only)", MenuLayout.Rows(_console.Output));   // said to a status line the close forgot
        Assert.Equal(flow + 1, pane.FlowRow);
        Assert.Equal(0, _store.Count);
        pane.Dispose();
    }

    /// <summary>The menu over a pane with Memory mode's buttons wired (2026-10-03; three modes since 2026-10-04): the setting is <paramref name="mode"/>, each change recorded.</summary>
    private (MemoryMenu Menu, ScreenPane Pane, List<MemoryAccess> Switched) SwitchMenu(MemoryAccess mode)
    {
        _console.Profile.Height = 40;
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        var keys = new KeySource(_console.Input, TimeSpan.FromMilliseconds(1));
        var switched = new List<MemoryAccess>();
        var menu = new MemoryMenu(new ConsoleWithInput(pane, keys), _store, new TranscriptRenderer(pane), new MenuPane(pane, keys),
            () => mode, value => { mode = value; switched.Add(value); return true; });
        pane.Show();
        return (menu, pane, switched);
    }

    private static string SwitchTitle(MemoryAccess mode) => TabStrips.Row(MemoryMenu.Title, MemoryMenu.Buttons(mode));

    /// <summary>
    /// Memory mode's button on the title row (2026-10-03, the user's ask: ask/yolo's shape; three buttons from 2026-10-04, one cycling
    /// button since later on 2026-10-13): M steps read-write → read-only → off → read-write, the list back after each; the hint names the
    /// key; the rows are untouched.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheModeButtonStepsMemoryMode()
    {
        Seed("one");
        var (menu, pane, switched) = SwitchMenu(MemoryAccess.ReadWrite);
        Push(Keys.Alt('m'), Keys.Alt('m'), Keys.Alt('m'), Keys.Escape);   // Alt since 2026-12-19: a bare letter filters

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal([MemoryAccess.ReadOnly, MemoryAccess.Disabled, MemoryAccess.ReadWrite], switched);
        Assert.Contains("\n" + Titled(SwitchTitle(MemoryAccess.ReadWrite)) + "\n", MenuLayout.Rows(_console.Output));
        Assert.Contains("\n" + Titled(SwitchTitle(MemoryAccess.ReadOnly)) + "\n", MenuLayout.Rows(_console.Output));
        Assert.Contains("\n" + MemoryMenu.ListKeys(any: true, tabs: false, remember: false, mode: true) + "\n", MenuLayout.Rows(_console.Output));   // no input row: no add
        Assert.Equal(["one"], _store.Snapshot());
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    /// <summary>With the switch the pane opens with nothing remembered (2026-10-03): one dim row Enter does nothing on, and the last removal stays open on it.</summary>
    [Fact]
    public async Task OnThePane_WithTheSwitch_AnEmptyStoreOpens_AndTheLastRemovalStaysOpen()
    {
        Seed("only");
        var (menu, pane, switched) = SwitchMenu(MemoryAccess.Disabled);
        int flow = pane.FlowRow;
        Push(Keys.Enter, Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Enter, Keys.Char('m'), Keys.Escape);   // forget it (Yes), Enter on the empty row, off → read-write, close

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(0, _store.Count);
        Assert.Equal([MemoryAccess.ReadWrite], switched);
        PaneMessage.AssertOnRule(MenuLayout.Rows(_console.Output), "(💾 removed: only)", "\n" + Titled(SwitchTitle(MemoryAccess.Disabled)) + "\n \n▸ " + MemoryMenu.EmptyRow + "\n");
        Assert.Contains("\n" + MemoryMenu.ListKeys(any: false, tabs: false, remember: false, mode: true) + "\n", MenuLayout.Rows(_console.Output));
        Assert.Equal(flow, pane.FlowRow);   // nothing reached the transcript
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [Fact]
    public async Task WithTheSwitch_ButNoPane_TheEmptyStoreStillSaysSo()
    {
        var menu = new MemoryMenu(_console, _store, new TranscriptRenderer(_console), NoPane(_console), () => MemoryAccess.ReadWrite, _ => true);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("  · " + MemoryMenu.EmptyNotice, MenuLayout.Rows(_console.Output));
    }

    [Fact]
    public void Labels_ArePinned()
    {
        var dated = new MemoryEntry { Text = "x [y]", SavedAt = new DateTimeOffset(2026, 9, 11, 18, 0, 0, TimeSpan.Zero) };
        var undated = new MemoryEntry { Text = "z" };

        Assert.Equal("💾 Memory", MemoryMenu.Title);
        Assert.Equal("Enter = choose · Esc = close", MemoryMenu.PlainKeys);
        Assert.Equal("(💾 nothing remembered)", MemoryMenu.EmptyNotice);
        // The Alt keys, the tabs and the filter since 2026-12-19, as the mockup had them.
        Assert.Equal("Enter = choose · ←/→ = tabs · Alt + r remember · m mode · type = filter · Esc = close", MemoryMenu.Keys);
        Assert.Equal("Enter = choose · ←/→ = tabs · Alt + r remember · m mode · Backspace = erase · Esc = clear filter", MenuFilter.Hint(MemoryMenu.Keys, "x"));
        Assert.Equal("Alt + r remember · m mode · Esc = close", MemoryMenu.EmptyPaneKeys);
        Assert.Equal("Enter = choose · Alt + m mode · type = filter · Esc = close", MemoryMenu.ListKeys(any: true, tabs: false, remember: false, mode: true));
        Assert.Equal("Enter = choose · type = filter · Esc = close", BareKeys);
        Assert.Equal(["All", "Profile", "This folder"], MemoryText.TabTitles);
        Assert.Equal("💾 Where should this apply?", MemoryText.WhereTitle);
        Assert.Equal(["profile     [#9A8BB8]offer it in every folder[/]", "folder      [#9A8BB8]offer it only while working in this folder[/]"], MemoryMenu.WhereRows());
        Assert.Equal(["mode: read-write", "+ remember"], MemoryMenu.Buttons(MemoryAccess.ReadWrite, remember: true).Select(b => b.Title));
        Assert.Equal('r', MemoryMenu.Buttons(MemoryAccess.ReadWrite, remember: true)[^1].Key);   // 'a' until 2026-11-20
        Assert.Equal("💾 \"x\"", MemoryMenu.ActionTitle("x"));
        Assert.Equal("Enter = choose · Esc = back", MemoryMenu.ActionKeys);
        Assert.Equal("(💾 edited: x)", MemoryMenu.EditedNotice("x"));
        Assert.Equal("(💾 disabled: x)", MemoryMenu.DisabledNotice("x"));
        Assert.Equal("(💾 enabled: x)", MemoryMenu.EnabledNotice("x"));
        Assert.Equal("Another memory already says that: x", MemoryMenu.DuplicateError("x"));
        Assert.Equal("disabled: not offered to the model", MemoryMenu.DisabledFooter);
        Assert.Equal("[#9A8BB8]2026-09-11  x [[y]][/]", MemoryMenu.RowMarkup(new MemoryEntry { Text = "x [y]", SavedAt = dated.SavedAt, Disabled = true }));   // the whole line greyed
        Assert.Equal(["mode: read-write"], MemoryMenu.Buttons(MemoryAccess.ReadWrite).Select(b => b.Title));
        Assert.Equal(["mode: read-only"], MemoryMenu.Buttons(MemoryAccess.ReadOnly).Select(b => b.Title));
        Assert.Equal(["mode: off"], MemoryMenu.Buttons(MemoryAccess.Disabled).Select(b => b.Title));
        Assert.All(MemoryMenu.Buttons(MemoryAccess.ReadOnly, remember: true), b => Assert.False(b.On));   // never lit, as /queue's
        Assert.Equal(['m'], MemoryMenu.Buttons(MemoryAccess.Disabled).Select(b => b.Key!.Value));
        Assert.Equal([MemoryAccess.ReadOnly, MemoryAccess.Disabled, MemoryAccess.ReadWrite], new[] { MemoryAccess.ReadWrite, MemoryAccess.ReadOnly, MemoryAccess.Disabled }.Select(MemoryMenu.NextMode));
        Assert.Equal("(💾 removed: x)", MemoryMenu.RemovedNotice("x"));
        Assert.Equal("Could not remove the memory: locked", MemoryMenu.RemoveFailedError("locked"));
        Assert.Equal("2026-09-11", MemoryMenu.DateLabel(dated));
        Assert.Equal("----------", MemoryMenu.DateLabel(undated));
        Assert.Equal("[#9A8BB8]2026-09-11[/]  x [[y]]", MemoryMenu.RowMarkup(dated));
        Assert.Equal(new[] { "1. 2026-09-11  x [y]", "2. ----------  z" }, MemoryMenu.ListLines(new[] { dated, undated }));
    }

    // ── Edit, disable, add (2026-10-13, the user's ask) ─────────────────────

    /// <summary>The menu over a pane with an input row (the screen's), Memory mode's switch wired at read-write.</summary>
    /// <summary>
    /// The pane with its input row; <paramref name="meanwhile"/> runs once, after the list's snapshot and before its first pick (a page's change);
    /// Memory mode's switch starts at <paramref name="mode"/>; <paramref name="folder"/> is the working folder (2026-12-19: the tabs and the question).
    /// </summary>
    private (MemoryMenu Menu, ScreenPane Pane) InputMenu(Action? meanwhile = null, MemoryAccess mode = MemoryAccess.ReadWrite, string? folder = null)
    {
        _console.Profile.Height = 40;
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        var keys = new KeySource(_console.Input, TimeSpan.FromMilliseconds(1));
        var line = new InputLine(pane, keys);
        var menu = new MemoryMenu(new ConsoleWithInput(pane, keys), _store, new TranscriptRenderer(pane), new MenuPane(pane, keys), () => mode, value => { mode = value; return true; }, () =>
        {
            Interlocked.Exchange(ref meanwhile, null)?.Invoke();
            return line;
        }, folder is null ? null : () => folder);
        pane.Show();
        return (menu, pane);
    }

    private void Type(string text)
    {
        foreach (char c in text)
        {
            _console.Input.PushKey(Keys.Char(c));
        }
    }

    /// <summary>A row's choice: edit first, then disable, then forget; edit on the input row, pre-filled, saves the new text, its date kept.</summary>
    [Fact]
    public async Task OnThePane_ARowOffersEditDisableForget_AndEditSavesTheNewText()
    {
        Seed("one", "two");
        var (menu, pane) = InputMenu();
        Push(Keys.Down, Keys.Enter, Keys.Enter);   // the row, edit
        Push(Keys.End);
        Type(" too");
        Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.ActionTitle("two"), MenuLayout.Rows(_console.Output));
        foreach (string word in new[] { MemoryMenu.EditWord, MemoryMenu.DisableWord, MemoryMenu.ForgetWord })
        {
            Assert.Contains(word, MenuLayout.Rows(_console.Output));
        }

        Assert.Contains("(💾 edited: two too)", MenuLayout.Rows(_console.Output));
        Assert.Equal(["one", "two too"], new MemoryStore(_dir).Snapshot());
        pane.Dispose();
    }

    /// <summary>
    /// Disable: kept and listed, its line greyed and the footer saying so, but not offered to the model (the snapshot the prompt reads);
    /// the choice then offers enable, which offers it again.
    /// </summary>
    [Fact]
    public async Task OnThePane_DisableKeepsTheMemory_OutOfTheModelsView_AndEnableBringsItBack()
    {
        Seed("one", "two");
        var (menu, pane) = InputMenu();
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the row, disable

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("(💾 disabled: two)", MenuLayout.Rows(_console.Output));
        Assert.Equal(["one"], _store.Snapshot());
        Assert.Equal(["one"], new MemoryStore(_dir).Snapshot());   // on disk too
        Assert.Equal(2, _store.EntriesSnapshot().Count);
        Assert.True(_store.EntriesSnapshot()[1].Disabled);
        Assert.Contains(MemoryMenu.DisabledFooter, MenuLayout.Rows(_console.Output));
        pane.Dispose();

        (menu, pane) = InputMenu();
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the row, enable
        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.EnableWord, MenuLayout.Rows(_console.Output));
        Assert.Contains("(💾 enabled: two)", MenuLayout.Rows(_console.Output));
        Assert.Equal(["one", "two"], _store.Snapshot());
        pane.Dispose();
    }

    /// <summary>
    /// A memory the page turned off after the list was drawn (2026-10-19, the code review): the choice reads it as it is now, so the toggle turns
    /// it back on — it flipped the drawn state, failed, and said the memory was gone.
    /// </summary>
    [Fact]
    public async Task OnThePane_AToggle_ReadsTheMemoryAsItIsNow_NotAsDrawn()
    {
        Seed("one", "two");
        var (menu, pane) = InputMenu(() => _store.SetDisabled("two", true));
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter, Keys.Escape);   // the row, the toggle

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.EnableWord, MenuLayout.Rows(_console.Output));
        Assert.Contains("(💾 enabled: two)", MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(MemoryMenu.MissingError, MenuLayout.Rows(_console.Output));
        Assert.Equal(["one", "two"], _store.Snapshot());
        pane.Dispose();
    }

    /// <summary>A memory the page forgot after the list was drawn: said so at once, no choice offered (2026-10-19).</summary>
    [Fact]
    public async Task OnThePane_AMemoryForgottenMeanwhile_IsSaidGone()
    {
        Seed("one", "two");
        var (menu, pane) = InputMenu(() => _store.Remove("two"));
        Push(Keys.Down, Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.MissingError, MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(MemoryMenu.ActionTitle("two"), MenuLayout.Rows(_console.Output));
        Assert.Equal(["one"], _store.Snapshot());
        pane.Dispose();
    }

    /// <summary>A disabled memory can still be edited, and stays disabled.</summary>
    [Fact]
    public async Task OnThePane_ADisabledMemory_CanBeEdited_AndStaysDisabled()
    {
        Seed("one");
        _store.SetDisabled("one", true);
        var (menu, pane) = InputMenu();
        Push(Keys.Enter, Keys.Enter, Keys.End);   // the row, edit
        Type("!");
        Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("one!", _store.EntriesSnapshot()[0].Text);
        Assert.True(_store.EntriesSnapshot()[0].Disabled);
        Assert.Empty(_store.Snapshot());
        pane.Dispose();
    }

    /// <summary>
    /// The title row's add (r; a until 2026-11-20, the user's call: + remember, as /memory remember): a new memory typed on the input row,
    /// /memory remember's notice; an empty store opens with it too. a does nothing now.
    /// </summary>
    [Fact]
    public async Task OnThePane_AddTypesANewMemory_OnAnEmptyStoreToo()
    {
        var (menu, pane) = InputMenu();
        Push(Keys.Char('a'));   // nothing: no input row opens, so "likes tea" below goes to r's
        Push(Keys.Char('r'));
        Type("likes tea");
        Push(Keys.Enter, Keys.Alt('r'));   // Alt with a memory there: the bare letter filters now (2026-12-19)
        Type("likes tea");   // a duplicate: said so, nothing added
        Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.RememberButton, MenuLayout.Rows(_console.Output));
        Assert.Contains(ChatScreen.RememberedNotice("likes tea"), MenuLayout.Rows(_console.Output));
        Assert.Contains(ChatScreen.AlreadyRememberedNotice("likes tea"), MenuLayout.Rows(_console.Output));
        Assert.Equal(["likes tea"], new MemoryStore(_dir).Snapshot());
        pane.Dispose();
    }

    /// <summary>Memory mode off (2026-11-20, the memory-remember review's #58): + remember still adds, as /memory remember and the page's ⇪ do.</summary>
    [Fact]
    public async Task OnThePane_RememberAdds_WithMemoryOff()
    {
        var (menu, pane) = InputMenu(mode: MemoryAccess.Disabled);
        Push(Keys.Char('r'));
        Type("likes tea");
        Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.RememberButton, MenuLayout.Rows(_console.Output));
        Assert.Contains(ChatScreen.RememberedNotice("likes tea"), MenuLayout.Rows(_console.Output));
        Assert.Equal(["likes tea"], new MemoryStore(_dir).Snapshot());
        pane.Dispose();
    }

    /// <summary>
    /// The pane with its input row but no Memory switch (2026-10-13, the code review): an empty store opens it, + remember the way in — it
    /// was unreachable, the empty store saying so and closing.
    /// </summary>
    [Fact]
    public async Task OnThePane_WithoutTheSwitch_AnEmptyStoreOpens_ForAdd()
    {
        _console.Profile.Height = 40;
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        var keys = new KeySource(_console.Input, TimeSpan.FromMilliseconds(1));
        var line = new InputLine(pane, keys);
        var menu = new MemoryMenu(new ConsoleWithInput(pane, keys), _store, new TranscriptRenderer(pane), new MenuPane(pane, keys), input: () => line);
        pane.Show();
        Push(Keys.Char('r'));
        Type("likes tea");
        Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.RememberButton, MenuLayout.Rows(_console.Output));
        Assert.Contains(ChatScreen.RememberedNotice("likes tea"), MenuLayout.Rows(_console.Output));
        Assert.Equal(["likes tea"], new MemoryStore(_dir).Snapshot());
        pane.Dispose();
    }

    // ── The filter, the tabs and the question (2026-12-19, the user's ask) ──

    private string Repo => Path.Combine(_dir, "Repo");

    /// <summary>One memory for everywhere, two for this folder and one for another, in that order.</summary>
    private void SeedScopes()
    {
        _store.Add("likes tea");
        _store.Add("tests run with build.ps1", folder: Repo);
        _store.Add("main is protected", folder: Repo);
        _store.Add("the other one", folder: Path.Combine(_dir, "Other"));
    }

    /// <summary>
    /// The title row (2026-12-20, the user's ask: as <c>/webui</c>'s, the buttons apart from the tabs), spelled out once: every other test builds it
    /// with <see cref="TabStrips.Row(string, IEnumerable{string}, IEnumerable{string})"/>.
    /// </summary>
    [Fact]
    public void TheTitleRow_SetsItsButtonsApartFromItsTabs()
    {
        Assert.Equal("💾 Memory │ All · Profile · This folder │ mode: read-write │ + remember ", TabbedTitle);
        Assert.Equal("💾 Memory │ mode: read-write ", SwitchTitle(MemoryAccess.ReadWrite));
    }

    private static string TabbedTitle => TabStrips.Row(MemoryMenu.Title, MemoryText.TabTitles, MemoryMenu.Buttons(MemoryAccess.ReadWrite, remember: true).Select(b => b.Title));

    [Fact]
    public void TheFilterReadsTheTextTheDateAndTheFolder_AndTheTabsTheScope()
    {
        var everywhere = new MemoryEntry { Text = "likes tea", SavedAt = new DateTimeOffset(2026, 9, 11, 18, 0, 0, TimeSpan.Zero) };
        var here = new MemoryEntry { Text = "x", Folder = Repo };
        var elsewhere = new MemoryEntry { Text = "y", Folder = Path.Combine(_dir, "Other") };

        Assert.All(new[] { "", "TEA", "2026-09" }, filter => Assert.True(MemoryMenu.Matches(filter, everywhere)));
        Assert.False(MemoryMenu.Matches("repo", everywhere));
        Assert.True(MemoryMenu.Matches("repo", here));
        Assert.Equal([true, true, true], new[] { everywhere, here, elsewhere }.Select(e => MemoryMenu.InTab(e, Repo, MemoryMenu.AllTab)));
        Assert.Equal([true, false, false], new[] { everywhere, here, elsewhere }.Select(e => MemoryMenu.InTab(e, Repo, MemoryMenu.ProfileTab)));
        Assert.Equal([false, true, false], new[] { everywhere, here, elsewhere }.Select(e => MemoryMenu.InTab(e, Repo, MemoryMenu.FolderTab)));
    }

    /// <summary>Every plain letter types, r and m too; Del acts on the memory the filter left, and the first Esc clears the filter, the second closes.</summary>
    [Fact]
    public async Task OnThePane_TypingFilters_AndDelTakesTheRowShown()
    {
        Seed("likes tea", "prefers PowerShell", "a remark on form");
        var (menu, pane) = InputMenu();
        Type("rm");                                       // no mode, no typing row: "form" alone
        Push(Keys.Delete, Keys.Down, Keys.Enter);         // Yes: nothing matches now
        Push(Keys.Enter);                                 // the no-match row: nothing
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MenuFilter.Caption("rm", 1, 3), MenuLayout.Rows(_console.Output));
        Assert.Contains(MemoryMenu.RemovePrompt("a remark on form"), MenuLayout.Rows(_console.Output));
        Assert.Contains(MenuFilter.NoMatchLine("rm"), MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(MemoryMenu.EditKeys, MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(MemoryMenu.ModeButton(MemoryAccess.ReadOnly), MenuLayout.Rows(_console.Output));
        Assert.Equal(["likes tea", "prefers PowerShell"], _store.Snapshot());
        pane.Dispose();
    }

    /// <summary>An edit under a filter is of the row shown; the text that no longer matches leaves the list, and the others stay as they were.</summary>
    [Fact]
    public async Task OnThePane_AnEditUnderAFilter_IsOfTheRowShown()
    {
        Seed("likes tea", "likes coffee", "coffee at nine");
        var (menu, pane) = InputMenu();
        Type("coffee");
        Push(Keys.Down, Keys.Enter, Keys.Enter, Keys.End);   // the second of the two: edit
        Type("!");
        Push(Keys.Enter, Keys.Delete, Keys.Enter);           // the cursor still on it: Del asks about the new text, No
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.RemovePrompt("coffee at nine!"), MenuLayout.Rows(_console.Output));
        Assert.Equal(["likes tea", "likes coffee", "coffee at nine!"], _store.Snapshot());
        pane.Dispose();
    }

    /// <summary>The tabs: all of them, the profile's, this folder's, ←/→ between; Del on a tab takes that tab's row, and the mode button keeps the tab.</summary>
    [Fact]
    public async Task OnThePane_TheTabsShowTheProfilesAndTheFolders()
    {
        SeedScopes();
        var (menu, pane) = InputMenu(folder: Repo);
        Push(Keys.Right, Keys.Delete, Keys.Enter);                  // Profile: "likes tea", No
        Push(Keys.Right, Keys.Down, Keys.Alt('m'));                 // This folder, its second row; the mode stepped
        Push(Keys.Delete, Keys.Down, Keys.Enter);                   // still there: "main is protected", Yes
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("\n" + Titled(TabbedTitle) + "\n", MenuLayout.Rows(_console.Output));
        Assert.Contains("\n" + MemoryMenu.Keys + "\n", MenuLayout.Rows(_console.Output));
        Assert.Contains(MemoryMenu.RemovePrompt("likes tea"), MenuLayout.Rows(_console.Output));
        Assert.Contains(MemoryMenu.ModeButton(MemoryAccess.ReadOnly), MenuLayout.Rows(_console.Output));
        Assert.Contains(MemoryMenu.RemovedNotice("main is protected"), MenuLayout.Rows(_console.Output));
        Assert.Equal(["likes tea", "tests run with build.ps1", "the other one"], _store.EntriesSnapshot().Select(e => e.Text));
        pane.Dispose();
    }

    /// <summary>A tab with nothing on it says so on a row nothing is done to, and a typed filter holds across the tabs.</summary>
    [Fact]
    public async Task OnThePane_AnEmptyTabSaysSo_AndTheFilterHoldsAcrossTheTabs()
    {
        Seed("likes tea", "likes coffee");
        var (menu, pane) = InputMenu(folder: Repo);
        Type("tea");
        Push(Keys.Right, Keys.Right, Keys.Enter, Keys.Delete);   // Profile, This folder: nothing to choose or forget
        Push(Keys.Escape, Keys.Escape);                          // the filter, still typed there, then the pane

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("▸ " + MemoryText.NoneForFolder + "\n", MenuLayout.Rows(_console.Output));
        Assert.Contains(MenuFilter.Caption("tea", 1, 2), MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(MemoryMenu.ActionTitle("likes tea"), MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(MemoryMenu.RemovePrompt("likes tea"), MenuLayout.Rows(_console.Output));
        Assert.Equal(2, _store.Count);
        pane.Dispose();
    }

    /// <summary>A memory widened off This folder's tab leaves it, and the cursor goes to the next row there.</summary>
    [Fact]
    public async Task OnThePane_AMemoryWidened_LeavesTheFoldersTab()
    {
        SeedScopes();
        var (menu, pane) = InputMenu(folder: Repo);
        Push(Keys.Right, Keys.Right, Keys.Enter);                        // "tests run with build.ps1"
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);               // edit, disable, forget, (the rule,) everywhere
        Push(Keys.Delete, Keys.Enter, Keys.Escape);                      // the next one there, No

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryText.MovedEverywhere("tests run with build.ps1"), MenuLayout.Rows(_console.Output));
        Assert.Contains(MemoryMenu.RemovePrompt("main is protected"), MenuLayout.Rows(_console.Output));
        Assert.Null(_store.EntriesSnapshot()[1].Folder);
        pane.Dispose();
    }

    /// <summary>+ remember asks where once the text is typed: the cursor on the profile, on the folder from its own tab; the text and the folder's path under the rows.</summary>
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(0, true, true)]     // ↓ to the folder
    [InlineData(1, false, false)]
    [InlineData(2, false, true)]    // This folder's tab
    [InlineData(2, true, false)]    // ↓ wraps to the profile
    public async Task OnThePane_RememberAsksWhere(int tab, bool other, bool scoped)
    {
        SeedScopes();
        var (menu, pane) = InputMenu(folder: Repo);
        Push([.. Enumerable.Repeat(Keys.Right, tab), Keys.Alt('r')]);
        Type("uses Obsidian");
        Push(Keys.Enter);
        if (other)
        {
            Push(Keys.Down);
        }

        Push(Keys.Enter, Keys.Delete, Keys.Enter, Keys.Escape);   // the cursor on the new one, whatever tab it landed on: Del asks about it, No

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryText.WhereTitle, MenuLayout.Rows(_console.Output));
        Assert.Contains(MenuLayout.Footer(new MenuFooter("uses Obsidian", MemoryText.ThisFolder(Repo)), 100), MenuLayout.Rows(_console.Output));
        Assert.Contains("\n" + MemoryMenu.ActionKeys + "\n", MenuLayout.Rows(_console.Output));
        Assert.Contains(scoped ? MemoryText.RememberedHereNotice("uses Obsidian") : ChatScreen.RememberedNotice("uses Obsidian"), MenuLayout.Rows(_console.Output));
        Assert.Contains(MemoryMenu.RemovePrompt("uses Obsidian"), MenuLayout.Rows(_console.Output));
        Assert.Equal(scoped ? Repo : null, _store.EntriesSnapshot()[^1].Folder);
        pane.Dispose();
    }

    /// <summary>Esc on the question goes back to the typed text; Esc there saves nothing.</summary>
    [Fact]
    public async Task OnThePane_EscOnTheQuestion_GoesBackToTheText()
    {
        SeedScopes();
        var (menu, pane) = InputMenu(folder: Repo);
        Push(Keys.Alt('r'));
        Type("likes cake");
        Push(Keys.Enter, Keys.Escape, Keys.End);   // the question, back
        Type("s");
        Push(Keys.Enter, Keys.Enter);              // the profile
        Push(Keys.Alt('r'));
        Type("never saved");
        Push(Keys.Enter, Keys.Escape, Keys.Escape, Keys.Escape);   // the question, the text, the list

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("likes cakes", _store.EntriesSnapshot()[^1].Text);
        Assert.Equal(5, _store.Count);
        pane.Dispose();
    }

    /// <summary>A command chord on the question closes the whole pane: the typed text isn't asked for again, and nothing is saved.</summary>
    [Fact]
    public async Task OnThePane_AChordOnTheQuestion_ClosesThePane()
    {
        SeedScopes();
        var (menu, pane) = InputMenu(folder: Repo);
        Push(Keys.Alt('r'));
        Type("never saved");
        Push(Keys.Enter, Keys.Ctrl(ConsoleKey.E));   // /explore

        await menu.ShowAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Contains(MemoryText.WhereTitle, MenuLayout.Rows(_console.Output));
        Assert.False(pane.OverlayOpen);
        Assert.Equal(4, _store.Count);
        pane.Dispose();
    }

    /// <summary>A save a filter would hide clears the filter, so the new memory is there with the cursor on it.</summary>
    [Fact]
    public async Task OnThePane_ASaveUnderAFilter_IsShown()
    {
        SeedScopes();
        var (menu, pane) = InputMenu(folder: Repo);
        Type("protected");
        Push(Keys.Alt('r'));
        Type("uses Obsidian");
        Push(Keys.Enter, Keys.Enter, Keys.Delete, Keys.Enter);   // the profile; Del asks about the new one, No
        Push(Keys.Escape);                                       // one Esc closes: no filter is left

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryMenu.RemovePrompt("uses Obsidian"), MenuLayout.Rows(_console.Output));
        Assert.Equal("uses Obsidian", _store.EntriesSnapshot()[^1].Text);
        pane.Dispose();
    }

    /// <summary>Another folder's memory saved for the profile widens and is shown, from the folder's tab too.</summary>
    [Fact]
    public async Task OnThePane_ASaveThatWidens_IsShownOnAll()
    {
        SeedScopes();
        var (menu, pane) = InputMenu(folder: Repo);
        Push(Keys.Right, Keys.Right, Keys.Alt('r'));
        Type("the other one");
        Push(Keys.Enter, Keys.Up, Keys.Enter, Keys.Delete, Keys.Enter, Keys.Escape);   // the profile; Del asks about it, No

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MemoryText.WidenedNotice("the other one", Path.Combine(_dir, "Other")), MenuLayout.Rows(_console.Output));
        Assert.Contains(MemoryMenu.RemovePrompt("the other one"), MenuLayout.Rows(_console.Output));
        Assert.Null(_store.EntriesSnapshot()[^1].Folder);
        Assert.Equal(4, _store.Count);
        pane.Dispose();
    }

    /// <summary>With a folder known, an empty store still shows the one dim row: no tabs, and the bare letters press the buttons; the tabs come with the first memory.</summary>
    [Fact]
    public async Task OnThePane_AnEmptyStore_HasNoTabs_UntilTheFirstMemory()
    {
        var (menu, pane) = InputMenu(folder: Repo);
        Push(Keys.Char('r'));
        Type("likes tea");
        Push(Keys.Enter, Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        string empty = "\n" + Titled(TabStrips.Row(MemoryMenu.Title, MemoryMenu.Buttons(MemoryAccess.ReadWrite, remember: true))) + "\n";
        Assert.Contains(empty, MenuLayout.Rows(_console.Output));
        Assert.Contains("\n" + MemoryMenu.EmptyPaneKeys + "\n", MenuLayout.Rows(_console.Output));
        Assert.True(MenuLayout.Rows(_console.Output).IndexOf(empty, StringComparison.Ordinal) < MenuLayout.Rows(_console.Output).IndexOf(TabbedTitle, StringComparison.Ordinal), MenuLayout.Rows(_console.Output));
        Assert.Equal(["likes tea"], _store.Snapshot());
        pane.Dispose();
    }
}

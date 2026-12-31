using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The <c>/cwd browse</c> picker (2026-09-21) on a 40×12 console: the strip and the path row at
/// buffer rows 100 and 101, the tree from 102, six rows in view. The disks are a fake's.
/// </summary>
public class FolderPaneTests : IDisposable
{
    private static readonly string C = FakeFolders.RootPath;
    private static readonly string D = FakeFolders.SecondRootPath;

    private readonly TestConsole _console = new TestConsole().Interactive();
    private readonly ManualTimeProvider _time = new();

    public FolderPaneTests()
    {
        _console.Profile.Width = 40;
        _console.Profile.Height = 12;
    }

    public void Dispose() => _console.Dispose();

    private static string P(params string[] parts) => Path.Combine(parts);

    private static bool Windows => OperatingSystem.IsWindows();

    /// <summary>C:\ with Users (alice, bob) and Windows (System32), D:\ with Repo.</summary>
    private static FakeFolders Disks() => new FakeFolders()
        .Root(C).Root(D)
        .Add(C, "Users", "Windows")
        .Add(P(C, "Users"), "alice", "bob")
        .Add(P(C, "Windows"), "System32")
        .Add(D, "Repo");

    private (FolderPane Pane, ScreenPane Screen, ScriptedInput Input) Picker()
    {
        var screen = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        screen.Show();
        var input = new ScriptedInput();
        var keys = new KeySource(input, TimeSpan.FromMilliseconds(1));
        return (new FolderPane(screen, keys), screen, input);
    }

    private static string Rule(int width) => new(ScreenPane.RuleGlyph, width);

    private static string Titled(string row, int width = 40) => row + new string(' ', width - 2 - TextCells.Width(row)) + ScreenPane.CloseGlyph;

    /// <summary>The strip as drawn: the label, then the button as a dim tab with a space either side.</summary>
    private static string Strip => Titled(FolderText.Title + " │ " + FolderText.CollapseAllButton + " ");

    /// <summary>A tree row: the pointer or its blank, the depth's indent, the glyph, the name.</summary>
    private static string Row(bool active, int depth, string glyph, string name) => (active ? MenuPane.Pointer : MenuPane.NoPointer) + new string(' ', depth * 2) + glyph + " " + name;

    private static string Closed(bool active, int depth, string name) => Row(active, depth, FolderText.CollapsedGlyph, name);

    private static string Open(bool active, int depth, string name) => Row(active, depth, FolderText.ExpandedGlyph, name);

    private static string Leaf(bool active, int depth, string name) => Row(active, depth, FolderText.LeafGlyph, name);

    /// <summary>The second root's row, or nothing off Windows (one root there).</summary>
    private static string SecondRoot(bool active = false) => Windows ? Closed(active, 0, D) + "\n" : "";

    /// <summary>
    /// The blank rows under <see cref="Disks"/> closed, where the pane holds the height of the tree opened to bob: four on Windows,
    /// five off it (2026-10-17, the Mac pass), where the one root holds Repo too, so the closed tree lost its second root's row.
    /// </summary>
    private static string HeldBlanks => Windows ? "\n\n\n\n" : "\n\n\n\n\n";

    private string Output => MenuLayout.Rows(_console.Output);

    [Fact]
    public async Task Opens_OnTheRow_SpaceOpensANode_DownAndEnterChooseAChild()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        input.Push(Keys.Char(' '), Keys.Down, Keys.Enter);

        string? picked = await picker.PickAsync(new FolderTree(Disks()), 0, CancellationToken.None);

        Assert.Equal(P(C, "Users"), picked);
        // The first draw: the strip, the highlighted node's path, the roots with the cursor on the first, the hint row.
        Assert.Contains(Rule(40) + "\n" + Strip + "\n" + C + "\n" + Closed(true, 0, C) + "\n" + SecondRoot() + Rule(40) + "\nEnter = choose", Output);
        // Space: C:\ open, its two folders under it; Down: the cursor and the path row on Users.
        Assert.Contains("\n" + C + "\n" + Open(true, 0, C) + "\n" + Closed(false, 1, "Users") + "\n" + Closed(false, 1, "Windows") + "\n" + SecondRoot(), Output);
        Assert.Contains("\n" + P(C, "Users") + "\n" + Open(false, 0, C) + "\n" + Closed(true, 1, "Users") + "\n", Output);
        Assert.False(screen.OverlayOpen);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
    }

    /// <summary>A command chord (2026-10-01, the user's ask): nothing chosen, the chord kept for the screen; one done in place (<c>/explore</c>; <c>/perfbar</c> until 2026-10-18) leaves the tree reading.</summary>
    [Fact]
    public async Task AChord_ChoosesNothing_AndKeepsItsCommand_UnlessDoneInPlace()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        screen.ChordInPlace = line => line == "/explore";
        input.Push(Keys.CtrlE, Keys.Char(' '), Keys.Down, Keys.Enter);
        Assert.Equal(P(C, "Users"), await picker.PickAsync(new FolderTree(Disks()), 0, CancellationToken.None));
        Assert.Null(screen.TakeDismissChord());

        input.Push(Keys.CtrlAltC, Keys.Enter);
        Assert.Null(await picker.PickAsync(new FolderTree(Disks()), 0, CancellationToken.None));
        Assert.Equal("/clear", screen.TakeDismissChord());
        Assert.Null(screen.TakeDismissHit());
        Assert.False(screen.OverlayOpen);
    }

    [Fact]
    public async Task RightOpensThenStepsIn_LeftClosesThenStepsOut_EscChoosesNothing()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        input.Push(Keys.Key(ConsoleKey.RightArrow));     // C:\ open
        input.Push(Keys.Key(ConsoleKey.RightArrow));     // onto Users
        input.Push(Keys.Key(ConsoleKey.RightArrow));     // Users open
        input.Push(Keys.Key(ConsoleKey.RightArrow));     // onto alice
        input.Push(Keys.Key(ConsoleKey.LeftArrow));      // alice is closed: onto Users
        input.Push(Keys.Key(ConsoleKey.LeftArrow));      // Users closed
        input.Push(Keys.Key(ConsoleKey.LeftArrow));      // onto C:\
        input.Push(Keys.Key(ConsoleKey.LeftArrow));      // C:\ closed
        input.Push(Keys.Key(ConsoleKey.LeftArrow));      // a root: nothing
        input.Push(Keys.Escape);

        Assert.Null(await picker.PickAsync(new FolderTree(Disks()), 0, CancellationToken.None));

        Assert.Contains("\n" + P(C, "Users", "alice") + "\n" + Open(false, 0, C) + "\n" + Open(false, 1, "Users") + "\n" + Closed(true, 2, "alice") + "\n" + Closed(false, 2, "bob") + "\n" + Closed(false, 1, "Windows") + "\n", Output);
        Assert.Contains("\n" + P(C, "Users") + "\n" + Open(false, 0, C) + "\n" + Closed(true, 1, "Users") + "\n" + Closed(false, 1, "Windows") + "\n", Output);
        // The last draw: the roots again, the hint's pieces that fit, Esc kept; then the pane closed.
        Assert.Contains(Rule(40) + "\n" + Strip + "\n" + C + "\n" + Closed(true, 0, C) + "\n" + SecondRoot() + Rule(40) + "\n" + MenuFilter.Fitted(FolderText.Hint, 39) + "\n", Output);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
        Assert.False(screen.OverlayOpen);
    }

    [Fact]
    public async Task Minus_CollapsesAll_TheCursorOnTheRootItWasUnder_AndALetterJumps()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(Disks());
        int bob = tree.ExpandTo(P(C, "Users", "bob"));
        input.Push(Keys.Char('w'));                      // Windows
        input.Push(Keys.Char('-'));                      // everything closed, the cursor on C:\
        input.Push(Keys.Enter);

        Assert.Equal(C, await picker.PickAsync(tree, bob, CancellationToken.None));

        Assert.Contains("\n" + P(C, "Users", "bob") + "\n" + Open(false, 0, C) + "\n" + Open(false, 1, "Users") + "\n" + Closed(false, 2, "alice") + "\n" + Closed(true, 2, "bob") + "\n" + Closed(false, 1, "Windows") + "\n", Output);
        Assert.Contains("\n" + P(C, "Windows") + "\n" + Open(false, 0, C) + "\n", Output);
        // The tree closed is four rows shorter than the one it was opened on: the pane holds its height (2026-10-14), the
        // blank rows under the roots, so the title stays on its row.
        Assert.Contains("\n" + C + "\n" + Closed(true, 0, C) + "\n" + SecondRoot() + HeldBlanks + Rule(40), Output);
    }

    [Fact]
    public async Task ADeniedFolder_StaysClosed_WithTheNoticeOnTheRule_ForOneDraw()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(Disks().Deny(P(C, "Windows")));
        tree.Expand(0);
        input.Push(Keys.Char(' '));                      // refused
        input.Push(Keys.Up);                             // the path row again
        input.Push(Keys.Escape);

        Assert.Null(await picker.PickAsync(tree, 2, CancellationToken.None));

        PaneMessage.AssertOnRule(Output, "✗ " + FolderText.DeniedNotice(P(C, "Windows")), "\n" + P(C, "Windows") + "\n" + Open(false, 0, C) + "\n" + Closed(false, 1, "Users") + "\n" + Leaf(true, 1, "Windows") + "\n");   // the path row stays under it (2026-12-30; it took that row until then)
        Assert.Contains("\n" + P(C, "Users") + "\n" + Open(false, 0, C) + "\n" + Closed(true, 1, "Users") + "\n" + Leaf(false, 1, "Windows") + "\n", Output);
        Assert.DoesNotContain("✗", PaneMessage.LastRule(Output));
    }

    [WindowsFact]
    public async Task ATreeTallerThanTheWindow_ScrollsWithTheCursor_UnderTheMoreRow()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(Disks());
        tree.ExpandTo(P(C, "Users", "bob"));
        tree.Expand(4);                                  // Windows: seven rows on Windows (C:\, Users, alice, bob, Windows, System32, D:\), six off it
        if (!Windows)
        {
            tree.Expand(tree.Visible.Count - 1);         // nothing more to add off Windows: the six rows fit
        }

        input.Push(Keys.End, Keys.Enter);

        string? picked = await picker.PickAsync(tree, 0, CancellationToken.None);

        if (Windows)
        {
            Assert.Equal(D, picked);
            // Six slots: five rows and the more row (the menu's viewport); End brings the last row in with the first two cut. System32 was never read: not a leaf yet.
            Assert.Contains("\n" + C + "\n" + Open(true, 0, C) + "\n" + Open(false, 1, "Users") + "\n" + Closed(false, 2, "alice") + "\n" + Closed(false, 2, "bob") + "\n" + Open(false, 1, "Windows") + "\n" + MenuPane.NoPointer + MenuPane.MoreHint(0, 5, 7) + "\n" + Rule(40), Output);
            Assert.Contains("\n" + D + "\n" + Closed(false, 2, "alice") + "\n" + Closed(false, 2, "bob") + "\n" + Open(false, 1, "Windows") + "\n" + Closed(false, 2, "System32") + "\n" + Closed(true, 0, D) + "\n" + MenuPane.NoPointer + MenuPane.MoreHint(2, 5, 7) + "\n" + Rule(40), Output);
        }
        else
        {
            Assert.Equal(P(C, "Windows", "System32"), picked);
        }
    }

    /// <summary>The Unix twin of <see cref="ATreeTallerThanTheWindow_ScrollsWithTheCursor_UnderTheMoreRow"/> (2026-10-06, the macOS build): one root off Windows.</summary>
    [UnixFact]
    public async Task ATreeTallerThanTheWindow_ScrollsWithTheCursor_UnderTheMoreRow_Unix()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(Disks());
        tree.ExpandTo(P(C, "Users", "bob"));
        tree.Expand(4);                                  // Windows, under the one root: /, Users, alice, bob, Windows, System32, Repo
        input.Push(Keys.End, Keys.Enter);

        string? picked = await picker.PickAsync(tree, 0, CancellationToken.None);

        // The fakes' second drive is the same / off Windows, so its Repo is the root's last folder: End lands on it, past the more row.
        Assert.Equal(P(C, "Repo"), picked);
        Assert.Contains(MenuPane.MoreHint(2, 5, 7), Output);
    }

    /// <summary>A shortcut root (later on 2026-09-21) draws as the house and its label above the drives, opens like a drive, and Enter on it answers its folder.</summary>
    [Fact]
    public async Task AShortcut_HeadsTheTree_WithTheHouse_AndOpensLikeADrive()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        string files = P(C, "Users", "alice", "files");
        var tree = new FolderTree(Disks().Add(P(C, "Users", "alice"), "files").Add(files, "docs"), [new FolderShortcut(FolderText.ProfileLabel, files, FolderText.ShortcutGlyph)]);
        input.Push(Keys.Char(' '), Keys.Enter);            // the shortcut open, then chosen

        Assert.Equal(files, await picker.PickAsync(tree, 0, CancellationToken.None));

        string profile = FolderText.ShortcutGlyph + " " + FolderText.ProfileLabel;
        Assert.Contains("\n" + files + "\n" + Closed(true, 0, profile) + "\n" + Closed(false, 0, C) + "\n" + SecondRoot() + Rule(40), Output);
        Assert.Contains("\n" + files + "\n" + Open(true, 0, profile) + "\n" + Closed(false, 1, "docs") + "\n" + Closed(false, 0, C) + "\n" + SecondRoot() + Rule(40), Output);
    }

    // ── The mouse ───────────────────────────────────────────────────────────

    /// <summary>
    /// A click on the glyph's side toggles the node; one on the name moves the cursor, and a second there within the interval is Enter: the
    /// picker chooses it (2026-10-14, the user's ask; it opened or closed the node, Explorer's double-click, from later on 2026-09-21).
    /// </summary>
    [Fact]
    public async Task AClickOnTheGlyph_TogglesTheNode_OneOnTheName_MovesTheCursor_ASecondChooses()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        input.PushClick(2, 102);                         // C:\'s glyph: open
        input.PushClick(12, 103);                        // Users' name: the cursor
        input.PushClick(4, 103);                         // Users' glyph: open, the cursor stays
        input.PushClick(14, 104);                        // alice's name: the cursor
        input.PushClick(15, 104);                        // again: the pair chooses alice

        Assert.Equal(P(C, "Users", "alice"), await picker.PickAsync(new FolderTree(Disks()), 0, CancellationToken.None));

        Assert.Contains("\n" + C + "\n" + Open(true, 0, C) + "\n" + Closed(false, 1, "Users") + "\n", Output);
        Assert.Contains("\n" + P(C, "Users") + "\n" + Open(false, 0, C) + "\n" + Closed(true, 1, "Users") + "\n", Output);
        Assert.Contains("\n" + P(C, "Users") + "\n" + Open(false, 0, C) + "\n" + Open(true, 1, "Users") + "\n" + Closed(false, 2, "alice") + "\n", Output);
        Assert.Contains("\n" + P(C, "Users", "alice") + "\n" + Open(false, 0, C) + "\n" + Open(false, 1, "Users") + "\n" + Closed(true, 2, "alice") + "\n", Output);
        Assert.EndsWith(Rule(40) + "\n› \n" + Rule(40) + "\nidle", Output);
        Assert.False(screen.OverlayOpen);
    }

    /// <summary><c>/tree</c>'s pane (2026-10-14 as <c>/browse</c>, the user's ask): a double-click on a file's name opens it, as Enter does, the pane left open; one on a folder's opens it.</summary>
    [Fact]
    public async Task Browse_ADoubleClickOnAFile_OpensIt_OnAFolder_OpensTheFolder()
    {
        var (browser, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(Disks().AddFiles(C, "notes.txt"), withFiles: true);
        int users = tree.ExpandTo(P(C, "Users"));      // C:\ at 102, Users 103, Windows 104, notes.txt 105
        int notes = Windows ? 105 : 106;                 // off Windows the one root holds Repo too, before the file (2026-10-17, the Mac pass)
        var opened = new List<string>();
        input.PushClick(14, notes);                      // notes.txt's name: the cursor
        input.PushClick(14, notes);                      // the pair: opened
        input.PushClick(14, 103);                        // Users' name: the cursor
        input.PushClick(14, 103);                        // the pair: Users open
        input.Push(Keys.Escape);

        await browser.BrowseAsync(tree, users, Browse((path, _) => { opened.Add(path); return Task.FromResult(("opened " + Path.GetFileName(path), false)); }), CancellationToken.None);

        Assert.Equal([P(C, "notes.txt")], opened);
        Assert.Contains("opened notes.txt", Output);
        Assert.Contains(Open(true, 1, "Users") + "\n" + Closed(false, 2, "alice") + "\n", Output);
    }

    /// <summary>The more row pages (2026-10-14, the user's ask): the ▼'s side a page down, the cursor five rows on.</summary>
    [Fact]
    public async Task AClickOnTheMoreRow_PagesDown()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(new FakeFolders().Root(C).Add(C, [.. Enumerable.Range(0, 10).Select(i => "f" + i)]));
        int first = tree.ExpandTo(P(C, "f0"));          // the cursor on f0 (row 1); five rows in view from 102, the more row at 107
        input.PushClick(6, 107);                         // the count, the ▼'s side: a page down, f5
        input.Push(Keys.Enter);

        Assert.Equal(P(C, "f5"), await picker.PickAsync(tree, first, CancellationToken.None));
    }

    [Fact]
    public async Task AClickOnTheButton_CollapsesAll_TheGapsAndARightClickAreNothing_TheWheelMoves()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(Disks());
        int bob = tree.ExpandTo(P(C, "Users", "bob"));
        input.PushClick(1, 100);                         // the label: nothing
        input.PushClick(11, 100);                        // the gap before the button: nothing (the label 📂 Folders since 2026-09-29)
        input.PushClick(10, 101);                        // the path row: nothing
        input.PushClick(14, 104, MouseButton.Right);     // a right click: nothing
        input.PushClick(12, 100);                        // the button: everything closed, the cursor on C:\
        input.PushWheel(-1, 5, 102);                     // a notch toward the user: down a row
        input.Push(Keys.Enter);

        string? picked = await picker.PickAsync(tree, bob, CancellationToken.None);

        Assert.Equal(Windows ? D : C, picked);
        // The tree closed is four rows shorter than the one it was opened on: the pane holds its height (2026-10-14), the
        // blank rows under the roots, so the title stays on its row.
        Assert.Contains("\n" + C + "\n" + Closed(true, 0, C) + "\n" + SecondRoot() + HeldBlanks + Rule(40), Output);
        Assert.True(FolderPane.ButtonAt(12));
        Assert.True(FolderPane.ButtonAt(27));
        Assert.False(FolderPane.ButtonAt(11));
        Assert.False(FolderPane.ButtonAt(28));
    }

    [Fact]
    public async Task TheCloseGlyph_AndTwoClicksOffThePane_ChooseNothing()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        input.PushClick(38, 100);                        // the ×

        Assert.Null(await picker.PickAsync(new FolderTree(Disks()), 0, CancellationToken.None));
        Assert.False(screen.OverlayOpen);

        screen.Show();
        input.PushClick(5, 50);                          // the transcript: a first
        input.Push(Keys.Down);                           // a key ends the pair
        input.PushClick(5, 50);                          // a first again
        input.PushClick(20, 106);                        // the hint row: the pair
        input.Push(Keys.Enter);                          // never read

        Assert.Null(await picker.PickAsync(new FolderTree(Disks()), 0, CancellationToken.None));
        Assert.False(screen.OverlayOpen);
        Assert.True(input.IsAvailable);
    }

    [Fact]
    public async Task TheToken_AndADryRead_ChooseNothing_AndThePaneNeedsTheScreen()
    {
        var (picker, screen, input) = Picker();
        using var _ = screen;
        using var cts = new CancellationTokenSource();
        input.OnWait = cts.Cancel;

        Assert.Null(await picker.PickAsync(new FolderTree(Disks()), 0, cts.Token));
        Assert.False(screen.OverlayOpen);

        using var plain = new ScreenPane(_console, null, _time);
        var none = new FolderPane(plain, new KeySource(new ScriptedInput(), TimeSpan.FromMilliseconds(1)));
        Assert.False(none.Enabled);
        await Assert.ThrowsAsync<InvalidOperationException>(() => none.PickAsync(new FolderTree(Disks()), 0, CancellationToken.None));
        Assert.Equal(TabStrips.Row(FolderText.Title, FolderText.CollapseAllButton), Markup.Remove(FolderPane.StripMarkup()));
        Assert.Equal("X │ a │ b ", Markup.Remove(FolderPane.StripMarkup("X", ["a", "b"])));   // a bar before each (2026-12-20)
    }

    // ── 🌳 Tree and 💎 Vault (2026-12-05) ──

    private static FolderBrowse Browse(Func<string, CancellationToken, Task<(string Line, bool Error)>>? open = null, bool mention = true) =>
        new(FolderText.TreeTitle, FolderText.TreeHint, open ?? ((_, _) => Task.FromResult(("", false)))) { Mention = mention };

    private static ConsoleKeyInfo AltM => new('m', ConsoleKey.M, false, true, false);

    private static ConsoleKeyInfo Del => new('\0', ConsoleKey.Delete, false, false, false);

    private static ConsoleKeyInfo Plus => new('+', ConsoleKey.OemPlus, true, false, false);

    /// <summary>The first column of the strip that is button <paramref name="index"/> under <paramref name="browse"/>'s title.</summary>
    private static int ButtonColumn(FolderBrowse browse, int index) =>
        Enumerable.Range(0, 80).First(x => FolderPane.ButtonAt(browse.Title, browse.Buttons, x) == index);

    /// <summary>🌳's strip: the title and its three buttons; 💎's (no mention) two. Each button's column answers its index.</summary>
    [Fact]
    public void TheTreeStrip_HoldsThreeButtons_TheVaultsTwo()
    {
        var tree = Browse();
        var vault = Browse(mention: false) with { };
        Assert.Equal([FolderText.CollapseAllButton, FolderText.ExpandAllButton, FolderText.MentionButton], tree.Buttons);
        Assert.Equal([FolderText.CollapseAllButton, FolderText.ExpandAllButton], vault.Buttons);
        Assert.Equal(TabStrips.Row(FolderText.TreeTitle, FolderText.CollapseAllButton, FolderText.ExpandAllButton, FolderText.MentionButton),
            Markup.Remove(FolderPane.StripMarkup(tree.Title, tree.Buttons)));
        Assert.True(ButtonColumn(tree, 0) < ButtonColumn(tree, 1));
        Assert.True(ButtonColumn(tree, 1) < ButtonColumn(tree, 2));
        Assert.Null(FolderPane.ButtonAt(tree.Title, tree.Buttons, 0));
        Assert.Equal(2, TextCells.Width(FolderText.TreeGlyph));
    }

    /// <summary><c>+</c> expands every folder; Alt+M closes the pane with the row: a folder's path ends in a separator, a file's doesn't.</summary>
    [Fact]
    public async Task Plus_ExpandsAll_AltM_MentionsTheRow()
    {
        var (browser, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(Disks().AddFiles(P(C, "Users", "bob"), "notes.txt"), withFiles: true);
        input.Push(Plus, AltM, Keys.Escape);

        // Alt+M on a root row (2026-12-06, review #50): no mention; the pane stays with the note drawn, until Esc.
        string? folder = await browser.BrowseAsync(tree, 0, Browse(), CancellationToken.None);

        Assert.Null(folder);
        Assert.Contains(FolderText.RootNoMention[..20], _console.Output);   // the note, cut to the 40-cell pane
        Assert.Contains("notes.txt", tree.Visible.Select(n => n.Name));

        int notes = tree.Visible.ToList().FindIndex(n => n.Name == "notes.txt");
        input.Push(AltM);
        Assert.Equal(P(C, "Users", "bob", "notes.txt"), await browser.BrowseAsync(tree, notes, Browse(), CancellationToken.None));
    }

    /// <summary>💎 (no mention): Alt+M does nothing and the pane stays until Esc; ⊞'s button expands all.</summary>
    [Fact]
    public async Task WithoutMention_AltMIsNothing_TheExpandButtonExpands()
    {
        var (browser, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(Disks(), withFiles: true);
        var vault = Browse(mention: false);
        input.Push(AltM);
        input.PushClick(ButtonColumn(vault, 1), 100);
        input.Push(Keys.Escape);

        Assert.Null(await browser.BrowseAsync(tree, 0, vault, CancellationToken.None));
        Assert.Contains("System32", tree.Visible.Select(n => n.Name));
    }

    /// <summary>
    /// Del hands the row to the callback: a removal takes it out of the tree, the cursor in range and the line on the path row; a refusal
    /// shows on the path row and the row stays. The picker has no Del.
    /// </summary>
    [Fact]
    public async Task Del_AsksTheCallback_ARemovalTakesTheRowOut_ARefusalShows()
    {
        var (browser, screen, input) = Picker();
        using var _ = screen;
        var tree = new FolderTree(new FakeFolders().Root(C).AddFiles(C, "a.txt", "b.txt"), withFiles: true);
        tree.Expand(0);
        var asked = new List<string>();
        var browse = Browse() with
        {
            Delete = (path, _) =>
            {
                asked.Add(path);
                return Task.FromResult(Path.GetFileName(path) == "a.txt" ? ("gone a.txt", false, true) : ("Error: kept", true, false));
            },
        };
        input.Push(Keys.Down, Del, Del, Keys.Escape);   // a.txt deleted, the cursor onto b.txt, which is refused

        await browser.BrowseAsync(tree, 0, browse, CancellationToken.None);

        Assert.Equal([P(C, "a.txt"), P(C, "b.txt")], asked);
        Assert.Equal([C, "b.txt"], tree.Visible.Select(n => n.Name));
        Assert.Contains("gone a.txt", Output);
        Assert.Contains("Error: kept", Output);

        // The picker: Del is nothing, the pick goes on.
        var folders = new FolderTree(Disks());
        input.Push(Del, Keys.Enter);
        Assert.Equal(C, await browser.PickAsync(folders, 0, CancellationToken.None));
    }

    /// <summary>Sizes (2026-12-05): a file row ends in its size, dim and right-aligned, while on; a folder row never; off, none.</summary>
    [Fact]
    public async Task Sizes_EndAFileRow_WhileOn()
    {
        var (browser, screen, input) = Picker();
        using var _ = screen;
        var folders = new FakeFolders().Root(C).Add(C, "docs").AddFiles(C, "a.txt").Size(P(C, "a.txt"), 4200);
        var tree = new FolderTree(folders, withFiles: true);
        tree.Expand(0);
        input.Push(Keys.Escape);
        await browser.BrowseAsync(tree, 0, Browse() with { ShowSizes = true }, CancellationToken.None);

        string size = NeonSidekick.Files.FileText.Size(4200);
        Assert.Contains(" docs\n", Output);   // a folder: no size
        Assert.Matches(@"◦ a\.txt +" + System.Text.RegularExpressions.Regex.Escape(size) + "\n", Output);

        var off = new TestConsole().Interactive();
        Assert.Equal(FolderText.RowMarkup(tree.Visible[2]), FolderText.RowMarkup(tree.Visible[2], showSizes: false, 37));
        Assert.Equal(FolderText.RowMarkup(tree.Visible[1]), FolderText.RowMarkup(tree.Visible[1], showSizes: true, 37));
        off.Dispose();
    }

    /// <summary>A narrow row cuts the name, never the size.</summary>
    [Fact]
    public void ASizedRow_CutsTheNameFirst()
    {
        var folders = new FakeFolders().Root(C).AddFiles(C, "a-very-long-file-name-indeed.txt").Size(P(C, "a-very-long-file-name-indeed.txt"), 1_100);
        var tree = new FolderTree(folders, withFiles: true);
        tree.Expand(0);

        string row = Markup.Remove(FolderText.RowMarkup(tree.Visible[1], showSizes: true, 24));

        Assert.EndsWith(NeonSidekick.Files.FileText.Size(1_100), row);
        Assert.Contains("…", row);
        Assert.Equal(24, TextCells.Width(row));
    }
}

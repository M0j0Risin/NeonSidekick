using NeonSidekick.App;
using NeonSidekick.Computers;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The Favorites pane on its own (2026-12-19, the user's ask): four buttons on a row under the tabs, the rest on the more page, names alone with one
/// big preview beside them, and a question before a set is copied.
/// </summary>
public sealed class FavoritesMenuTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-favmenu-" + Guid.NewGuid().ToString("N"));
    private readonly IDisposable _cache = ConfigCache.Scope();
    private readonly TestConsole _console = new TestConsole().Interactive();
    private readonly ManualTimeProvider _time = new();
    private readonly ScriptedInput _input = new();
    private readonly PictureFavorites _store;
    private ScreenPane? _pane;
    private string _folder;

    public FavoritesMenuTests()
    {
        _console.Profile.Width = 120;
        _console.Profile.Height = 45;
        _folder = Path.Combine(_dir, "work");
        Directory.CreateDirectory(Path.Combine(_dir, "pictures"));
        _store = new PictureFavorites(Path.Combine(_dir, "profile"));
    }

    public void Dispose()
    {
        PictureFavorites.WaitForFills(TimeSpan.FromSeconds(20));
        _pane?.Dispose();
        _console.Dispose();
        _cache.Dispose();
        Junction.DeleteTree(_dir);
    }

    private string Output => MenuLayout.Rows(_console.Output);

    // Each picture is one gray throughout, so its preview is a block of that color.
    private string Picture(string name, byte gray, params string[] categories)
    {
        string path = Path.Combine(_dir, "pictures", name);
        var pixels = new byte[64 * 64 * 4];
        Array.Fill(pixels, gray);
        File.WriteAllBytes(path, Camera.CameraJpeg.Encode(64, 64, pixels));
        Assert.Equal(FavoriteOutcome.Done, _store.Add(path, null, out _));
        foreach (string category in categories)
        {
            if (_store.Snapshot().Category(category) is null)
            {
                Assert.Equal(FavoriteOutcome.Done, _store.AddCategory(category));
            }

            Assert.Equal(FavoriteOutcome.Done, _store.SetCategory(path, category, on: true));
        }

        return path;
    }

    // Each window act asked of the screen; what it answers (null: opened).
    private readonly List<FavoritesPick> _opened = [];
    private Func<FavoritesPick, string?>? _open;

    // Each path handed to the file browser; what it answers (null: shown).
    private readonly List<string> _revealed = [];
    private string? _revealError;

    private FavoritesMenu Menu(Func<IReadOnlyList<FavoriteItem>, CancellationToken, Task<FavoriteSuggestions>>? suggest = null, bool windows = true, bool reveal = false)
    {
        _store.FillFingerprints(CancellationToken.None);   // filled before the pane does it: its save would draw the pane once more, out of step
        _pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        _pane.Show();
        var keys = new KeySource(_input, TimeSpan.FromMilliseconds(1)) { Mirror = _pane };
        _pane.OverlayResized = () => keys.Post(new InputEvent.Resize());
        return new FavoritesMenu(() => _store, new MenuPane(_pane, keys), null)
        {
            Time = _time,
            WorkingFolder = () => _folder,
            Home = _dir,
            Suggest = suggest,
            Open = !windows ? null : pick =>
            {
                _opened.Add(pick);
                return _open?.Invoke(pick);
            },
            Reveal = !reveal ? null : path =>
            {
                _revealed.Add(path);
                return Task.FromResult(_revealError);
            },
        };
    }

    // One step each time the pane waits with nothing queued; a refresh waits again, so a step after one sees what it drew.
    private void Steps(params Action[] steps)
    {
        int next = 0;
        _input.OnWait = () =>
        {
            if (next < steps.Length)
            {
                steps[next++]();
            }
        };
    }

    private Task<FavoritesPick?> ShowAsync(FavoritesMenu menu, string? category = null) => menu.ShowAsync(category, categories: false, CancellationToken.None);

    private static string Last(string output) => output[output.LastIndexOf(FavoritesText.PaneTitle, StringComparison.Ordinal)..];

    /// <summary>The last draw from the rule over its title, where the pane's message is (2026-12-30).</summary>
    private static string LastWithRule(string output) => PaneMessage.LastRule(output) + "\n" + Last(output);

    // ── The strip and the more page ──

    /// <summary>
    /// The buttons' own row: attach first under the tabs' first title, and a click on each hits it, whatever the window's width. Attach closes the pane;
    /// view and thumbs open over it (2026-12-19).
    /// </summary>
    [Theory]
    [InlineData(80, 0)]
    [InlineData(80, 1)]
    [InlineData(80, 2)]
    [InlineData(120, 0)]
    [InlineData(120, 1)]
    [InlineData(120, 2)]
    public async Task TheButtons_StandOnTheirOwnRow_AndAClickHitsEach(int width, int button)
    {
        _console.Profile.Width = width;
        Picture("a.png", 200, "pets", "best", "a category with a long name", "another long category name");
        var menu = Menu();
        Steps(() =>
        {
            string[] lines = Last(Output).Split('\n');
            string title = new[] { FavoritesText.AttachButton, FavoritesText.ViewButton, FavoritesText.ThumbsButton }[button];
            int row = Array.FindIndex(lines, l => l.Contains(title, StringComparison.Ordinal));
            Assert.True(row >= 1);
            Assert.DoesNotContain("All (", lines[row]);
            Assert.DoesNotContain("pets", lines[row]);
            Assert.Contains(TabStrips.Row("", FavoritesText.AttachButton, FavoritesText.ViewButton, FavoritesText.ThumbsButton, FavoritesText.MoreButton), lines[row]);
            _input.PushClick(TextCells.Width(lines[row][..lines[row].IndexOf(title, StringComparison.Ordinal)]) + 2, 100 + row);
        },
        () => _input.Push(Keys.Escape));

        var pick = await ShowAsync(menu);

        Assert.Equal(button == 0 ? FavoritesAct.AttachSet : null, pick?.Act);
        Assert.Equal(button == 0 ? [] : [new FavoritesPick(button == 1 ? FavoritesAct.ViewSet : FavoritesAct.ThumbsSet, null)], _opened);
    }

    /// <summary>Alt+M's page for the tab on show: a pick there does what its key does, its keys press there too, and Esc comes back to the row it left.</summary>
    [Fact]
    public async Task TheMorePage_DoesWhatTheKeysDo_AndEscComesBackToTheRow()
    {
        Picture("a.png", 200, "pets");
        Picture("b.png", 100, "pets");
        var menu = Menu();
        Steps(
            () => _input.Push(Keys.Right, Keys.Down, Keys.Alt('m')),   // pets, b
            () =>
            {
                Assert.Contains("\n" + FavoritesText.MoreTitle("pets") + " ", Output);
                Assert.Contains("\n▸ slide show      play them in the viewer                      Alt+S", Output);
                Assert.Contains("\n  copy            to the working folder (asks first)           Alt+Y", Output);
                Assert.Contains("\n  clear           unmark all in this set (asks first)          Shift+Del", Output);
                foreach (string heading in new[] { FavoritesText.MoreUseHeading, FavoritesText.MoreOrganizeHeading, FavoritesText.MoreCleanUpHeading })
                {
                    Assert.Contains("\n  " + SectionRule.Lead + " " + heading + " ──", Output.Replace("\n" + SectionRule.Lead, "\n  " + SectionRule.Lead, StringComparison.Ordinal));
                }

                Assert.DoesNotContain("[/]", Output);   // a heading's markup never shows
                Assert.DoesNotContain(FavoritesText.RemoveMissingNote, Output);   // nothing is missing
                _input.Push(Keys.Escape);
            },
            () =>
            {
                Assert.Contains("\n▸ b.png", Last(Output));
                _input.Push(Keys.Alt('m'), Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // collage
            });

        Assert.Equal((FavoritesAct.CollageSet, "pets"), await ShowAsync(menu) is { } collage ? (collage.Act, collage.Category) : default);

        Steps(() => _input.Push(Keys.Alt('m'), new ConsoleKeyInfo('\0', ConsoleKey.O, shift: false, alt: true, control: false)));   // Alt+O, its character not sent
        Assert.Equal(FavoritesAct.CollageSet, (await ShowAsync(menu))?.Act);
    }

    /// <summary>The more page's rows: everything for a set, without a set's actions off one, and columns that give way in a narrow window.</summary>
    [Fact]
    public void MoreGroups_AndRows()
    {
        static string[][] Labels(bool set, bool suggest, bool missing, bool reveal = false) =>
            FavoritesMenu.MoreGroups(set, suggest, missing, reveal).Select(g => g.Select(r => r.Label).ToArray()).ToArray();

        Assert.Equal([["slide show"], ["copy", "pin", "collage", "album"], ["categories", "suggest"], ["find missing", "remove missing", "clear"]], Labels(true, true, true));
        Assert.Equal([["slide show"], ["copy", "pin", "collage", "album"], ["categories", "suggest"], ["find missing", "clear"]], Labels(true, true, false));
        Assert.Equal([[], [], ["categories"], ["find missing", "remove missing"]], Labels(false, false, true));
        Assert.Equal(["slide show", FavoritesText.RevealButton], Labels(true, true, true, reveal: true)[0]);   // the file browser (2026-12-20)
        Assert.Equal([FavoritesText.RevealButton], Labels(false, true, false, reveal: true)[0]);                // a duplicate's, with no set to play

        var all = FavoritesMenu.MoreGroups(true, true, true, reveal: true);
        var wide = FavoritesMenu.MoreRows(all, 200).SelectMany(g => g).ToList();
        int full = wide.Max(r => TextCells.Width(r.Label + r.Dim));
        Assert.Equal(wide, FavoritesMenu.MoreRows(all, full).SelectMany(g => g));
        var keys = FavoritesMenu.MoreRows(all, full - 1).SelectMany(g => g).ToList();
        int labels = Math.Max(TextCells.Width(FavoritesText.RevealButton), TextCells.Width(FavoritesText.RemoveMissingButton)) + 4;   // Explorer's is the widest, Finder's a tie
        Assert.Equal(("copy".PadRight(labels), "Alt+Y"), keys[2]);   // first under Use (2026-12-19, the user's ask)
        Assert.Equal(("copy", ""), FavoritesMenu.MoreRows(all, 20).SelectMany(g => g).ElementAt(2));
        Assert.Equal(wide, FavoritesMenu.MoreRows(all, 77).SelectMany(g => g));   // the notes still fit a window 80 cells wide
        // Every button that isn't drawn is on the page, with the key that presses it.
        Assert.Equal(FavoritesMenu.Buttons.Where(b => b.Hidden).Select(b => b.Title).Order(), all.SelectMany(g => g).Select(r => r.Label).Order());
        Assert.All(all.SelectMany(g => g), r => Assert.Equal(FavoritesMenu.Buttons[r.Button].Key is { } k ? "Alt+" + char.ToUpperInvariant(k) : "Shift+Del", r.Key));
    }

    /// <summary>A category folded under More: typing filters (a bare g asks nothing), and it has the same buttons and more page as a tab.</summary>
    [Fact]
    public async Task AFoldedCategorysPage_Filters_AndHasTheMorePage()
    {
        Picture("cat.webp", 200, "pets");   // no g in either name but the dog's
        Picture("dog.webp", 100, "pets");
        for (int i = 0; i < FavoritesMenu.MaxCategoryTabs; i++)
        {
            Assert.Equal(FavoriteOutcome.Done, _store.AddCategory("c" + i));
        }

        Assert.Equal(FavoriteOutcome.Done, _store.MoveCategory("pets", int.MaxValue));
        int asked = 0;
        var menu = Menu((_, _) =>
        {
            asked++;
            return Task.FromResult(new FavoriteSuggestions([], null));
        });
        Steps(
            () => _input.Push(Keys.Char('g')),
            () =>
            {
                string page = Output[Output.LastIndexOf(FavoritesText.CategoryTitle("pets"), StringComparison.Ordinal)..];
                Assert.Contains("▸ dog.webp", page);
                Assert.DoesNotContain("cat.webp", page);
                _input.Push(Keys.Alt('m'));
            },
            () =>
            {
                Assert.Contains(FavoritesText.MoreTitle("pets"), Output);
                _input.Push(Keys.Enter);   // slide show: over the page, which stays as it was (2026-12-19)
            },
            () =>
            {
                string page = Output[Output.LastIndexOf(FavoritesText.CategoryTitle("pets"), StringComparison.Ordinal)..];
                Assert.Contains("▸ dog.webp", page);
                Assert.DoesNotContain("cat.webp", page);
                _input.Push(Keys.Enter, Keys.Enter);   // the picture, Open in the viewer
            },
            () =>
            {
                string page = Output[Output.LastIndexOf(FavoritesText.CategoryTitle("pets"), StringComparison.Ordinal)..];
                Assert.Contains("▸ dog.webp", page);
                Assert.DoesNotContain("cat.webp", page);
                _input.Push(Keys.Escape, Keys.Escape, Keys.Escape);   // the filter, the page, the pane
            });

        Assert.Null(await ShowAsync(menu, "pets"));

        Assert.Equal([(FavoritesAct.ShowSet, "pets", null), (FavoritesAct.OpenViewer, null, "dog.webp")], _opened.Select(p => (p.Act, p.Category, p.Item?.Name)));
        Assert.Equal(0, asked);
        Assert.Contains(FavoritesText.FoldedKeys, Output);
    }

    // ── A window over the pane (2026-12-19, the user's ask) ──

    /// <summary>Each of the five acts that open a window is asked of the screen once, and the pane is still on its tab, filter and row: never the top, nor the row's actions.</summary>
    [Theory]
    [InlineData(FavoritesAct.ViewSet)]
    [InlineData(FavoritesAct.ThumbsSet)]
    [InlineData(FavoritesAct.ShowSet)]
    [InlineData(FavoritesAct.OpenViewer)]
    [InlineData(FavoritesAct.OpenThumbs)]
    public async Task AWindow_OpensOverThePane_WhichStaysWhereItStood(FavoritesAct act)
    {
        Picture("cat-one.png", 200, "pets");
        string two = Picture("cat-two.png", 100, "pets");
        Picture("dog.png", 50, "pets");      // not the filter's
        Picture("cat-zzz.png", 20);          // not the tab's
        var menu = Menu();
        ConsoleKeyInfo[] keys = act switch
        {
            FavoritesAct.ViewSet => [Keys.Alt('v')],
            FavoritesAct.ThumbsSet => [Keys.Alt('t')],
            FavoritesAct.ShowSet => [Keys.Alt('s')],
            FavoritesAct.OpenViewer => [Keys.Enter, Keys.Enter],
            _ => [Keys.Enter, Keys.Down, Keys.Enter],
        };
        Steps(
            () => _input.Push(Keys.Right, Keys.Char('c'), Keys.Char('a'), Keys.Down),
            () => _input.Push(keys),
            () =>
            {
                string now = Last(Output);
                Assert.Contains("▸ cat-two.png", now);
                Assert.DoesNotContain("dog.png", now);
                Assert.DoesNotContain("cat-zzz.png", now);
                _input.Push(Keys.Escape, Keys.Escape);   // the filter, then the pane
            });

        Assert.Null(await ShowAsync(menu));

        var pick = Assert.Single(_opened);
        bool one = act is FavoritesAct.OpenViewer or FavoritesAct.OpenThumbs;
        Assert.Equal((act, one ? null : "pets", one ? two : null), (pick.Act, pick.Category, pick.Item?.FullPath));
    }

    /// <summary>The point of it: one picture, then the next, without opening the pane again.</summary>
    [Fact]
    public async Task TwoPictures_OpenOneAfterTheOther()
    {
        string a = Picture("a.png", 200);
        string b = Picture("b.png", 100);
        var menu = Menu();
        Steps(
            () => _input.Push(Keys.Enter, Keys.Enter),
            () => _input.Push(Keys.Down, Keys.Enter, Keys.Enter),
            () => _input.Push(Keys.Escape));

        Assert.Null(await ShowAsync(menu));

        Assert.Equal([a, b], _opened.Select(p => p.Item!.FullPath));
        Assert.All(_opened, p => Assert.Equal(FavoritesAct.OpenViewer, p.Act));
    }

    // The last drawn page's text from its title on, a folded category's too.
    private string LastPage => Output[Output.LastIndexOf("\n" + FavoritesText.PaneGlyph + " ", StringComparison.Ordinal)..][1..];

    /// <summary>
    /// Two clicks on the preview open that picture in the viewer and the pane stays on it (2026-12-20, the user's ask): on a tab, on a folded
    /// category's page, and on Duplicates, where nothing is asked or unmarked. A missing favorite has no picture there to click.
    /// </summary>
    [Theory]
    [InlineData("all")]
    [InlineData("folded")]
    [InlineData("duplicates")]
    [InlineData("missing")]
    public async Task ADoubleClickOnThePreview_OpensItsPicture_AndThePaneStays(string place)
    {
        Picture("a.png", 200, "pets");
        string b = Picture("b.png", (byte)(place == "duplicates" ? 200 : 100), "pets");
        if (place == "folded")
        {
            for (int i = 0; i < FavoritesMenu.MaxCategoryTabs; i++)
            {
                Assert.Equal(FavoriteOutcome.Done, _store.AddCategory("c" + i));
            }

            Assert.Equal(FavoriteOutcome.Done, _store.MoveCategory("pets", int.MaxValue));
        }

        var menu = Menu();
        if (place == "missing")
        {
            File.Delete(b);
        }

        Steps(
            () => _input.Push(place == "duplicates" ? [Keys.Left, Keys.Down] : [Keys.Down]),
            () => _time.Advance(PicturePreviews.Rest),
            () =>
            {
                Assert.Equal(place != "missing", LastPage.Contains('▀'));
                var at = place == "missing"
                    ? (X: _console.Profile.Width - 1 - MenuPane.SideWidth(_console.Profile.Width), Y: 3, Width: 0)   // where its line is said
                    : StripChecks.Preview(LastPage);
                _time.Advance(TimeSpan.FromSeconds(1));
                _input.PushClick(at.X + 1, 100 + at.Y).PushClick(at.X + 1, 100 + at.Y);
            },
            () =>
            {
                Assert.Contains("▸ b.png", LastPage);
                _input.Push(place == "folded" ? [Keys.Escape, Keys.Escape] : [Keys.Escape]);
            });

        Assert.Null(await ShowAsync(menu, place == "folded" ? "pets" : null));

        Assert.Equal(place == "missing" ? [] : [new FavoritesPick(FavoritesAct.OpenViewer, null, _store.Snapshot().Items.Single(i => i.Name == "b.png"))], _opened);
        Assert.Equal(2, _store.Snapshot().Count);
    }

    /// <summary>
    /// The picture's top in line with the list's first row (2026-12-20, the user's ask), on All and on a category whose note stands over its list, where a
    /// status line drawn over the list moves nothing either.
    /// </summary>
    [Fact]
    public async Task ThePreview_StartsAtTheListsFirstRow_UnderACategorysNote()
    {
        _console.Profile.Height = 55;
        Picture("a.png", 200, "pets");
        Assert.Equal(FavoriteOutcome.Done, _store.SetCategoryNote("pets", "The neighbors' cats and our dog."));
        var tops = new List<(int Picture, int Cursor)>();
        void Record()
        {
            string[] lines = LastPage.Split('\n');
            tops.Add((Array.FindIndex(lines, l => l.Contains('▀', StringComparison.Ordinal)), Array.FindIndex(lines, l => l.Contains("▸ ", StringComparison.Ordinal))));
        }

        Steps(
            () => _time.Advance(PicturePreviews.Rest),
            () => { Record(); _input.Push(Keys.Right); },   // pets: its note over the list
            () => _time.Advance(PicturePreviews.Rest),   // the note leaves the picture fewer rows: read again at that size
            () => { Record(); _input.Push(Keys.Escape); });

        Assert.Null(await ShowAsync(Menu()));

        Assert.Equal(2, tops.Count);
        Assert.All(tops, t => Assert.Equal(t.Cursor, t.Picture));
        Assert.True(tops[1].Cursor > tops[0].Cursor, string.Join(",", tops));   // the note took rows, and the picture moved down with the list
    }

    // ── The file browser (2026-12-20, the user's ask) ──

    /// <summary>Show in Explorer (Finder on a Mac): the key, the more page's row and the picture's action each hand over the highlighted one, and the pane stays; a failure is said.</summary>
    [Fact]
    public async Task ShowInTheFileBrowser_HandsOverTheHighlightedPicture_AndThePaneStays()
    {
        Picture("a.png", 200, "pets");
        string b = Picture("b.png", 100, "pets");
        var menu = Menu(reveal: true);
        Steps(
            () => _input.Push(Keys.Right, Keys.Down, Keys.Alt('e')),   // pets, b
            () => _input.Push(Keys.Alt('m'), Keys.Down, Keys.Enter),
            () =>
            {
                Assert.Contains("\n  " + FavoritesText.RevealButton + "    " + FavoritesText.RevealNote + " ", Output);
                _revealError = "b.png: no desktop";
                _input.Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Enter);
            },
            () =>
            {
                Assert.Contains("  " + PictureMenuText.ShowInFolderHere + "\n", Output);
                Assert.Contains("▸ b.png", Last(Output));
                Assert.Contains("b.png: no desktop", LastWithRule(Output));
                _input.Push(Keys.Escape);
            });

        Assert.Null(await ShowAsync(menu));

        Assert.Equal([b, b, b], _revealed);
        Assert.Empty(_opened);
    }

    /// <summary>On Duplicates it shows the copy under the cursor and unmarks nothing; a missing one has no row, and its key says why.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ShowInTheFileBrowser_OnADuplicate_AndOnAMissingOne(bool duplicate)
    {
        Picture("a.png", 200);
        string b = Picture("b.png", (byte)(duplicate ? 200 : 100));
        var menu = Menu(reveal: true);
        if (!duplicate)
        {
            File.Delete(b);
        }

        Steps(
            () => _input.Push(duplicate ? [Keys.Left, Keys.Down, Keys.Alt('e')] : [Keys.Left, Keys.Alt('e')]),   // the last tab: Duplicates, or Missing
            () =>
            {
                Assert.Equal(!duplicate, string.Join(' ', LastWithRule(Output).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Contains(FavoritesText.AllMissing(1), StringComparison.Ordinal));
                _input.Push(duplicate ? [Keys.Escape] : [Keys.Alt('m'), Keys.Escape, Keys.Enter, Keys.Escape, Keys.Escape]);
            });

        Assert.Null(await ShowAsync(menu));

        Assert.Equal(duplicate ? [b] : [], _revealed);
        Assert.Equal(2, _store.Snapshot().Count);
        Assert.DoesNotContain(PictureMenuText.ShowInFolderHere, Output, StringComparison.OrdinalIgnoreCase);   // no row on either page for the missing one
    }

    /// <summary>With no desktop to show a file on, the key, the more row and the action are gone; on the More tab there is no picture, and the key says so.</summary>
    [Fact]
    public async Task ShowInTheFileBrowser_NeedsADesktop_AndAPicture()
    {
        Picture("a.png", 200);
        var none = Menu();
        Steps(
            () => _input.Push(Keys.Alt('e'), Keys.Alt('m'), Keys.Escape, Keys.Enter, Keys.Escape, Keys.Escape));
        Assert.Null(await ShowAsync(none));
        Assert.Contains(FavoritesText.OpenInThumbsRow, Output);
        Assert.DoesNotContain(PictureMenuText.ShowInFolderHere, Output, StringComparison.OrdinalIgnoreCase);

        for (int i = 0; i <= FavoritesMenu.MaxCategoryTabs; i++)
        {
            Assert.Equal(FavoriteOutcome.Done, _store.AddCategory("c" + i));
        }

        Steps(
            () => _input.Push(Keys.Left, Keys.Alt('e')),   // the last tab: More
            () =>
            {
                Assert.Contains(FavoritesText.NothingInSet, LastWithRule(Output));
                _input.Push(Keys.Escape);
            });
        Assert.Null(await ShowAsync(Menu(reveal: true)));
        Assert.Empty(_revealed);
    }

    /// <summary>What stops a window is said in the pane, which stays: an open that failed, and a machine with no windows.</summary>
    [Fact]
    public async Task AWindowThatFailsToOpen_IsSaidInThePane()
    {
        Picture("a.png", 200);
        var menu = Menu();
        _open = _ => FavoritesText.OpenFailed("no desktop");
        Steps(
            () => _input.Push(Keys.Alt('v')),
            () =>
            {
                Assert.Contains(FavoritesText.OpenFailed("no desktop"), LastWithRule(Output));
                _input.Push(Keys.Escape);
            });
        Assert.Null(await ShowAsync(menu));
        Assert.Single(_opened);
    }

    [Fact]
    public async Task WithNoWindowsHere_ThePaneSaysSo()
    {
        _console.Profile.Width = 70;   // no preview beside the list, so the lines don't wrap
        Picture("a.png", 200);
        var menu = Menu(windows: false);
        Steps(
            () => _input.Push(Keys.Alt('t')),
            () =>
            {
                Assert.Contains(ThumbsText.UnavailableHere, LastWithRule(Output));
                _input.Push(Keys.Enter, Keys.Enter);
            },
            () =>
            {
                Assert.Contains(ViewerText.UnavailableHere, LastWithRule(Output));
                _input.Push(Keys.Escape);
            });
        Assert.Null(await ShowAsync(menu));
    }

    [Fact]
    public async Task AWindow_OnASetWithEveryFileMissing_IsSaid_NotOpened()
    {
        File.Delete(Picture("gone.png", 50));
        var menu = Menu();
        Steps(() => _input.Push(Keys.Alt('v')), () => _input.Push(Keys.Escape));

        Assert.Null(await ShowAsync(menu));

        Assert.Contains(FavoritesText.AllMissing(1), Output);
        Assert.Empty(_opened);
    }

    /// <summary>
    /// A picture unmarked beside the pane (F in the viewer it opened) leaves it at once, the cursor on the one that took its place, the last one's on the new
    /// last; one unmarked while the window opens, the same. Another profile's favorites change nothing here.
    /// </summary>
    [Fact]
    public async Task AChangeFromOutside_IsFollowed_TheCursorKeepingItsPlace()
    {
        Picture("a.png", 200);
        string b = Picture("b.png", 150);
        string c = Picture("c.png", 100);
        string d = Picture("d.png", 50);
        var menu = Menu();
        bool redrawn = false;
        _open = pick =>
        {
            Assert.Equal(FavoriteOutcome.Done, _store.Remove(pick.Item!.Id));   // d, as its window opens
            return null;
        };
        Steps(
            () => _input.Push(Keys.Down),
            () =>
            {
                Assert.Contains("▸ b.png", Last(Output));
                Assert.Equal(FavoriteOutcome.Done, _store.Toggle(b, out _));
            },
            () =>
            {
                Assert.Contains("▸ c.png", Last(Output));
                Assert.DoesNotContain("b.png", Last(Output));
                Assert.Contains(FavoritesText.AllTab + "³", Last(Output));
                _input.Push(Keys.Down, Keys.Enter, Keys.Enter);   // d, Open in the viewer
            },
            () =>
            {
                Assert.Contains("▸ c.png", Last(Output));
                Assert.DoesNotContain("d.png", Last(Output));
                var other = new PictureFavorites(Path.Combine(_dir, "other"));
                Assert.Equal(FavoriteOutcome.Done, other.Add(c, null, out _));
                _ = Task.Run(async () =>
                {
                    await Task.Delay(100);
                    _input.Push(Keys.Escape);
                });
            },
            () => redrawn = true);

        Assert.Null(await ShowAsync(menu));

        Assert.False(redrawn);
        Assert.Equal(d, Assert.Single(_opened).Item!.FullPath);
    }

    // ── The set copy's question ──

    /// <summary>Alt+Y and the more page's copy ask first, the whole set counted less its missing one, the folder named; No keeps the pane and copies nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CopyingASet_AsksFirst_NoKeepsThePane_YesHandsTheFolderOver(bool more)
    {
        Picture("a.png", 200, "pets");
        Picture("b.png", 100, "pets");
        File.Delete(Picture("gone.png", 50, "pets"));
        var menu = Menu();
        ConsoleKeyInfo[] copy = more ? [Keys.Alt('m'), Keys.Down, Keys.Enter] : [Keys.Alt('y')];
        Steps(
            () => _input.Push([Keys.Right, .. copy]),
            () => _input.Push(Keys.Enter),   // No, where the cursor is
            () =>
            {
                Assert.Contains(ChatScreen.KeptNotice, LastWithRule(Output));
                _input.Push(Keys.Char('a'));   // a find narrows the rows, never the count
            },
            () => _input.Push([.. copy]),
            () => _input.Push(Keys.Down, Keys.Enter));

        var pick = await ShowAsync(menu);

        string question = "Copy 2 favorites from pets into ~" + Path.DirectorySeparatorChar + "work?";
        Assert.Equal(2, Output.Split(question).Length - 1 - (Output.Split("▸ Yes").Length - 1));   // each question drawn once on No, once more on Yes
        Assert.Contains(FavoritesText.CopySetNote, Output);
        Assert.Equal((FavoritesAct.CopySet, "pets", _folder), (pick!.Act, pick.Category, pick.Into));
    }

    [Fact]
    public async Task CopyingASet_WithEveryFileMissing_IsSaid_NotAsked()
    {
        File.Delete(Picture("gone.png", 50));
        var menu = Menu();
        Steps(() => _input.Push(Keys.Alt('y')), () => _input.Push(Keys.Escape));

        Assert.Null(await ShowAsync(menu));

        Assert.Contains(FavoritesText.AllMissing(1), Output);
        Assert.DoesNotContain("Copy 1", Output);
        Assert.DoesNotContain(FavoritesText.CopySetNote, Output);
    }

    [Fact]
    public void CopyTexts()
    {
        Assert.Equal("Copy 11 favorites into ~\\files?", FavoritesText.CopySetQuestion(null, 11, "~\\files"));
        Assert.Equal("Copy 1 favorite from pets into X?", FavoritesText.CopySetQuestion("pets", 1, "X"));
        Assert.Equal("Copy 2 favorites from pets into X? 1 is outside the model's reach until copied.", FavoritesText.CopyQuestion("pets", 2, "X", 1));
    }

    // ── The rows, the band and the preview ──

    /// <summary>A row is the name alone, cut in its middle to the list; a resize cuts it again.</summary>
    [Fact]
    public async Task ARow_IsTheNameAlone_CutInTheMiddle_AndAgainAfterAResize()
    {
        string name = "in_pony_v20_txt2img_a_rather_long_name_" + new string('x', 30) + "-95327817287585.png";
        Picture(name, 200);
        var menu = Menu();
        int wide = 0;
        Steps(
            () =>
            {
                string row = Last(Output).Split('\n').Single(l => l.StartsWith("▸ ", StringComparison.Ordinal));
                wide = row.IndexOf(".png", StringComparison.Ordinal) + 4;
                Assert.Contains("…", row);
                Assert.Contains("87585.png", row);
                Assert.DoesNotContain("pictures", row);   // its folder
                _console.Profile.Width = 100;
                _time.Advance(ScreenPane.Tick);
            },
            () =>
            {
                string row = Last(Output).Split('\n').Single(l => l.StartsWith("▸ ", StringComparison.Ordinal));
                Assert.Contains("87585.png", row);
                Assert.True(row.IndexOf(".png", StringComparison.Ordinal) + 4 < wide, row);
                _input.Push(Keys.Escape);
            });

        Assert.Null(await ShowAsync(menu));
    }

    /// <summary>The band: categories, then size and date, each on one line; then the note, then the path wrapped, neither pushing the first two out.</summary>
    [Fact]
    public void TheBand_LeadsWithTheCategoriesAndTheDate()
    {
        var added = new DateTimeOffset(2026, 12, 2, 21, 37, 0, TimeSpan.Zero);
        var item = new FavoriteItem(new PictureFavorite("1", "x.png", [], added) { Size = 1_468_006, Note = string.Join(' ', Enumerable.Repeat("note", 60)) }, "x.png");
        string path = "~\\" + new string('p', 70) + "\\x.png";

        string[] lines = FavoritesText.Band(item, ["astronomy", "test"], missing: false, added, path, 40, 5).Split('\n');

        Assert.Equal(["astronomy, test", "1.4 MB · added 2026-12-02 21:37"], lines[..2]);
        Assert.StartsWith("note note", lines[2]);
        Assert.Equal(path, lines[3] + lines[4]);
        Assert.All(lines, l => Assert.True(TextCells.Width(l) <= 40, l));

        Assert.Equal(["added 2026-12-02 21:37 · (missing)", "~\\x.png"],
            FavoritesText.Band(new FavoriteItem(new PictureFavorite("1", "x.png", [], added), "x.png"), [], missing: true, added, "~\\x.png", 40, 5).Split('\n'));
    }

    /// <summary>
    /// The preview comes in once the cursor rests and the pane draws itself again where it stood, opening nothing; another tab previews its own row.
    /// </summary>
    [Fact]
    public async Task APreview_ComesIn_AndTheTabTheFilterAndTheCursorStay()
    {
        Picture("cat-one.png", 200);
        Picture("cat-two.png", 100, "pets");
        Picture("dog.png", 50);
        var menu = Menu();
        Steps(
            () => _input.Push(Keys.Char('c'), Keys.Char('a')),
            () => _input.Push(Keys.Down),
            () =>
            {
                Assert.DoesNotContain("▀", Output);
                _time.Advance(PicturePreviews.Rest);
            },
            () =>
            {
                // Drawn again by the preview alone: the same tab, filter and cursor, the picture beside the rows, no page opened.
                string now = Last(Output);
                Assert.Contains("▀", now);
                Assert.Contains("▸ cat-two.png", now);
                Assert.DoesNotContain("dog.png", now);
                Assert.DoesNotContain(FavoritesText.OpenInViewerRow, Output);
                _input.Push(Keys.Up);
            },
            () =>
            {
                Assert.DoesNotContain("▀", Last(Output));   // not read yet
                _time.Advance(PicturePreviews.Rest);
            },
            () =>
            {
                Assert.Contains("▀", Last(Output));
                _input.Push(Keys.Right);   // pets: its one row, cat-two, from memory
            },
            () =>
            {
                Assert.Contains("▀", Last(Output));
                _input.Push(Keys.Escape, Keys.Escape);   // the filter, then the pane
            });

        Assert.Null(await ShowAsync(menu));
    }

    /// <summary>A window too narrow for the column shows the list alone, and a missing favorite says so in it.</summary>
    [Theory]
    [InlineData(70, false)]
    [InlineData(120, true)]
    public async Task AMissingFavorite_SaysSoInTheColumn_WhereThereIsOne(int width, bool column)
    {
        _console.Profile.Width = width;
        File.Delete(Picture("gone.png", 50));
        var menu = Menu();
        Action[] rest = column ? [() => _time.Advance(PicturePreviews.Rest)] : [];
        Steps([.. rest, () => _input.Push(Keys.Escape)]);

        Assert.Null(await ShowAsync(menu));

        Assert.Contains("gone.png " + FavoritesText.MissingWord, Output);
        Assert.Equal(column, Output.Contains(FavoritesText.PreviewMissing, StringComparison.Ordinal));
    }
}

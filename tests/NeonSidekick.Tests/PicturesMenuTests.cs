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
/// A picture folder's pane on its own (2026-12-19, the user's ask: <c>/favorites</c>' pane for every picture folder): the folder newest first with a
/// preview, the rows shown for what works on a set, windows over it, the mark, the delete, and a folder that changes while it is open.
/// </summary>
public sealed class PicturesMenuTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-picmenu-" + Guid.NewGuid().ToString("N"));
    private readonly string _pictures;
    private readonly string _work;
    private readonly IDisposable _cache = ConfigCache.Scope();
    private readonly TestConsole _console = new TestConsole().Interactive();
    private readonly ManualTimeProvider _time = new();
    private readonly ScriptedInput _input = new();
    private readonly PictureFavorites _store;
    private readonly PictureFolderList _list;
    private readonly (Func<bool>? ToBin, IRecycleBin? Bin, Func<string, FavoriteGuard>? Protected) _deletes = (PictureDeletes.ToRecycleBin, PictureDeletes.Bin, PictureDeletes.Protected);
    private readonly List<FavoritesPick> _opened = [];
    private Func<FavoritesPick, string?>? _open;
    private readonly List<string> _revealed = [];   // each path handed to the file browser; what it answers (null: shown)
    private string? _revealError;
    private ScreenPane? _pane;
    private int _made;

    public PicturesMenuTests()
    {
        _console.Profile.Width = 120;
        _console.Profile.Height = 45;
        _pictures = Path.Combine(_dir, "comfy");
        _work = Path.Combine(_dir, "work");
        Directory.CreateDirectory(_pictures);
        Directory.CreateDirectory(_work);
        _store = new PictureFavorites(Path.Combine(_dir, "profile"));
        _list = new PictureFolderList(_pictures, _time);
        (PictureDeletes.ToRecycleBin, PictureDeletes.Bin, PictureDeletes.Protected) = (null, null, null);
    }

    public void Dispose()
    {
        (PictureDeletes.ToRecycleBin, PictureDeletes.Bin, PictureDeletes.Protected) = _deletes;
        _list.Dispose();
        PictureFavorites.WaitForFills(TimeSpan.FromSeconds(20));
        _pane?.Dispose();
        _console.Dispose();
        _cache.Dispose();
        Junction.DeleteTree(_dir);
    }

    private string Output => MenuLayout.Rows(_console.Output);

    // Each is a minute newer than the one before it, whatever the file system's clock gives.
    private string Picture(string name, byte gray = 100)
    {
        string path = Path.Combine(_pictures, name);
        Write(path, gray);
        File.SetCreationTimeUtc(path, new DateTime(2026, 12, 19, 10, _made++, 0, DateTimeKind.Utc));
        return path;
    }

    private static void Write(string path, byte gray)
    {
        var pixels = new byte[64 * 64 * 4];
        Array.Fill(pixels, gray);
        File.WriteAllBytes(path, Camera.CameraJpeg.Encode(64, 64, pixels));
    }

    private PicturesMenu Menu(bool copies = true, bool comfy = false, bool windows = true, string? emptyNote = null, bool isPrivate = false, bool reveal = false)
    {
        _pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        _pane.Show();
        var keys = new KeySource(_input, TimeSpan.FromMilliseconds(1)) { Mirror = _pane };
        _pane.OverlayResized = () => keys.Post(new InputEvent.Resize());
        return new PicturesMenu(_list, PicturesText.Label(_pictures), () => _store, new MenuPane(_pane, keys), copies)
        {
            Time = _time,
            WorkingFolder = () => _work,
            Home = _dir,
            ComfyOffered = comfy,
            EmptyNote = emptyNote,
            IsPrivate = () => isPrivate,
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

    private async Task<FavoritesPick?> ShowAsync(PicturesMenu menu, string? select = null)
    {
        await _list.OpenAsync(CancellationToken.None);
        return await menu.ShowAsync(select, CancellationToken.None);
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

    // The last drawn list: from its title on.
    private string Last => Output[Output.LastIndexOf(PicturesText.PaneGlyph + " Pictures", StringComparison.Ordinal)..];

    // From the rule over its title, where the pane's message is (2026-12-30).
    private string LastWithRule => PaneMessage.LastRule(Output) + "\n" + Last;

    // Its words on one line: a status line beside the preview wraps to the list's width, the picture's cells between its rows.
    private string LastWords => string.Join(' ', LastWithRule.Replace('▀', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string[] Names(FavoritesPick? pick) => [.. pick!.Set!.Items.Select(i => i.Name)];

    // ── The list ──

    /// <summary>Newest first, the pictures of the folder alone: no other file, nothing under it. The band has the size, the date and the path.</summary>
    [Theory]
    [InlineData(80)]
    [InlineData(120)]
    public async Task TheFolder_IsListedNewestFirst_WithItsButtonsAndBand(int width)
    {
        _console.Profile.Width = width;
        Picture("old.jpg");
        string mid = Picture("mid.jpg");
        Picture("new.jpg");
        File.WriteAllText(Path.Combine(_pictures, "notes.txt"), "x");
        Directory.CreateDirectory(Path.Combine(_pictures, ".pasted"));
        File.Copy(mid, Path.Combine(_pictures, ".pasted", "under.jpg"));
        Assert.Equal(FavoriteOutcome.Done, _store.Add(mid, null, out _));
        _store.FillFingerprints(CancellationToken.None);
        Steps(() =>
        {
            string page = Last;
            Assert.StartsWith("🌄 Pictures › comfy (3)", page);
            Assert.Contains(TabStrips.Row("", FavoritesText.AttachButton, FavoritesText.ViewButton, FavoritesText.ThumbsButton, FavoritesText.MoreButton), page);
            int newest = page.IndexOf("▸ new.jpg", StringComparison.Ordinal), middle = page.IndexOf("  ★ mid.jpg", StringComparison.Ordinal), oldest = page.IndexOf("  old.jpg", StringComparison.Ordinal);
            Assert.True(newest >= 0 && newest < middle && middle < oldest, page);
            Assert.DoesNotContain("notes.txt", page);
            Assert.DoesNotContain("under.jpg", page);
            Assert.Contains(" KB · 2026-12-19", page);
            Assert.Contains(Path.Combine("~", "comfy"), page);
            _input.Push(Keys.Escape);
        });

        Assert.Null(await ShowAsync(Menu()));
    }

    [Fact]
    public async Task APictureAskedFor_HasTheCursor()
    {
        string old = Picture("old.jpg");
        Picture("new.jpg");
        Steps(() =>
        {
            Assert.Contains("▸ old.jpg", Last);
            _input.Push(Keys.Escape);
        });

        Assert.Null(await ShowAsync(Menu(), old));
    }

    /// <summary>An empty folder: one dim line and its note whole, no column beside it, and every button says there is nothing to act on.</summary>
    [Theory]
    [InlineData(80)]
    [InlineData(120)]
    public async Task AnEmptyFolder_SaysSo_AndItsButtonsDoNothing(int width)
    {
        _console.Profile.Width = width;
        var keys = new Queue<char>("avtmsypob");
        void Press()
        {
            if (keys.TryDequeue(out char key))
            {
                _input.Push(Keys.Alt(key));
            }
            else
            {
                _input.Push(Keys.Escape);
            }
        }

        Steps([() =>
        {
            Assert.Contains("comfy (0)", Last);
            Assert.Contains(PicturesText.NoPictures, Last);
            Assert.Contains(SplashCommand.BuiltInNotice, LastWords);
            Press();
        }, .. Enumerable.Repeat<Action>(() =>
        {
            Assert.Contains(FavoritesText.NothingInSet, LastWithRule);
            Press();
        }, 9)]);

        Assert.Null(await ShowAsync(Menu(emptyNote: SplashCommand.BuiltInNotice)));
        Assert.Empty(_opened);
    }

    // ── What works on the rows shown ──

    /// <summary>The user's pick: a typed filter narrows what is attached, pinned, put in a collage or an album; without one, every row.</summary>
    [Theory]
    [InlineData('a', FavoritesAct.AttachSet)]
    [InlineData('p', FavoritesAct.PinSet)]
    [InlineData('o', FavoritesAct.CollageSet)]
    [InlineData('b', FavoritesAct.AlbumSet)]
    [InlineData('y', FavoritesAct.CopySet)]
    public async Task ASetsAct_TakesTheRowsShown_InTheirOrder(char key, FavoritesAct act)
    {
        Picture("krea_1.jpg");
        Picture("flux_1.jpg");
        Picture("krea_2.jpg");
        var menu = Menu();
        ConsoleKeyInfo[] answer = act switch
        {
            FavoritesAct.AlbumSet => [Keys.Down, Keys.Enter],   // Word
            FavoritesAct.CopySet => [Keys.Down, Keys.Enter],    // yes
            _ => [],
        };
        Steps(
            () => _input.Push(Keys.Char('k'), Keys.Char('r')),
            () =>
            {
                Assert.Contains("🌄 Pictures › comfy (2 of 3)", Last);
                _input.Push([Keys.Alt(key), .. answer]);
            });

        var pick = await ShowAsync(menu);

        Assert.Equal(act, pick?.Act);
        Assert.Equal(["krea_2.jpg", "krea_1.jpg"], Names(pick));
        Assert.True(pick!.Set!.Folder);
        Assert.Equal("comfy", pick.Set.Name);
        Assert.Equal(act == FavoritesAct.AlbumSet ? FavoritesAlbum.Docx : FavoritesAlbum.Pdf, pick.Album);
        Assert.Equal(act == FavoritesAct.CopySet ? _work : null, pick.Into);
        Assert.Equal(act == FavoritesAct.CopySet, Output.Contains("Copy 2 pictures from comfy into " + Path.Combine("~", "work") + "?", StringComparison.Ordinal));
        Assert.DoesNotContain("avorites", Output.Replace("Mark as favorite", "", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFilterThatMatchesNothing_LeavesNothingToActOn()
    {
        Picture("a.jpg");
        Steps(
            () => _input.Push(Keys.Char('z')),
            () =>
            {
                Assert.Contains(MenuFilter.NoMatchNameLine("z"), Last);
                _input.Push(Keys.Alt('a'));
            },
            () =>
            {
                Assert.Contains(FavoritesText.NothingInSet, LastWithRule);
                _input.Push(Keys.Escape, Keys.Escape);
            });

        Assert.Null(await ShowAsync(Menu()));
    }

    /// <summary>The more page: the slide show, then the four that use the pictures with their keys; a pick there acts as its key does.</summary>
    [Fact]
    public async Task TheMorePage_HasTheHiddenButtons()
    {
        Picture("a.jpg");
        Steps(
            () => _input.Push(Keys.Alt('m')),
            () =>
            {
                Assert.Contains("🌄 Pictures › comfy (1) › more", Output);
                Assert.Contains("\n▸ slide show    play them in the viewer               Alt+S", Output);
                Assert.Contains("\n  copy          to the working folder (asks first)    Alt+Y", Output);
                Assert.Contains("\n  album         a PDF or Word file                    Alt+B", Output);
                Assert.DoesNotContain(FavoritesText.CategoriesNote, Output);
                _input.Push(Keys.Down, Keys.Down, Keys.Enter);   // copy, then pin
            });

        Assert.Equal(FavoritesAct.PinSet, (await ShowAsync(Menu()))?.Act);
    }

    /// <summary>The copy is not there at all for the working directory's own pictures: no row, no key.</summary>
    [Fact]
    public async Task WithoutACopy_ItsRowsAndKeyAreGone()
    {
        Picture("a.jpg");
        var menu = Menu(copies: false);
        Steps(
            () => _input.Push(Keys.Alt('y')),
            () => _input.Push(Keys.Alt('m')),
            () =>
            {
                Assert.DoesNotContain("Alt+Y", Output);
                _input.Push(Keys.Escape, Keys.Enter);
            },
            () =>
            {
                Assert.Contains(FavoritesText.AttachOneRow, Output);
                Assert.DoesNotContain(FavoritesText.CopyOneRow, Output);
                _input.Push(Keys.Escape, Keys.Escape);
            });

        Assert.Null(await ShowAsync(menu));
        Assert.DoesNotContain(" into ", Output);
    }

    // ── Windows ──

    /// <summary>View, thumbs and the slide show open the folder held on the picture under the cursor, over the pane, which stays where it stood.</summary>
    [Fact]
    public async Task TheWindows_OpenOnTheHighlightedPicture_AndThePaneStays()
    {
        string old = Picture("old.jpg");
        Picture("new.jpg");
        Steps(
            () => _input.Push(Keys.Down, Keys.Alt('v'), Keys.Alt('t'), Keys.Alt('s')),
            () =>
            {
                Assert.Contains("▸ old.jpg", Last);
                _input.Push(Keys.Enter, Keys.Enter);   // its actions: Open in the viewer
            },
            () => _input.Push(Keys.Escape));

        Assert.Null(await ShowAsync(Menu()));

        Assert.Equal([FavoritesAct.OpenViewer, FavoritesAct.OpenThumbs, FavoritesAct.ShowSet, FavoritesAct.OpenViewer], _opened.Select(p => p.Act));
        Assert.All(_opened, p => Assert.Equal(old, p.Item!.FullPath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWindowThatCantOpen_IsSaidInThePane(bool windows)
    {
        Picture("a.jpg");
        _open = _ => FavoritesText.OpenFailed("no desktop");
        Steps(
            () => _input.Push(Keys.Alt('v')),
            () =>
            {
                Assert.Contains(windows ? FavoritesText.OpenFailed("no desktop") : ViewerText.UnavailableHere, LastWords);
                _input.Push(Keys.Escape);
            });

        Assert.Null(await ShowAsync(Menu(windows: windows)));
    }

    // ── The preview's double-click (2026-12-20, the user's ask) ──

    /// <summary>
    /// Two clicks on the drawn picture open it in the viewer, as its row's action does, and the pane stays on it. One click, two beside the picture and
    /// two before it is read open nothing; a viewer that can't open is said in the pane.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADoubleClickOnThePreview_OpensItInTheViewer_AndThePaneStays(bool windows)
    {
        string old = Picture("old.jpg");
        Picture("new.jpg");
        (int X, int Y, int Width) at = default;
        void Twice(int x, int y) => _input.PushClick(x, y).PushClick(x, y);
        Steps(
            () => _input.Push(Keys.Down),
            () => Twice(_console.Profile.Width - 1 - MenuPane.SideWidth(_console.Profile.Width) + 2, 100 + 3),   // not read yet
            () => _time.Advance(PicturePreviews.Rest),
            () =>
            {
                at = StripChecks.Preview(Last);
                Assert.True(at.Width > 4, Last);
                _time.Advance(TimeSpan.FromSeconds(1));
                Twice(at.X + at.Width + 1, 100 + at.Y);   // beside it
            },
            () => _input.PushClick(at.X + 1, 100 + at.Y),
            () =>
            {
                Assert.Empty(_opened);
                _time.Advance(TimeSpan.FromSeconds(1));   // the one click is no half of the next pair
                Twice(at.X + 1, 100 + at.Y);
            },
            () =>
            {
                Assert.Contains("▸ old.jpg", Last);
                Assert.Equal(!windows, LastWords.Contains(ViewerText.UnavailableHere, StringComparison.Ordinal));
                _input.Push(Keys.Escape);
            });

        Assert.Null(await ShowAsync(Menu(windows: windows)));

        Assert.Equal(windows ? [(FavoritesAct.OpenViewer, old)] : [], _opened.Select(p => (p.Act, p.Item!.FullPath)));
    }

    // ── The preview's size (2026-12-20, the user's ask: a portrait picture stopped at 20 rows with the pane twice that, and its top sat a row above the list's) ──

    private string Picture(string name, int width, int height)
    {
        string path = Path.Combine(_pictures, name);
        var pixels = new byte[width * height * 4];
        Array.Fill(pixels, (byte)90);
        File.WriteAllBytes(path, Camera.CameraJpeg.Encode(width, height, pixels));
        File.SetCreationTimeUtc(path, new DateTime(2026, 12, 19, 10, _made++, 0, DateTimeKind.Utc));
        return path;
    }

    // The last page's lines, and the picture's: where it starts, how many rows it takes, how wide it is; (−1, 0, 0) with none drawn.
    private (int Top, int Rows, int Width) DrawnPicture()
    {
        string[] lines = Last.Split('\n');
        int top = Array.FindIndex(lines, l => l.Contains('▀', StringComparison.Ordinal));
        if (top < 0)
        {
            return (-1, 0, 0);
        }

        int rows = lines.Skip(top).TakeWhile(l => l.Contains('▀', StringComparison.Ordinal)).Count();
        return (top, rows, lines[top].Count(c => c == '▀'));
    }

    // The row of the last page the cursor's row is drawn on: the list's first row when the cursor is on the first picture.
    private int CursorRow() => Array.FindIndex(Last.Split('\n'), l => l.Contains("▸ ", StringComparison.Ordinal));

    /// <summary>
    /// At 120 × 55 a 2:3 portrait starts on the list's first row and runs well past the old 20 rows; a landscape one is held by the column's width. A
    /// double-click on the picture's first and last rows opens it; one on the blank row above it doesn't.
    /// </summary>
    [Fact]
    public async Task APortrait_FillsThePane_FromTheListsFirstRow_AndALandscapeIsHeldByTheWidth()
    {
        _console.Profile.Height = 55;
        Picture("wide.jpg", 600, 300);
        string tall = Picture("tall.jpg", 400, 600);
        (int Top, int Rows, int Width) portrait = default, landscape = default;
        int first = -1;
        void Twice(int x, int y) => _input.PushClick(x, y).PushClick(x, y);
        Steps(
            () => _time.Advance(PicturePreviews.Rest),
            () =>
            {
                portrait = DrawnPicture();
                first = CursorRow();
                _input.Push(Keys.Down);
            },
            () => _time.Advance(PicturePreviews.Rest),
            () =>
            {
                landscape = DrawnPicture();
                _input.Push(Keys.Up);
            },
            () =>
            {
                var at = StripChecks.Preview(Last);   // the tall one again, from memory
                _time.Advance(TimeSpan.FromSeconds(1));
                Twice(at.X + 1, 100 + at.Y - 1);   // the blank row above the picture
            },
            () =>
            {
                Assert.Empty(_opened);
                var at = StripChecks.Preview(Last);
                _time.Advance(TimeSpan.FromSeconds(1));
                Twice(at.X + 1, 100 + at.Y);   // its first row
            },
            () =>
            {
                var at = StripChecks.Preview(Last);
                _time.Advance(TimeSpan.FromSeconds(1));
                Twice(at.X + 1, 100 + at.Y + portrait.Rows - 1);   // its last row
            },
            () => _input.Push(Keys.Escape));

        Assert.Null(await ShowAsync(Menu()));

        Assert.Equal(first, portrait.Top);   // in line with the list's first row
        Assert.True(portrait.Rows > 30, portrait.ToString());
        Assert.True(landscape.Rows < portrait.Rows, landscape.ToString());
        Assert.Equal(MenuPane.SideWidth(120), landscape.Width);   // the column's width holds it
        Assert.Equal([tall, tall], _opened.Select(p => p.Item!.FullPath));
    }

    /// <summary>Three pictures or fifty: the same size, since the pane opens at its full height (a filter narrowing the list can't shrink it).</summary>
    [Fact]
    public async Task AShortListAndALongOne_GiveTheSamePicture()
    {
        _console.Profile.Height = 55;
        for (int i = 0; i < 2; i++)
        {
            Picture("few-" + i + ".jpg", 64, 64);
        }

        Picture("top.jpg", 400, 600);
        (int Top, int Rows, int Width) few = default, many = default;
        Steps(() => _time.Advance(PicturePreviews.Rest), () => { few = DrawnPicture(); _input.Push(Keys.Escape); });
        await ShowAsync(Menu());
        _pane!.Dispose();
        for (int i = 0; i < 47; i++)
        {
            Picture("many-" + i + ".jpg", 64, 64);
        }

        Picture("newest.jpg", 400, 600);
        Steps(() => _time.Advance(PicturePreviews.Rest), () => { many = DrawnPicture(); _input.Push(Keys.Escape); });
        await ShowAsync(Menu());

        Assert.True(few.Rows > 30, few.ToString());
        Assert.Equal(few, many);
    }

    /// <summary>A filter typed over the list asks for no other size: the picture keeps its place and its rows.</summary>
    [Fact]
    public async Task AFilter_KeepsThePicturesPlaceAndSize()
    {
        _console.Profile.Height = 55;
        Picture("other.jpg", 64, 64);
        Picture("tall.jpg", 400, 600);
        (int Top, int Rows, int Width) before = default, after = default;
        Steps(
            () => _time.Advance(PicturePreviews.Rest),
            () => { before = DrawnPicture(); _input.Push(Keys.Char('t'), Keys.Char('a')); },
            () => { after = DrawnPicture(); _input.Push(Keys.Escape, Keys.Escape); });   // the same picture at the same size: nothing to read again

        await ShowAsync(Menu());

        Assert.True(before.Rows > 30, before.ToString());
        Assert.Equal(before, after);
    }

    /// <summary>A shorter window gives a smaller picture; one too short for it draws the list alone, and made taller again the picture comes back.</summary>
    [Fact]
    public async Task AShortWindow_DrawsTheListAlone_AndATallerOneBringsThePictureBack()
    {
        _console.Profile.Height = 55;
        Picture("tall.jpg", 400, 600);
        (int Top, int Rows, int Width) big = default, small = default, none = default, back = default;
        void Resize(int height)
        {
            _console.Profile.Height = height;
            _time.Advance(ScreenPane.Tick);
        }

        Steps(
            () => _time.Advance(PicturePreviews.Rest),
            () => { big = DrawnPicture(); Resize(35); },
            () => _time.Advance(PicturePreviews.Rest),
            () => { small = DrawnPicture(); Resize(14); },
            () => { none = DrawnPicture(); Resize(55); },   // nothing read below the fewest rows
            () => { back = DrawnPicture(); _input.Push(Keys.Escape); });   // the first size again, from memory

        await ShowAsync(Menu());

        Assert.True(small.Rows > 0 && small.Rows < big.Rows, $"{big} {small}");
        Assert.Equal(-1, none.Top);
        Assert.Contains("tall.jpg", Last);
        Assert.Equal(big.Rows, back.Rows);
    }

    // ── The file browser (2026-12-20, the user's ask) ──

    /// <summary>Show in Explorer (Finder on a Mac): the key, the more page's row and the picture's action each hand over the highlighted one, and the pane stays.</summary>
    [Fact]
    public async Task ShowInTheFileBrowser_HandsOverTheHighlightedPicture_AndThePaneStays()
    {
        string old = Picture("old.jpg");
        Picture("new.jpg");
        var menu = Menu(reveal: true);
        Steps(
            () => _input.Push(Keys.Down, Keys.Alt('e')),
            () => _input.Push(Keys.Alt('m')),
            () =>
            {
                int labels = TextCells.Width(FavoritesText.RevealButton) + 4, notes = TextCells.Width(FavoritesText.RevealNote) + 4;
                Assert.Contains("\n▸ " + FavoritesText.ShowButton.PadRight(labels) + FavoritesText.ShowNote.PadRight(notes) + "Alt+S", Output);
                Assert.Contains("\n  " + FavoritesText.RevealButton + "    " + FavoritesText.RevealNote + "    Alt+E", Output);
                _input.Push(Keys.Down, Keys.Enter);
            },
            () => _input.Push(Keys.Enter),
            () =>
            {
                string page = Output[Output.LastIndexOf(PicturesText.RowTitle("old.jpg"), StringComparison.Ordinal)..];
                int thumbs = page.IndexOf(FavoritesText.OpenInThumbsRow, StringComparison.Ordinal), shown = page.IndexOf(PictureMenuText.ShowInFolderHere, StringComparison.Ordinal);
                Assert.True(thumbs >= 0 && thumbs < shown && shown < page.IndexOf(FavoritesText.AttachOneRow, StringComparison.Ordinal), page);
                _revealError = "old.jpg: no desktop";
                _input.Push(Keys.Down, Keys.Down, Keys.Enter);
            },
            () =>
            {
                Assert.Contains("▸ old.jpg", Last);
                Assert.Contains("old.jpg: no desktop", LastWords);
                _input.Push(Keys.Escape);
            });

        Assert.Null(await ShowAsync(menu));

        Assert.Equal([old, old, old], _revealed);
        Assert.Empty(_opened);
    }

    /// <summary>In an empty folder its key says there is nothing to act on; with no desktop to show a file on, the key, the more row and the action are gone.</summary>
    [Fact]
    public async Task ShowInTheFileBrowser_NeedsAPicture_AndADesktop()
    {
        Steps(
            () => _input.Push(Keys.Alt('e')),
            () =>
            {
                Assert.Contains(FavoritesText.NothingInSet, LastWithRule);
                _input.Push(Keys.Escape);
            });
        Assert.Null(await ShowAsync(Menu(reveal: true)));

        Picture("a.jpg");
        Assert.DoesNotContain(Menu().Buttons, b => b.Key == 'e');
        Steps(
            () => _input.Push(Keys.Alt('e'), Keys.Alt('m'), Keys.Escape, Keys.Enter),
            () => _input.Push(Keys.Escape, Keys.Escape));
        Assert.Null(await ShowAsync(Menu()));

        Assert.Contains(FavoritesText.OpenInThumbsRow, Output);
        Assert.DoesNotContain(PictureMenuText.ShowInFolderHere, Output, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_revealed);
    }

    /// <summary>The more page's notes still fit a window 80 cells wide, every row in it.</summary>
    [Fact]
    public void TheMorePage_KeepsItsNotes_At80Columns()
    {
        var groups = Menu(reveal: true).MoreGroups();

        Assert.Equal([FavoritesText.ShowButton, FavoritesText.RevealButton], groups[0].Select(r => r.Label));
        Assert.Equal(PicturePane.MoreRows(groups, 200).SelectMany(g => g), PicturePane.MoreRows(groups, 77).SelectMany(g => g));
    }

    // ── A row's actions ──

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARowsActions_AreItsOwn(bool comfy)
    {
        string a = Picture("a.jpg");
        Steps(
            () => _input.Push(Keys.Enter),
            () =>
            {
                string page = Output[Output.LastIndexOf(PicturesText.RowTitle("a.jpg"), StringComparison.Ordinal)..];
                Assert.Equal(comfy, page.Contains(FavoritesText.ComfyInputRow, StringComparison.Ordinal));
                Assert.Contains(PicturesText.MarkRow, page);
                Assert.Contains(PicturesText.DeleteRow, page);
                _input.Push(Keys.Down, Keys.Down, Keys.Enter);   // Attach this picture
            });

        var pick = await ShowAsync(Menu(comfy: comfy));

        Assert.Equal((FavoritesAct.AttachOne, a), (pick!.Act, pick.Item!.FullPath));
        Assert.Equal(["a.jpg"], Names(pick));
    }

    /// <summary>The mark is made in the store and said in the pane, ★ on the row; the row then offers to take it off.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MarkAsFavorite_ShowsTheStar_AndTakesItOff(bool isPrivate)
    {
        string a = Picture("a.jpg");
        string marked = "";
        Steps(
            () => _input.Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter),
            () =>
            {
                PictureFavorites.WaitForFills(TimeSpan.FromSeconds(20));
                marked = LastWords;
                _input.Push(Keys.Down);
            },
            () =>
            {
                Assert.Contains("▸ ★ a.jpg", Last);
                Assert.Contains(FavoritesText.Marked("a.jpg") + (isPrivate ? " " + FavoritesText.PrivateMarkNote : ""), marked);
                Assert.True(_store.Snapshot().IsFavorite(a));
                _input.Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);
            },
            () => _input.Push(Keys.Escape));

        Assert.Null(await ShowAsync(Menu(isPrivate: isPrivate)));

        Assert.Contains(FavoritesText.RemoveRow, Output);
        Assert.False(_store.Snapshot().IsFavorite(a));
    }

    // ── Delete ──

    /// <summary>Del asks, saying where the file goes, then says where it went; the cursor is on the picture after it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Del_Asks_ThenDeletes_AndMovesOn(bool toBin)
    {
        string old = Picture("old.jpg"), mid = Picture("mid.jpg");
        Picture("new.jpg");
        var bin = new FakeRecycleBin();
        (PictureDeletes.ToRecycleBin, PictureDeletes.Bin) = (() => toBin, bin);
        Steps(
            () => _input.Push(Keys.Down, Key(ConsoleKey.Delete)),
            () =>
            {
                Assert.Contains("Delete mid.jpg? " + (toBin ? "It goes to the " + FileText.RecycleBinName + "." : "It is deleted for good."), Output);
                _input.Push(Keys.Down, Keys.Enter);
            },
            () =>
            {
                Assert.Contains("comfy (2)", Last);
                Assert.Contains("▸ old.jpg", Last);
                Assert.Contains(PicturesText.Deleted("mid.jpg", toBin ? DeleteWay.Recycled : DeleteWay.Deleted), Output);
                _input.Push(Keys.Escape);
            });

        Assert.Null(await ShowAsync(Menu()));

        Assert.Equal(toBin ? [mid] : [], bin.Moved);
        Assert.False(File.Exists(mid));
        Assert.True(File.Exists(old));
    }

    [Fact]
    public async Task ANo_KeepsThePicture()
    {
        string a = Picture("a.jpg");
        Steps(
            () => _input.Push(Key(ConsoleKey.Delete), Keys.Enter),   // No stands first
            () =>
            {
                Assert.Contains(ChatScreen.KeptNotice, LastWithRule);
                _input.Push(Keys.Escape);
            });

        Assert.Null(await ShowAsync(Menu()));
        Assert.True(File.Exists(a));
    }

    [Fact]
    public async Task AFavorite_IsNotDeleted_NorAskedAbout()
    {
        string a = Picture("a.jpg");
        Assert.Equal(FavoriteOutcome.Done, _store.Add(a, null, out _));
        _store.FillFingerprints(CancellationToken.None);
        Steps(
            () => _input.Push(Key(ConsoleKey.Delete)),
            () =>
            {
                Assert.Contains(FavoritesText.DeleteRefusedLine("a.jpg"), LastWords);
                _input.Push(Keys.Escape);
            });

        Assert.Null(await ShowAsync(Menu()));

        Assert.True(File.Exists(a));
        Assert.DoesNotContain("Delete a.jpg?", Output);
    }

    // ── A folder that changes ──

    /// <summary>A picture that comes while the pane is open goes on top, and one that goes leaves; the cursor stays on its picture.</summary>
    [Fact]
    public async Task PicturesComingAndGoing_ShowAtOnce_TheCursorStaysOnItsOwn()
    {
        string old = Picture("old.jpg");
        Picture("mid.jpg");
        var menu = Menu();
        var done = new TaskCompletionSource();
        await _list.OpenAsync(CancellationToken.None);
        Steps(() => _input.Push(Keys.Down), () =>
        {
            Assert.Contains("▸ old.jpg", Last);
            _ = Task.Run(async () =>
            {
                try
                {
                    Picture("new.jpg");
                    await DrawnAsync("comfy (3)");
                    Assert.Contains("▸ old.jpg", Last);
                    Assert.True(Last.IndexOf("  new.jpg", StringComparison.Ordinal) < Last.IndexOf("  mid.jpg", StringComparison.Ordinal));
                    File.Delete(Path.Combine(_pictures, "mid.jpg"));
                    await DrawnAsync("comfy (2)");
                    Assert.Contains("▸ old.jpg", Last);
                    done.SetResult();
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
                finally
                {
                    _input.Push(Keys.Escape);
                }
            });
        });

        Assert.Null(await menu.ShowAsync(null, CancellationToken.None));
        await done.Task;
        Assert.True(File.Exists(old));
    }

    /// <summary>
    /// A picture still being written when it is read says it can't be, and shows as soon as it is whole, the cursor not moved: asked for twice, a preview
    /// reads nothing, so the pane has it let go first.
    /// </summary>
    [Fact]
    public async Task AHighlightedPictureWrittenAgain_IsReadAgain()
    {
        string a = Picture("a.jpg");
        File.WriteAllBytes(a, [0xFF, 0xD8, 0xFF]);   // its first bytes alone
        var menu = Menu();
        var done = new TaskCompletionSource();
        await _list.OpenAsync(CancellationToken.None);
        Steps(() => _time.Advance(PicturePreviews.Rest), () =>
        {
            Assert.Contains(FavoritesText.PreviewUnreadable, Last);
            _ = Task.Run(async () =>
            {
                try
                {
                    Write(a, 180);
                    await DrawnAsync("▀");
                    done.SetResult();
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
                finally
                {
                    _input.Push(Keys.Escape);
                }
            });
        });

        Assert.Null(await menu.ShowAsync(null, CancellationToken.None));
        await done.Task;
    }

    // The clock moved on until the list drawn last has the text: the watcher, the gathering, the preview's rest and its read each take their own time.
    private async Task DrawnAsync(string text)
    {
        var give = DateTime.UtcNow.AddSeconds(20);
        while (!Last.Contains(text, StringComparison.Ordinal))
        {
            Assert.True(DateTime.UtcNow < give, "never drew " + text + ": " + Last);
            _time.Advance(PictureFolderList.Gather);
            await Task.Delay(10);
        }
    }

    private static ConsoleKeyInfo Key(ConsoleKey key) => new('\0', key, false, false, false);
}

/// <summary>A folder's pictures followed (2026-12-19): the listing, what counts as a change, and one listing for a burst.</summary>
public sealed class PictureFolderListTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("neon-piclist-").FullName;
    private readonly ManualTimeProvider _time = new();
    private readonly PictureFolderList _list;
    private int _changed;

    public PictureFolderListTests() => _list = new PictureFolderList(_dir, _time) { Changed = () => Interlocked.Increment(ref _changed) };

    public void Dispose()
    {
        _list.Dispose();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private string Write(string name, string text = "x")
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    private string[] Names => [.. _list.Pictures.Select(p => p.Name)];

    // The clock moved on a gathering at a time until what is waited for is so: the watcher hears in its own time.
    private async Task UntilAsync(Func<bool> so)
    {
        var give = DateTime.UtcNow.AddSeconds(20);
        while (!so())
        {
            Assert.True(DateTime.UtcNow < give, "never came; listed: " + string.Join(", ", Names));
            _time.Advance(PictureFolderList.Gather);
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task AFolderThatIsGone_IsEmpty()
    {
        var list = new PictureFolderList(Path.Combine(_dir, "nope"), _time);
        await list.OpenAsync(CancellationToken.None);
        Assert.Empty(list.Pictures);
        list.Dispose();
    }

    [Fact]
    public async Task ComingGoingAndRenamed_AreListedAgain_AndOtherFilesAreNothing()
    {
        Write("a.png");
        await _list.OpenAsync(CancellationToken.None);
        Assert.Equal(["a.png"], Names);

        string b = Write("b.png");
        await UntilAsync(() => Names.Length == 2);
        File.Move(b, Path.Combine(_dir, "c.png"));
        await UntilAsync(() => Names.Contains("c.png") && !Names.Contains("b.png"));
        File.Move(Path.Combine(_dir, "a.png"), Path.Combine(_dir, "a.txt"));   // renamed to no picture: gone from the list
        await UntilAsync(() => Names.Length == 1);

        // Every word of those heard before the text file's count is taken: a picture written last is the mark that they are.
        string mark = Write("mark.png");
        await UntilAsync(() => Names.Contains("mark.png"));
        await UntilAsync(() => _list.TakeWritten(mark));
        int before = Volatile.Read(ref _changed);
        Write("notes.txt");
        File.Delete(mark);
        await UntilAsync(() => !Names.Contains("mark.png"));
        Assert.Equal(before + 1, Volatile.Read(ref _changed));   // the picture's alone
    }

    /// <summary>A picture written again is told of once, for the pane to read its preview afresh.</summary>
    [Fact]
    public async Task AWrittenPicture_IsToldOfOnce()
    {
        string a = Write("a.png"), b = Write("b.png");
        await _list.OpenAsync(CancellationToken.None);
        Assert.False(_list.TakeWritten(a));

        Write("a.png", "another picture");
        await UntilAsync(() => _list.Pictures.Single(p => p.Path == a).Size == "another picture".Length);
        bool told = false;
        await UntilAsync(() => told |= _list.TakeWritten(a));
        Assert.False(_list.TakeWritten(b));
    }

    [Fact]
    public async Task Closed_ItSaysNothingMore()
    {
        await _list.OpenAsync(CancellationToken.None);
        _list.Dispose();
        Write("a.png");
        _time.Advance(PictureFolderList.Gather);
        await _list.ReadAsync(CancellationToken.None);
        Assert.Empty(_list.Pictures);
        Assert.Equal(0, Volatile.Read(ref _changed));
    }
}

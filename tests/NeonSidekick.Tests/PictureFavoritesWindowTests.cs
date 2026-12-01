using NeonSidekick.Computers;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Images;
using NeonSidekick.Viewer;

namespace NeonSidekick.Tests;

/// <summary>
/// Favorites in the picture windows (2026-11-29, the picture favorites plan's phase 2): F and not Ctrl+F, a held F, the live window, a Del
/// refused on a favorite, the ★ in titles and captions, the menu's ★ Favorite and Categories rows, and the hooks they run.
/// </summary>
public sealed class PictureFavoritesWindowTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    // This system's spelling (2026-12-01, the Mac CI leg: a Mac read "D:\p\a.png" as one file name, and the title showed it whole).
    private static readonly string P = OperatingSystem.IsWindows() ? @"D:\p" : "/p";
    private static readonly string A = Path.Combine(P, "a.png");
    private static readonly string B = Path.Combine(P, "b.png");

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-favwin-" + Guid.NewGuid().ToString("N"));
    private readonly string _profile;
    private readonly string _pictures;
    private readonly IDisposable _cache = ConfigCache.Scope();
    private readonly Func<string?>? _savedProfile = PictureMenu.FavoritesProfile;
    private readonly Action<string, bool>? _savedReported = PictureMenu.Reported;
    private readonly List<(string Line, bool Error)> _reported = [];

    public PictureFavoritesWindowTests()
    {
        _profile = Path.Combine(_dir, "profiles", "default");
        _pictures = Path.Combine(_dir, "pictures");
        Directory.CreateDirectory(_profile);
        Directory.CreateDirectory(_pictures);
        PictureMenu.FavoritesProfile = () => _profile;
        PictureMenu.Reported = (line, error) => _reported.Add((line, error));
    }

    public void Dispose()
    {
        PictureFavorites.WaitForFills(TimeSpan.FromSeconds(20));   // a mark's fingerprint fill may still be writing in the folder
        PictureMenu.FavoritesProfile = _savedProfile;
        PictureMenu.Reported = _savedReported;
        _cache.Dispose();
        Junction.DeleteTree(_dir);
    }

    private string Picture(string name)
    {
        string path = Path.Combine(_pictures, name);
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47]);
        return path;
    }

    // ── Keys ──

    [Fact]
    public void F_IsAFavorite_ButCtrlF_StaysTheChats()
    {
        Assert.Equal(ViewerAction.ToggleFavorite, ViewerState.ActionFor(ViewerState.VkF, fullScreen: false));
        Assert.Equal(ViewerAction.None, ViewerState.ActionFor(ViewerState.VkF, fullScreen: false, control: true));
        Assert.Equal(ViewerAction.None, ViewerState.ActionFor(ViewerState.VkF, fullScreen: false, shift: true));
        Assert.Equal(ThumbsAction.ToggleFavorite, ThumbsState.ActionFor(ThumbsState.VkF, control: false, shift: false, fullScreen: false));
        Assert.Equal(ThumbsAction.None, ThumbsState.ActionFor(ThumbsState.VkF, control: true, shift: false, fullScreen: false));
    }

    [Fact]
    public void TheLiveWindow_DropsF()
    {
        Assert.Equal(ViewerAction.None, LiveViewState.Filter(ViewerAction.ToggleFavorite));
    }

    [Fact]
    public void OnAMac_F_IsAFavorite_CtrlF_IsNot_AndCtrlCmdF_StaysFullScreen()
    {
        const ushort KeyF = 3;   // kVK_ANSI_F
        Assert.Equal(ViewerAction.ToggleFavorite, MacKeys.ViewerAction(KeyF, 0, fullScreen: false, slideShow: false));
        Assert.Equal(ViewerAction.None, MacKeys.ViewerAction(KeyF, MacKeys.ControlFlag, fullScreen: false, slideShow: false));
        Assert.Equal(ViewerAction.ToggleFullScreen, MacKeys.ViewerAction(KeyF, MacKeys.ControlFlag | MacKeys.CommandFlag, fullScreen: false, slideShow: false));
        Assert.Equal(ThumbsAction.ToggleFavorite, MacKeys.ThumbsAction(KeyF, 0, fullScreen: false));
        Assert.Equal(ThumbsAction.None, MacKeys.ThumbsAction(KeyF, MacKeys.ControlFlag, fullScreen: false));
    }

    // ── A Del on a favorite ──

    [Fact]
    public void TheViewer_RefusesADel_OnAFavorite_AndSaysWhy()
    {
        var state = new ViewerState { IsFavorite = p => p.EndsWith("b.png", StringComparison.Ordinal) };
        state.Reset(P, [new(A, T0), new(B, T0.AddMinutes(1))]);

        Assert.Equal(B, state.Current);
        Assert.Null(state.PressDelete(0));
        Assert.Null(state.PressDelete(10));   // a second Del deletes nothing either
        Assert.False(state.DeleteArmed);
        Assert.True(state.DeleteRefused);
        string title = state.Title();
        Assert.StartsWith(FavoritesText.Star + " b.png", title);
        Assert.EndsWith(FavoritesText.DeleteRefused, title);

        Assert.True(state.Disarm());   // any other key drops the hint
        Assert.False(state.DeleteRefused);
        Assert.EndsWith(ViewerText.AppTitle, state.Title());
    }

    [Fact]
    public void TheThumbnails_RefuseADel_OnAFavorite_AndStarTheTitle()
    {
        var state = new ThumbsState { IsFavorite = p => p.EndsWith("a.png", StringComparison.Ordinal) };
        state.Reset(P, [new(A, T0), new(B, T0.AddMinutes(1))]);
        state.SelectIndex(0);

        Assert.Null(state.PressDelete(0));
        Assert.Null(state.PressDelete(10));
        Assert.True(state.DeleteRefused);
        Assert.StartsWith(FavoritesText.Star + " a.png", state.Title());

        state.SelectIndex(1);
        Assert.Null(state.PressDelete(20));
        Assert.True(state.DeleteArmed);   // not a favorite: armed as before
        Assert.Equal(B, state.PressDelete(30));
    }

    /// <summary>Review #32: while the favorites can't be read, a Del is refused on any picture, with the unsure hint; review #16: a reset drops it.</summary>
    [Fact]
    public void TheWindows_RefuseADel_WhileUnsure_AndAResetDropsIt()
    {
        var viewer = new ViewerState { Protects = _ => FavoriteGuard.Unsure };
        viewer.Reset(P, [new(A, T0)]);
        Assert.Null(viewer.PressDelete(0));
        Assert.Null(viewer.PressDelete(10));
        Assert.True(viewer.DeleteRefused);
        Assert.True(viewer.DeleteRefusedUnsure);
        Assert.EndsWith(FavoritesText.DeleteUnsure, viewer.Title());
        viewer.Reset(P, [new(A, T0)]);
        Assert.False(viewer.DeleteRefused);

        var thumbs = new ThumbsState { Protects = _ => FavoriteGuard.Unsure };
        thumbs.Reset(P, [new(A, T0)]);
        thumbs.SelectIndex(0);
        Assert.Null(thumbs.PressDelete(0));
        Assert.True(thumbs.DeleteRefusedUnsure);
        Assert.EndsWith(FavoritesText.DeleteUnsure, thumbs.Title());
        thumbs.Reset(P, [new(A, T0)]);
        thumbs.SelectIndex(0);
        Assert.False(thumbs.DeleteRefused);
    }

    [Fact]
    public void ACaption_WearsAStar_OnAFavorite()
    {
        Assert.Equal("★ cat.png", ThumbsText.Caption("cat.png", favorite: true));
        Assert.Equal("cat.png", ThumbsText.Caption("cat.png", favorite: false));
    }

    // ── The menu's rows ──

    [Fact]
    public void WithNoStore_TheMenuIsAsItWas()
    {
        var rows = PictureMenu.Build(thumbs: true, A, "beside the original");
        Assert.DoesNotContain(rows, r => r.Label == FavoritesText.MenuFavorite || r.Label == FavoritesText.MenuCategories);
        Assert.DoesNotContain(rows, r => r.Checkable);
    }

    [Fact]
    public void TheMenu_ChecksAFavorite_AndItsCategories_BeforeDelete()
    {
        var mark = new FavoriteMark(true, false, true, [("pets", true), ("art", false)]);
        var rows = PictureMenu.Build(thumbs: false, A, "beside the original", favorite: mark);

        int star = rows.ToList().FindIndex(r => r.Label == FavoritesText.MenuFavorite);
        int delete = rows.ToList().FindIndex(r => r.Label == PictureMenuText.Delete);
        Assert.InRange(star, 1, delete - 1);
        Assert.True(rows[star].Checked);
        Assert.Equal((int)PictureCommand.ToggleFavorite, rows[star].Command);

        var categories = rows[star + 1];
        Assert.Equal(FavoritesText.MenuCategories, categories.Label);
        Assert.Equal(["pets", "art"], categories.Children!.Select(c => c.Label));
        Assert.Equal([true, false], categories.Children!.Select(c => c.Checked == true));
        Assert.Equal([PictureMenu.CategoryCommandBase, PictureMenu.CategoryCommandBase + 1], categories.Children!.Select(c => c.Command));
    }

    [Fact]
    public void NoCategories_TooMany_AndATemporaryCopy_AreGreyed()
    {
        var none = PictureMenu.FavoriteRows(new FavoriteMark(false, false, true, []));
        Assert.Equal(FavoritesText.MenuNoCategories, Assert.Single(none[1].Children!).Label);
        Assert.False(none[1].Children![0].Enabled);

        var many = PictureMenu.FavoriteRows(new FavoriteMark(false, false, true, Enumerable.Range(0, 25).Select(i => ("c" + i, false)).ToList()));
        Assert.Equal(FavoritesText.MenuMaxCategories + 1, many[1].Children!.Count);
        Assert.Equal(FavoritesText.MenuMoreCategories(5), many[1].Children![^1].Label);
        Assert.False(many[1].Children![^1].Enabled);

        var temporary = PictureMenu.FavoriteRows(new FavoriteMark(false, true, true, [("pets", false)]));
        Assert.Equal(FavoritesText.MenuTemporary, temporary[0].Label);
        Assert.False(temporary[0].Enabled);
        Assert.False(temporary[1].Children![0].Enabled);

        // #53: a store that can't be written says so (not "save the picture first"), and a favorite's mark still shows.
        var unwritable = PictureMenu.FavoriteRows(new FavoriteMark(true, false, false, [("pets", true)]));
        Assert.Equal(FavoritesText.MenuUnwritable, unwritable[0].Label);
        Assert.False(unwritable[0].Enabled);
        Assert.True(unwritable[0].Checked);
        Assert.False(unwritable[1].Children![0].Enabled);
    }

    [Fact]
    public void ACategoryRowsCommand_NamesItsCategory_OnlyInTheList()
    {
        IReadOnlyList<string> categories = ["pets", "art"];
        Assert.Equal("art", PictureMenu.CategoryOf(PictureMenu.CategoryCommandBase + 1, categories));
        Assert.Null(PictureMenu.CategoryOf(PictureMenu.CategoryCommandBase + 2, categories));
        Assert.Null(PictureMenu.CategoryOf((int)PictureCommand.Delete, categories));
        Assert.Null(PictureMenu.CategoryOf(PictureMenu.CategoryCommandBase, null));
    }

    // ── The hooks ──

    [Fact]
    public void ToggleFavorite_MarksAndUnmarks_AndTellsTheChat()
    {
        string cat = Picture("cat.png");

        Assert.True(PictureMenu.ToggleFavorite(cat));
        Assert.True(PictureMenu.IsFavorite(cat));
        Assert.True(PictureMenu.RunFileAction(cat, PictureCommand.ToggleFavorite));
        Assert.False(PictureMenu.IsFavorite(cat));
        Assert.Equal([FavoritesText.Marked("cat.png"), FavoritesText.Unmarked("cat.png")], _reported.Select(r => r.Line));
    }

    [Fact]
    public async Task AMarkInAPrivateConversation_SaysItOutlivesIt()
    {
        // Review #88 (2026-11-29): the windows' marks and tags say so as the chat's do; an unmark or untag doesn't.
        string cat = Picture("cat.png");
        new PictureFavorites(_profile).AddCategory("pets");
        var saved = PictureMenu.IsPrivate;
        PictureMenu.IsPrivate = () => true;
        try
        {
            PictureMenu.ToggleFavorite(cat);
            PictureMenu.ToggleFavorite(cat);
            PictureMenu.ToggleCategory(cat, "pets");
        }
        finally
        {
            PictureMenu.IsPrivate = saved;
        }

        await new PictureFavorites(_profile).FillLater().WaitAsync(TimeSpan.FromSeconds(20));   // the marks' fill done before the folder goes
        Assert.Equal(
            [FavoritesText.Marked("cat.png") + " " + FavoritesText.PrivateMarkNote, FavoritesText.Unmarked("cat.png"), FavoritesText.Tagged("cat.png", "pets") + " " + FavoritesText.PrivateMarkNote],
            _reported.Select(r => r.Line));
    }

    [Fact]
    public void ATemporaryCopy_IsNeverMarked()
    {
        string temp = Path.Combine(App.ChatScreen.PictureTempFolder, "neon-favwin-" + Guid.NewGuid().ToString("N") + ".png");
        Assert.False(PictureMenu.Markable(temp));
        Assert.False(PictureMenu.ToggleFavorite(temp));
        Assert.Equal(FavoritesText.TemporaryCopy(Path.GetFileName(temp)), Assert.Single(_reported).Line);
        Assert.True(PictureMenu.Markable(Path.Combine(_pictures, "cat.png")));
    }

    /// <summary>A category deleted after the menu opened is said, never made again by the click (gap review G34).</summary>
    [Fact]
    public void ACategoryRow_TagsAndUntags_AndAGoneCategoryIsSaid()
    {
        string cat = Picture("cat.png");
        var store = new PictureFavorites(_profile);
        store.AddCategory("pets");
        var rows = PictureMenu.BuildNow(thumbs: false, cat, out var categories);
        Assert.Equal(["pets"], categories);
        Assert.Contains(rows, r => r.Label == FavoritesText.MenuFavorite && r.Checked == false);

        Assert.True(PictureMenu.RunFileAction(cat, (PictureCommand)PictureMenu.CategoryCommandBase, categories));
        Assert.Equal(["pets"], store.Snapshot().CategoriesOf(cat));
        Assert.True(PictureMenu.RunFileAction(cat, (PictureCommand)PictureMenu.CategoryCommandBase, categories));
        Assert.Empty(store.Snapshot().CategoriesOf(cat));
        Assert.True(store.Snapshot().IsFavorite(cat));   // untagged, still a favorite

        store.DeleteCategory("pets");
        PictureMenu.RunFileAction(cat, (PictureCommand)PictureMenu.CategoryCommandBase, categories);
        Assert.Empty(store.Snapshot().Categories);
        Assert.Equal(FavoritesText.CategoryGone("pets"), _reported[^1].Line);
        Assert.True(_reported[^1].Error);
    }

    [Fact]
    public void TheMenusDelete_RefusesAFavorite_AndKeepsTheFile()
    {
        string cat = Picture("cat.png");
        PictureMenu.ToggleFavorite(cat);

        Assert.False(PictureMenu.Delete(cat));
        Assert.True(File.Exists(cat));
        Assert.Equal(FavoritesText.DeleteRefusedLine("cat.png"), _reported[^1].Line);
    }

    [Fact]
    public void WithNoProfile_NothingIsAFavorite_AndFDoesNothing()
    {
        PictureMenu.FavoritesProfile = null;
        string cat = Picture("cat.png");
        Assert.False(PictureMenu.ToggleFavorite(cat));
        Assert.False(PictureMenu.IsFavorite(cat));
        Assert.Same(FavoritesSnapshot.Empty, PictureMenu.SnapshotNow());
        Assert.Empty(_reported);
    }
}

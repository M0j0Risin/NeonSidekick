using NeonSidekick.Computers;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The favorites store (2026-11-29, the picture favorites plan's phase 1): marks, categories, notes, orders, the relative form under the
/// profile, the case rule, a broken, newer or hand-edited file, the snapshot and <see cref="PictureFavorites.Changed"/>.
/// </summary>
public sealed class PictureFavoritesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-favs-" + Guid.NewGuid().ToString("N"));
    private readonly string _profile;
    private readonly string _pictures;
    private readonly IDisposable _cache = ConfigCache.Scope();

    public PictureFavoritesTests()
    {
        _profile = Path.Combine(_dir, "profiles", "default");
        _pictures = Path.Combine(_dir, "pictures");
        Directory.CreateDirectory(_profile);
        Directory.CreateDirectory(_pictures);
    }

    public void Dispose()
    {
        _cache.Dispose();
        Junction.DeleteTree(_dir);
    }

    private PictureFavorites Store(ManualTimeProvider? time = null) => new(_profile, time);

    private string Picture(string name, string? folder = null)
    {
        string path = Path.Combine(folder ?? _pictures, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, (byte)name.Length]);
        return path;
    }

    [Fact]
    public void Toggle_MarksThenUnmarks_AndTheSnapshotFollows()
    {
        var store = Store();
        string cat = Picture("cat.png");

        Assert.Equal(FavoriteOutcome.Done, store.Toggle(cat, out bool on));
        Assert.True(on);
        Assert.True(store.Snapshot().IsFavorite(cat));
        Assert.Equal(FavoriteOutcome.Done, store.Toggle(cat, out on));
        Assert.False(on);
        Assert.False(store.Snapshot().IsFavorite(cat));
        Assert.True(File.Exists(cat));   // never the file itself
    }

    [Fact]
    public void Add_RefusesWhatIsNoPicture_OrIsGone()
    {
        var store = Store();
        string text = Path.Combine(_pictures, "notes.txt");
        File.WriteAllText(text, "x");

        Assert.Equal(FavoriteOutcome.NotAPicture, store.Add(text, null, out _));
        Assert.Equal(FavoriteOutcome.Missing, store.Add(Path.Combine(_pictures, "gone.png"), null, out _));
        Assert.Empty(store.Snapshot().Items);
    }

    [Fact]
    public void Categories_AddRenameMergeDelete_RetagEveryFavorite()
    {
        var store = Store();
        string cat = Picture("cat.png");
        string dog = Picture("dog.png");
        Assert.Equal(FavoriteOutcome.Done, store.AddCategory("pets"));
        Assert.Equal(FavoriteOutcome.Duplicate, store.AddCategory("PETS"));
        Assert.Equal(FavoriteOutcome.Done, store.AddCategory("animals"));
        Assert.Equal(FavoriteOutcome.Done, store.Add(cat, "pets", out _));
        Assert.Equal(FavoriteOutcome.Done, store.Add(dog, "animals", out _));
        Assert.Equal(FavoriteOutcome.Unchanged, store.Add(cat, "Pets", out _));

        Assert.Equal(FavoriteOutcome.Done, store.RenameCategory("pets", "Pets"));   // a change of case is a rename
        Assert.Equal(["Pets"], store.Snapshot().CategoriesOf(cat));
        Assert.Equal(FavoriteOutcome.Duplicate, store.RenameCategory("Pets", "animals"));

        Assert.Equal(FavoriteOutcome.Done, store.MergeCategory("Pets", "animals"));
        var snapshot = store.Snapshot();
        Assert.Equal(["animals"], snapshot.Categories.Select(c => c.Name));
        Assert.Equal([dog, cat], snapshot.Set("animals")!.Select(i => i.FullPath));   // animals' own first, then the merged ones

        Assert.Equal(FavoriteOutcome.Done, store.DeleteCategory("animals"));
        snapshot = store.Snapshot();
        Assert.Empty(snapshot.Categories);
        Assert.Equal(2, snapshot.Count);   // they stay favorites, in no category
        Assert.Equal(2, snapshot.Untagged().Count);
        Assert.Null(snapshot.Set("animals"));
    }

    [Theory]
    [InlineData("", FavoriteOutcome.BadName)]
    [InlineData("   ", FavoriteOutcome.BadName)]
    [InlineData("a\tb", FavoriteOutcome.BadName)]
    [InlineData("all", FavoriteOutcome.ReservedName)]
    [InlineData("Last", FavoriteOutcome.ReservedName)]
    [InlineData("categories", FavoriteOutcome.ReservedName)]
    [InlineData("12345678901234567890123456789012345678901", FavoriteOutcome.BadName)]
    public void ACategoryName_IsRefused(string name, FavoriteOutcome outcome)
    {
        Assert.Equal(outcome, Store().AddCategory(name));
        Assert.Equal(FavoriteOutcome.Done, Store().AddCategory("1234567890123456789012345678901234567890"));   // 40 is fine
    }

    /// <summary>A menu row's category deleted since the menu opened is never made again by the click (gap review G34).</summary>
    [Fact]
    public void SetCategory_OnACategoryGone_IsNotFound_AndMakesNothing()
    {
        var store = Store();
        string cat = Picture("cat.png");

        Assert.Equal(FavoriteOutcome.CategoryNotFound, store.SetCategory(cat, "pets", on: true));
        Assert.Empty(store.Snapshot().Categories);
        Assert.False(store.Snapshot().IsFavorite(cat));

        store.AddCategory("pets");
        Assert.Equal(FavoriteOutcome.Done, store.SetCategory(cat, "pets", on: true));   // on marks it a favorite
        Assert.Equal(FavoriteOutcome.Done, store.SetCategory(cat, "pets", on: false));
        Assert.True(store.Snapshot().IsFavorite(cat));   // off leaves it one
    }

    [Fact]
    public void ACategorysOrder_IsKept_AndMoved()
    {
        var store = Store();
        store.AddCategory("pets");
        string a = Picture("a.png");
        string b = Picture("b.png");
        string c = Picture("c.png");
        foreach (string p in new[] { a, b, c })
        {
            store.Add(p, "pets", out _);
        }

        string idC = store.Snapshot().Find(c)!.Id;
        Assert.Equal(FavoriteOutcome.Done, store.MoveInCategory("pets", idC, int.MinValue));
        Assert.Equal([c, a, b], store.Snapshot().Set("pets")!.Select(i => i.FullPath));
        Assert.Equal(FavoriteOutcome.Unchanged, store.MoveInCategory("pets", idC, -1));

        store.AddCategory("zoo");
        Assert.Equal(FavoriteOutcome.Done, store.MoveCategory("zoo", -1));
        Assert.Equal(["zoo", "pets"], store.Snapshot().Categories.Select(x => x.Name));
    }

    [Fact]
    public void Notes_AreOneLine_AndCut()
    {
        var store = Store();
        string cat = Picture("cat.png");
        store.Add(cat, null, out var favorite);

        Assert.Equal(FavoriteOutcome.Done, store.SetNote(favorite!.Id, "Biscuit,\r\nour beagle"));
        Assert.Equal("Biscuit, our beagle", store.Snapshot().Find(cat)!.Favorite.Note);
        Assert.Equal(FavoriteOutcome.Done, store.SetNote(favorite.Id, "  "));
        Assert.Null(store.Snapshot().Find(cat)!.Favorite.Note);
        Assert.Equal(PictureFavorites.MaxNote, PictureFavorites.CleanNote(new string('x', 300))!.Length);
    }

    /// <summary>A path under the profile is kept relative, so the profile's folder can move (a rename) and the favorite still finds it.</summary>
    [Fact]
    public void APathUnderTheProfile_IsKeptRelative_AndSurvivesAMove()
    {
        string picture = Picture("shot.png", Path.Combine(_profile, "images", "screen"));
        Store().Add(picture, null, out _);

        string json = File.ReadAllText(Store().FilePath);
        Assert.Contains("\"path\": \"images/screen/shot.png\"", json);
        Assert.Contains("\"base\": \"profile\"", json);

        string moved = Path.Combine(_dir, "profiles", "renamed");
        Directory.Move(_profile, moved);
        var snapshot = new PictureFavorites(moved).Snapshot();
        Assert.Equal(Path.Combine(moved, "images", "screen", "shot.png"), Assert.Single(snapshot.Items).FullPath);
    }

    [Fact]
    public void ACaseTwin_MatchesOnACaseBlindFolder_AndNotOnASensitiveOne()
    {
        string cat = Picture("cat.png");
        string twin = Path.Combine(_pictures, "CAT.png");

        using (CaseRule.Override(_ => false))
        {
            var store = Store();
            store.Add(cat, null, out _);
            Assert.True(store.Snapshot().IsFavorite(twin));
            store.Remove(store.Snapshot().Find(cat)!.Id);
        }

        using (CaseRule.Override(_ => true))
        {
            var store = Store();
            store.Add(cat, null, out _);
            Assert.False(store.Snapshot().IsFavorite(twin));
            Assert.True(store.Snapshot().IsFavorite(cat));
        }
    }

    [Fact]
    public void Repoint_FollowsAReplacedFile_KeepingItsTags()
    {
        var store = Store();
        store.AddCategory("pets");
        string png = Picture("cat.png");
        string jpg = Picture("cat.jpg");
        store.Add(png, "pets", out _);

        Assert.Equal(FavoriteOutcome.Done, store.Repoint(png, jpg));
        var snapshot = store.Snapshot();
        Assert.False(snapshot.IsFavorite(png));
        Assert.Equal(["pets"], snapshot.CategoriesOf(jpg));
        Assert.Equal(FavoriteOutcome.NotFound, store.Repoint(png, jpg));
    }

    [Fact]
    public void RemoveMissing_UnmarksOnlyTheGoneOnes()
    {
        var store = Store();
        string kept = Picture("kept.png");
        string gone = Picture("gone.png");
        store.Add(kept, null, out _);
        store.Add(gone, null, out _);
        File.Delete(gone);

        Assert.Equal(FavoriteOutcome.Done, store.RemoveMissing(p => !File.Exists(p), out int removed));
        Assert.Equal(1, removed);
        Assert.Equal(kept, Assert.Single(store.Snapshot().Items).FullPath);
    }

    [Fact]
    public void KeepOne_FoldsTheOthersTagsAndNote_AndUnmarksThem()
    {
        var store = Store();
        store.AddCategory("pets");
        store.AddCategory("best");
        string a = Picture("a.png");
        string b = Picture("b.png");
        store.Add(a, "pets", out var first);
        store.Add(b, "best", out var second);
        store.SetNote(second!.Id, "the good one");

        Assert.Equal(FavoriteOutcome.Done, store.KeepOne(first!.Id, [second.Id]));
        var item = Assert.Single(store.Snapshot().Items);
        Assert.Equal(["pets", "best"], store.Snapshot().CategoriesOf(a));
        Assert.Equal("the good one", item.Favorite.Note);
        Assert.True(File.Exists(b));
    }

    [Fact]
    public void Fingerprints_AreFilled_AndMatchTheBytes()
    {
        var store = Store();
        string cat = Picture("cat.png");
        store.Add(cat, null, out _);
        Assert.Null(store.Snapshot().Items[0].Favorite.Fingerprint);

        Assert.Equal(1, store.FillFingerprints(CancellationToken.None));
        var favorite = store.Snapshot().Items[0].Favorite;
        Assert.Equal(new FileInfo(cat).Length, favorite.Size);
        Assert.Equal(PictureFavorites.Fingerprint(cat)!.Value.Hash, favorite.Fingerprint);
        Assert.Equal(64, favorite.Fingerprint!.Length);
        Assert.Equal(0, store.FillFingerprints(CancellationToken.None));
    }

    [Fact]
    public void ANewerFile_IsLeftAlone_AndRefusesWrites()
    {
        var store = Store();
        Directory.CreateDirectory(Path.GetDirectoryName(store.FilePath)!);
        File.WriteAllText(store.FilePath, "{\"version\": 99, \"categories\": [], \"favorites\": []}");

        Assert.Equal(FavoriteOutcome.Newer, store.AddCategory("pets"));
        Assert.False(store.Snapshot().Writable);
        Assert.Contains("99", File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void ABrokenFile_IsMovedAside_AtTheNextSave()
    {
        var store = Store();
        Directory.CreateDirectory(Path.GetDirectoryName(store.FilePath)!);
        File.WriteAllText(store.FilePath, "{ not json");

        Assert.Empty(store.Snapshot().Items);
        Assert.Equal(FavoriteOutcome.Done, store.AddCategory("pets"));
        Assert.True(File.Exists(store.FilePath + ".bad"));
        Assert.Equal(["pets"], store.Snapshot().Categories.Select(c => c.Name));
    }

    /// <summary>A hand edit is seen at the next read (the file's stamp), its bad entries dropped and its tags spelled as their category.</summary>
    [Fact]
    public void AHandEdit_IsSeen_AndMadeSound()
    {
        var store = Store();
        string cat = Picture("cat.png");
        store.AddCategory("pets");
        store.Add(cat, "pets", out _);
        Assert.Single(store.Snapshot().Items);

        string json = File.ReadAllText(store.FilePath).Replace("\"pets\"", "\"PETS\"", StringComparison.Ordinal);
        json = json.Replace("\"favorites\": [", "\"favorites\": [{\"id\": \"\", \"path\": \"x\"}, ", StringComparison.Ordinal);
        File.WriteAllText(store.FilePath, json);
        File.SetLastWriteTimeUtc(store.FilePath, DateTime.UtcNow.AddMinutes(1));

        var snapshot = store.Snapshot();
        Assert.Single(snapshot.Items);
        Assert.Equal(["PETS"], snapshot.CategoriesOf(cat));
    }

    [Fact]
    public void Changed_IsRaised_AfterASave_AndNotForNothing()
    {
        var store = Store();
        var raised = new List<string>();
        void Seen(string path) => raised.Add(path);
        PictureFavorites.Changed += Seen;
        try
        {
            store.AddCategory("pets");
            store.AddCategory("pets");   // a duplicate writes nothing
        }
        finally
        {
            PictureFavorites.Changed -= Seen;
        }

        Assert.Equal([store.FilePath], raised);
    }

    [Fact]
    public void TheCaps_AreKept()
    {
        var store = Store();
        for (int i = 0; i < PictureFavorites.MaxCategories; i++)
        {
            Assert.Equal(FavoriteOutcome.Done, store.AddCategory("c" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        Assert.Equal(FavoriteOutcome.TooManyCategories, store.AddCategory("one more"));
    }
}

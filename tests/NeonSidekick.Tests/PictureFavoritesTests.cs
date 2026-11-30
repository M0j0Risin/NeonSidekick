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
        PictureFavorites.WaitForFills(TimeSpan.FromSeconds(20));   // a mark's fingerprint fill may still be writing in the folder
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

        var goneIds = store.Snapshot().Items.Where(i => !File.Exists(i.FullPath)).Select(i => i.Id).ToHashSet();

        Assert.Equal(FavoriteOutcome.Done, store.RemoveMissing(goneIds, out int removed));
        Assert.Equal(1, removed);
        Assert.Equal(kept, Assert.Single(store.Snapshot().Items).FullPath);
        Assert.Equal(FavoriteOutcome.Unchanged, store.RemoveMissing(goneIds, out removed));   // by id: gone already
        Assert.Equal(0, removed);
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
    public void ABrokenFile_RefusesChanges_AndIsLeftAlone()
    {
        // 2026-11-29, review #59: a hand edit gone wrong is never moved aside behind an empty list; the user fixes it.
        var store = Store();
        Directory.CreateDirectory(Path.GetDirectoryName(store.FilePath)!);
        File.WriteAllText(store.FilePath, "{ not json");

        var snapshot = store.Snapshot();
        Assert.Empty(snapshot.Items);
        Assert.False(snapshot.Sure);
        Assert.False(snapshot.Writable);
        Assert.Equal(FavoriteOutcome.Broken, store.AddCategory("pets"));
        Assert.Equal(FavoriteOutcome.Broken, store.Toggle(Picture("cat.png"), out _));
        Assert.False(File.Exists(store.FilePath + ".bad"));
        Assert.Equal("{ not json", File.ReadAllText(store.FilePath));
        Assert.Equal(FavoritesText.BrokenError, FavoritesText.Refusal(FavoriteOutcome.Broken, ""));
    }

    /// <summary>Review #58: an unreadable file (held by another program) isn't cached, so the favorites come back once it is free.</summary>
    [Fact]
    public void AnUnreadableFile_IsNotCached()
    {
        var store = Store();
        string cat = Picture("cat.png");
        store.Add(cat, null, out _);

        using (new FileStream(store.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var locked = store.Snapshot();
            Assert.Empty(locked.Items);
            Assert.False(locked.Sure);
            Assert.True(locked.Protects(Picture("other.png")));
            Assert.Equal(FavoriteGuard.Unsure, locked.Guard(cat));
        }

        var free = store.Snapshot();
        Assert.True(free.Sure);
        Assert.True(free.IsFavorite(cat));
        Assert.Equal(FavoriteGuard.None, free.Guard(Picture("other.png")));
    }

    /// <summary>Review #8: a repoint onto a file that is a favorite already folds the old entry into it: categories merged, old id out of the orders.</summary>
    [Fact]
    public void Repoint_OntoAFavorite_FoldsTheOldEntryIn()
    {
        var store = Store();
        store.AddCategory("pets");
        store.AddCategory("best");
        string from = Picture("a.png");
        string to = Picture("b.png");
        store.Add(from, "pets", out var old);
        store.SetNote(old!.Id, "the old note");
        store.Add(to, "best", out var target);

        Assert.Equal(FavoriteOutcome.Done, store.Repoint(from, to));

        var snapshot = store.Snapshot();
        var kept = Assert.Single(snapshot.Items);
        Assert.Equal(target!.Id, kept.Id);
        Assert.Equal(["pets", "best"], snapshot.CategoriesOf(to));
        Assert.Equal("the old note", kept.Favorite.Note);
        Assert.Null(kept.Favorite.Fingerprint);
        Assert.Equal([to], snapshot.Set("pets")!.Select(i => i.FullPath));
        Assert.Equal(FavoriteOutcome.Unchanged, store.Repoint(to, to));
    }

    /// <summary>Review #103: tagging one more keeps a hand-tagged, never-ordered picture's place by date ahead of it.</summary>
    [Fact]
    public void Tagging_KeepsAnUnorderedPicturesPlace()
    {
        var time = new ManualTimeProvider();
        var store = Store(time);
        store.AddCategory("pets");
        string a = Picture("a.png");
        string b = Picture("b.png");
        store.Add(a, null, out _);
        time.Advance(TimeSpan.FromMinutes(1));
        store.Add(b, null, out _);
        // A hand edit tags a without ordering it.
        string json = File.ReadAllText(store.FilePath);
        var file = System.Text.Json.JsonSerializer.Deserialize(json, FavoritesJsonContext.Default.PictureFavoritesFile)!;
        file.Favorites[0] = file.Favorites[0] with { Categories = ["pets"] };
        File.WriteAllText(store.FilePath, System.Text.Json.JsonSerializer.Serialize(file, FavoritesJsonContext.Default.PictureFavoritesFile));
        File.SetLastWriteTimeUtc(store.FilePath, DateTime.UtcNow.AddMinutes(1));

        Assert.Equal(FavoriteOutcome.Done, store.SetCategory(b, "pets", on: true));

        Assert.Equal([a, b], store.Snapshot().Set("pets")!.Select(i => i.FullPath));
    }

    /// <summary>Review #19: a relative entry and a full spelling of the same file under the profile are one favorite.</summary>
    [Fact]
    public void ARelativeAndAFullSpelling_OfOneFile_Merge()
    {
        var store = Store();
        string inside = Picture("cat.png", Path.Combine(_profile, "images"));
        store.Add(inside, null, out _);
        string json = File.ReadAllText(store.FilePath);
        var file = System.Text.Json.JsonSerializer.Deserialize(json, FavoritesJsonContext.Default.PictureFavoritesFile)!;
        file.Favorites.Add(new PictureFavorite("second", inside.ToUpperInvariant(), [], DateTimeOffset.UnixEpoch));
        File.WriteAllText(store.FilePath, System.Text.Json.JsonSerializer.Serialize(file, FavoritesJsonContext.Default.PictureFavoritesFile));
        File.SetLastWriteTimeUtc(store.FilePath, DateTime.UtcNow.AddMinutes(1));

        using (CaseRule.Override(_ => false))
        {
            Assert.Single(store.Snapshot().Items);
        }
    }

    /// <summary>Review #3: one save and one Changed for a batch of fingerprints, not one per picture.</summary>
    [Fact]
    public void FillFingerprints_SavesOnce_ForABatch()
    {
        var store = Store();
        for (int i = 0; i < 3; i++)
        {
            store.Add(Picture($"p{i}.png"), null, out _);
        }

        int changes = 0;
        void Count(string path)
        {
            if (path == store.FilePath)
            {
                Interlocked.Increment(ref changes);
            }
        }

        PictureFavorites.Changed += Count;
        try
        {
            Assert.Equal(3, store.FillFingerprints(CancellationToken.None));
        }
        finally
        {
            PictureFavorites.Changed -= Count;
        }

        Assert.Equal(1, changes);
        Assert.All(store.Snapshot().Items, i => Assert.NotNull(i.Favorite.Fingerprint));
    }

    /// <summary>
    /// Review #3: a FillLater while one runs starts no second task, but the first goes round again, so a favorite marked meanwhile is filled.
    /// The running fill is held in its snapshot's build (its second case-rule probe; the first is the load's).
    /// </summary>
    [Fact]
    public async Task FillLater_WhileOneRuns_GoesRoundAgain()
    {
        var store = Store();
        string first = Picture("first.png");
        store.Add(first, null, out _);
        int main = Environment.CurrentManagedThreadId;
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var calls = new ThreadLocal<int>();
        Task running;
        using (CaseRule.Override(_ =>
        {
            if (Environment.CurrentManagedThreadId != main && ++calls.Value == 2 && !release.IsSet)
            {
                held.Set();
                release.Wait(TimeSpan.FromSeconds(20));
            }

            return false;
        }))
        {
            running = store.FillLater();
            Assert.True(held.Wait(TimeSpan.FromSeconds(20)));
            string second = Picture("second.png");
            store.Add(second, null, out _);
            Assert.Same(running, store.FillLater());   // no second task: the one running, which goes round again
            release.Set();
            await running.WaitAsync(TimeSpan.FromSeconds(20));
        }

        Assert.All(store.Snapshot().Items, i => Assert.NotNull(i.Favorite.Fingerprint));
        Assert.Equal(2, store.Snapshot().Count);
        calls.Dispose();
    }

    /// <summary>Review #93: a snapshot's build (its case-rule probes) doesn't hold the store's lock, so a mark meanwhile isn't held up.</summary>
    [Fact]
    public async Task ASlowSnapshotBuild_DoesNotHoldUpAMark()
    {
        var store = Store();
        store.Add(Picture("cat.png"), null, out _);
        int reader = -1;
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var calls = new ThreadLocal<int>();
        using (CaseRule.Override(_ =>
        {
            if (Environment.CurrentManagedThreadId == Volatile.Read(ref reader) && ++calls.Value == 2 && !release.IsSet)
            {
                held.Set();
                release.Wait(TimeSpan.FromSeconds(20));
            }

            return false;
        }))
        {
            var reading = Task.Run(() =>
            {
                Volatile.Write(ref reader, Environment.CurrentManagedThreadId);
                return store.Snapshot();
            });
            Assert.True(held.Wait(TimeSpan.FromSeconds(20)));
            var marking = Task.Run(() => store.Toggle(Picture("dog.png"), out _));
            bool done = await Task.WhenAny(marking, Task.Delay(TimeSpan.FromSeconds(10))) == marking;
            release.Set();
            await reading.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.True(done);
            Assert.Equal(FavoriteOutcome.Done, await marking);
        }

        calls.Dispose();
    }

    /// <summary>Review #43: a new category name may not hold a slash, a backslash or a quote; one already in the file stays.</summary>
    [Theory]
    [InlineData("cats/dogs")]
    [InlineData("a\\b")]
    [InlineData("say \"hi\"")]
    public void NameRefusal_RefusesSlashesAndQuotes(string name)
    {
        Assert.Equal(FavoriteOutcome.BadName, PictureFavorites.NameRefusal(name));
        var store = Store();
        Assert.Equal(FavoriteOutcome.BadName, store.AddCategory(name));
        Assert.Equal(FavoriteOutcome.Done, store.AddCategory("pets"));
        Assert.Equal(FavoriteOutcome.BadName, store.RenameCategory("pets", name));
    }

    [Fact]
    public void AnOldNameWithASlash_IsKept()
    {
        var store = Store();
        Directory.CreateDirectory(Path.GetDirectoryName(store.FilePath)!);
        File.WriteAllText(store.FilePath, "{\"version\": 1, \"categories\": [{\"name\": \"cats/dogs\"}], \"favorites\": []}");

        Assert.Equal(["cats/dogs"], store.Snapshot().Categories.Select(c => c.Name));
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

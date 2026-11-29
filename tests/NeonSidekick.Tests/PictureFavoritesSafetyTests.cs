using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Computers;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Viewer;

namespace NeonSidekick.Tests;

/// <summary>
/// Favorites kept safe (2026-11-29, the picture favorites plan's phase 3): a purge's listing spares a favorite and a folder holding one, the delete
/// backstop refuses one, a private end keeps them and says so, and <c>image_edit</c>'s replacing conversion carries the mark to the new file.
/// </summary>
public sealed class PictureFavoritesSafetyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-favsafe-" + Guid.NewGuid().ToString("N"));
    private readonly string _profile;
    private readonly string _root;
    private readonly IDisposable _cache = ConfigCache.Scope();

    public PictureFavoritesSafetyTests()
    {
        _profile = Path.Combine(_dir, "profiles", "default");
        _root = Path.Combine(_dir, "work");
        Directory.CreateDirectory(_profile);
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        _cache.Dispose();
        Junction.DeleteTree(_dir);
    }

    private string Put(string relative, byte[]? bytes = null)
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes ?? [1, 2, 3]);
        return path;
    }

    [Fact]
    public void APurgeListing_SparesAFavorite_AndAFolderHoldingOne()
    {
        Put("pics/a.png");
        string b = Put("pics/b.png");
        Put("pics/sub/c.png");
        string d = Put("pics/keep/deep/d.png");
        var files = new WorkingDirectory(() => _root, new ManualTimeProvider());
        var listing = files.ListPurge("pics");
        Assert.Equal(4, listing.Entries.Count);

        var spared = listing.Sparing([b, d], out int kept);
        Assert.Equal(2, kept);
        Assert.Equal(["a.png", "sub"], spared.Entries.Select(e => Path.GetFileName(e.FullPath)));
        Assert.Equal(2, spared.Files);   // a.png and sub/c.png
        Assert.Same(listing, listing.Sparing([], out int none));
        Assert.Equal(0, none);
    }

    [Fact]
    public void ThePurgeQuestion_SaysHowManyFavoritesAreKept()
    {
        Assert.EndsWith(" (1 favorite is kept)?", ChatScreen.PurgePrompt(@"D:\p", 2, 0, 8, spared: 1));
        Assert.EndsWith(" (3 favorites are kept)?", ChatScreen.PurgePrompt(@"D:\p", 2, 0, 8, spared: 3));
        Assert.DoesNotContain("favorite", ChatScreen.PurgePrompt(@"D:\p", 2, 0, 8));
    }

    [Fact]
    public void TheDeleteBackstop_RefusesAFavorite()
    {
        string cat = Put("cat.png");
        var saved = PictureDeletes.Protected;
        PictureDeletes.Protected = p => p == cat;
        try
        {
            var refused = Assert.Throws<FavoriteDeleteRefusedException>(() => PictureDeletes.Delete(cat));
            Assert.IsAssignableFrom<IOException>(refused);
            Assert.True(File.Exists(cat));
        }
        finally
        {
            PictureDeletes.Protected = saved;
        }
    }

    [Fact]
    public void APrivateEnd_KeepsItsFavorites_AndCountsThemApart()
    {
        string made = Put("made.png");
        string loved = Put("loved.png");
        var conversation = new PrivateConversation { IsFavorite = p => p == loved };
        conversation.TrackPicture(made);
        conversation.TrackPicture(loved);

        Assert.Equal((1, 0), conversation.CountFiles());   // the question asks about what will go
        Assert.Equal([made], conversation.Files);
        var result = conversation.DeleteFiles(deletePictures: true);
        Assert.Equal(1, result.Pictures);
        Assert.Equal(1, result.Favorites);
        Assert.False(File.Exists(made));
        Assert.True(File.Exists(loved));
        Assert.Equal(0, conversation.DeleteFiles(deletePictures: true).Favorites);   // off the list: a second run does nothing

        Assert.EndsWith("; 1 favorite kept)", PrivateText.DeletedLine(1, 0, [], [], favorites: 1));
        Assert.DoesNotContain("favorite", PrivateText.DeletedLine(1, 0, [], []));
    }

    [Fact]
    public async Task AReplacingConversion_CarriesTheMark_ToTheNewFile()
    {
        var settings = new AppSettingsData { ImageEditMode = "overwrite-original" };
        var store = new PictureFavorites(_profile);
        store.AddCategory("pets");
        string bmp = Put("p/cat.bmp", NeonSidekick.App.SmokeChecks.SolidBmp(40, 20));
        Assert.Equal(FavoriteOutcome.Done, store.Add(bmp, "pets", out _));
        var files = new WorkingDirectory(() => _root, new ManualTimeProvider());
        var edit = ChatScreen.ImageTools(files, () => settings, favorites: () => store).Single(t => t.Name == ImageEditTool.ToolName);

        await edit.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object?> { ["path"] = "p/cat.bmp", ["format"] = "png" }));

        string png = Path.Combine(_root, "p", "cat.png");
        Assert.True(File.Exists(png));
        Assert.False(File.Exists(bmp));
        var snapshot = store.Snapshot();
        Assert.False(snapshot.IsFavorite(bmp));
        Assert.Equal(["pets"], snapshot.CategoriesOf(png));
    }
}

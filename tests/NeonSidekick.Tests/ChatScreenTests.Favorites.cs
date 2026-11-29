using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Favorites;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The picture favorites at the screen (2026-11-29, the picture favorites plan): a purge spares them; attach puts a set on the line, list prints it.</summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task APurge_SparesAFavorite_AndAFolderHoldingOne_AndSaysSo()
    {
        _settings.Update(d => d.TtsOutput = false);
        var bin = new FakeRecycleBin();
        _recycleBin = bin;
        TwoPhotos(CameraImagesDir);   // a.jpg, sub/b.jpg
        string loved = Path.Combine(CameraImagesDir, "a.jpg");
        File.Move(loved, Path.ChangeExtension(loved, ".png"));
        loved = Path.ChangeExtension(loved, ".png");
        File.WriteAllText(Path.Combine(CameraImagesDir, "c.jpg"), "1");
        Assert.Equal(FavoriteOutcome.Done, new PictureFavorites(_settings.ProfileDirectory).Add(loved, null, out _));
        PushLine("/camera purge");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.PurgePrompt(CameraImagesDir, 2, 1, 4, toBin: true, spared: 1), output);
        Assert.Equal([Path.Combine(CameraImagesDir, "c.jpg"), Path.Combine(CameraImagesDir, "sub")], bin.Moved);
        Assert.True(File.Exists(loved));
    }

    [Fact]
    public async Task APurge_OfOnlyFavorites_AsksNothing()
    {
        _settings.Update(d => d.TtsOutput = false);
        Directory.CreateDirectory(CameraImagesDir);
        string loved = Path.Combine(CameraImagesDir, "a.png");
        File.WriteAllBytes(loved, [1]);
        new PictureFavorites(_settings.ProfileDirectory).Add(loved, null, out _);
        PushLine("/camera purge");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.PurgeAllFavoritesNotice(CameraImagesDir, 1), output);
        Assert.True(File.Exists(loved));
    }

    // Two favorites in "pets", real pictures, under the profile's images folder.
    private (string A, string B) TwoPets()
    {
        string folder = Path.Combine(_settings.ProfileImagesDirectory, "pets");
        Directory.CreateDirectory(folder);
        string a = Path.Combine(folder, "a.png");
        string b = Path.Combine(folder, "b.png");
        File.WriteAllBytes(a, FakeHeadlessBrowser.TinyPng);
        File.WriteAllBytes(b, FakeHeadlessBrowser.TinyPng);
        var store = new PictureFavorites(_settings.ProfileDirectory);
        Assert.Equal(FavoriteOutcome.Done, store.AddCategory("pets"));
        Assert.Equal(FavoriteOutcome.Done, store.Add(a, "pets", out _));
        Assert.Equal(FavoriteOutcome.Done, store.Add(b, "pets", out _));
        return (a, b);
    }

    [Fact]
    public async Task Attach_PutsTheSetOnTheLine_AsPicturesFromTheirFiles()
    {
        _settings.Update(d => d.TtsOutput = false);
        var (a, b) = TwoPets();
        _chat.EnqueueText("Cute.");
        StepsWhenIdle(
            Line("/favorites attach pets"),
            Line("look"),
            Line("/exit"));

        await RunAsync();

        string user = _chat.Requests[0].Last(m => m.Role == ChatRole.User).Text;
        Assert.Contains(PasteBlocks.FileLabel(1, a), user);
        Assert.Contains(PasteBlocks.FileLabel(2, b), user);
        Assert.EndsWith("look", user.TrimEnd());
    }

    [Fact]
    public async Task List_PrintsTheSet_Numbered()
    {
        _settings.Update(d => d.TtsOutput = false);
        TwoPets();
        PushLine("/favorites list pets");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.ListHeading("pets", 2), output);
        Assert.Contains("a.png", output);
        Assert.Contains("b.png", output);
    }

    [Fact]
    public async Task AnUnknownCategory_IsSaid_NamingTheOthers()
    {
        _settings.Update(d => d.TtsOutput = false);
        TwoPets();
        PushLine("/favorites attach dogs");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.NoSuchCategory("dogs", ["pets"]), output);
    }
}

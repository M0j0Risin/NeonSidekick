using NeonSidekick.App;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/clear pictures</c> (2026-12-13, the user's ask): one count and one question over the six picture folders, favorites kept and <c>splash</c>
/// left alone; No keeps everything; all empty asks nothing; a drive with no bin makes the question for good.
/// </summary>
public partial class ChatScreenTests
{
    private string ImagesFolder(string name) => Path.Combine(_settings.ProfileImagesDirectory, name);

    [Fact]
    public async Task ImgClear_OneQuestion_EmptiesTheSixFolders_KeepsFavoritesAndSplash()
    {
        _settings.Update(d => d.TtsOutput = false);
        var bin = new FakeRecycleBin();
        _recycleBin = bin;
        TwoPhotos(ImagesFolder(AppSettingsData.CameraFolderName));   // a.jpg, sub/b.jpg: 2 files, 1 folder, 8 B
        Directory.CreateDirectory(ImagesFolder(AppSettingsData.ComfyFolderName));
        string loved = Path.Combine(ImagesFolder(AppSettingsData.ComfyFolderName), "loved.png");
        File.WriteAllBytes(loved, [1]);
        File.WriteAllText(Path.Combine(ImagesFolder(AppSettingsData.ComfyFolderName), "x.png"), "123");
        Directory.CreateDirectory(ImagesFolder(HomeAssistant.HaCamera.FolderName));
        File.WriteAllText(Path.Combine(ImagesFolder(HomeAssistant.HaCamera.FolderName), "door.jpg"), "1");
        Directory.CreateDirectory(ImagesFolder(SplashImages.ProfileFolderName));
        string splash = Path.Combine(ImagesFolder(SplashImages.ProfileFolderName), "s.png");
        File.WriteAllText(splash, "s");
        Assert.Equal(FavoriteOutcome.Done, new PictureFavorites(_settings.ProfileDirectory).Add(loved, null, out _));
        PushLine("/clear pictures");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ImgClearText.Title(4, 1, 12, toBin: true), output);   // camera 2 files 1 folder 8 B; comfy x.png 3 B; door.jpg 1 B
        Assert.Contains("1 favorite is kept", output);
        Assert.Contains("splash isn't touched", output);
        Assert.Equal(3, bin.Probed.Count);   // the three folders with something in them, before the question
        Assert.True(File.Exists(loved));
        Assert.True(File.Exists(splash));
        Assert.Empty(Directory.EnumerateFileSystemEntries(ImagesFolder(AppSettingsData.CameraFolderName)));
        Assert.True(Directory.Exists(ImagesFolder(AppSettingsData.CameraFolderName)));   // the folder kept
        Assert.False(File.Exists(Path.Combine(ImagesFolder(HomeAssistant.HaCamera.FolderName), "door.jpg")));
        Assert.Contains(ImgClearText.Cleared(4, 1, 12, 0, 0, 0, 1), output);
    }

    [Fact]
    public async Task ImgClear_No_KeepsEverything()
    {
        _settings.Update(d => d.TtsOutput = false);
        _recycleBin = new FakeRecycleBin();
        TwoPhotos(ImagesFolder(AppSettingsData.ScreenFolderName));
        PushLine("/clear pictures");
        _console.Input.PushKey(Keys.Enter);   // No is on the cursor
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.KeptNotice, output);
        Assert.True(File.Exists(Path.Combine(ImagesFolder(AppSettingsData.ScreenFolderName), "a.jpg")));
    }

    [Fact]
    public async Task ImgClear_AllEmpty_AsksNothing()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/clear pictures");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ImgClearText.Nothing(0), output);
        Assert.DoesNotContain("Clear the picture folders:", output);
    }

    [Fact]
    public async Task ImgClear_ADriveWithNoBin_MakesTheQuestionForGood()
    {
        _settings.Update(d => d.TtsOutput = false);
        _recycleBin = new FakeRecycleBin { ProbeAnswer = new RecycleResult(RecycleOutcome.NoBin) };
        TwoPhotos(ImagesFolder(AppSettingsData.PastedFolderName));
        PushLine("/clear pictures");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ImgClearText.Title(2, 1, 8, toBin: false), output);
        Assert.Contains(ImgClearText.Cleared(0, 0, 0, 2, 1, 8, 0), output);
        Assert.Empty(Directory.EnumerateFileSystemEntries(ImagesFolder(AppSettingsData.PastedFolderName)));
    }

    /// <summary>
    /// The bin that wasn't there after all asks again, for good (2026-12-14, review #20): a picture marked a favorite while that second question
    /// waited is spared, as after the first.
    /// </summary>
    [Fact]
    public async Task ImgClear_TheNoBinRetry_SparesAFavoriteMarkedWhileItAsked()
    {
        _settings.Update(d => d.TtsOutput = false);
        string folder = ImagesFolder(AppSettingsData.PastedFolderName);
        Directory.CreateDirectory(folder);
        string a = Path.Combine(folder, "a.png");
        string b = Path.Combine(folder, "b.png");
        File.WriteAllBytes(a, [1]);
        File.WriteAllBytes(b, [2]);
        bool marked = false;
        _recycleBin = new FakeRecycleBin
        {
            AnswerFor = path =>
            {
                if (!marked)
                {
                    marked = true;   // the user marks b.png while the app asks again
                    Assert.Equal(FavoriteOutcome.Done, new PictureFavorites(_settings.ProfileDirectory).Add(b, null, out _));
                }

                return new RecycleResult(RecycleOutcome.NoBin);
            },
        };
        PushLine("/clear pictures");
        PickYes();
        PickYes();
        PushLine("/exit");

        await RunAsync();

        Assert.True(File.Exists(b));
        Assert.False(File.Exists(a));
    }

    [Fact]
    public void ImgClear_Words_ArePinned_AndFit()
    {
        Assert.Equal(["camera", "screen", "pasted", "render", "comfy", "home-cameras"], ChatScreen.PictureFolderNames);
        Assert.Equal("(🗑️ nothing in the picture folders; 2 favorites are kept)", ImgClearText.Nothing(2));
        Assert.Equal("5 favorites are kept; render is empty; splash isn't touched", ImgClearText.Closing(5, ["render"]));
        Assert.Equal("splash isn't touched", ImgClearText.Closing(0, []));
        Assert.Equal(SlashCommand.ImgClear, SlashCommands.Parse("/clear pictures").Command);
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.ImgClear, hasArgs: false));
        Assert.True(TextCells.Width(ImgClearText.Title(1_284, 3, 2_400_000_000, toBin: true)) <= 119);
        Assert.True(TextCells.Width(ImgClearText.Cleared(1_284, 3, 2_400_000_000, 0, 0, 0, 5)) <= 119);
    }
}

using NeonSidekick.App;
using NeonSidekick.Downloads;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// The profile's downloads folder at the screen (2026-12-31, the user's ask): <c>/browser downloads</c>, <c>/downloads browse|view|thumbs|purge</c>,
/// <c>/browser clear downloads</c>, <c>/browser clear all</c> with files there, and <c>/profile delete</c>'s count of them.
/// </summary>
public partial class ChatScreenTests
{
    private string SavedDir => _settings.ProfileDownloadsDirectory;

    // Two pictures (one a favorite when asked), a PDF, and a folder with a picture in it: 5, 3, 4 and 2 bytes.
    private void SomeDownloads(bool favorite = true)
    {
        Directory.CreateDirectory(Path.Combine(SavedDir, "sub"));
        File.WriteAllText(Path.Combine(SavedDir, "a.png"), "12345");
        File.WriteAllText(Path.Combine(SavedDir, "loved.png"), "123");
        File.WriteAllText(Path.Combine(SavedDir, "paper.pdf"), "1234");
        File.WriteAllText(Path.Combine(SavedDir, "sub", "c.png"), "12");
        if (favorite)
        {
            Assert.Equal(FavoriteOutcome.Done, new PictureFavorites(_settings.ProfileDirectory).Add(Path.Combine(SavedDir, "loved.png"), null, out _));
        }
    }

    private string[] Left() => [.. Directory.EnumerateFileSystemEntries(SavedDir).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal)];

    private FakeRecycleBin Bin()
    {
        _settings.Update(d => d.TtsOutput = false);
        var bin = new FakeRecycleBin();
        _recycleBin = bin;
        return bin;
    }

    [Fact]
    public async Task BrowserDownloads_OpensTheFolder_MadeWhenMissing_WithNoBrowserWindowToo()
    {
        PushLine("/browser downloads");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal([SavedDir], _openedFiles);
        Assert.True(Directory.Exists(SavedDir));
        Assert.Contains(BotCheckText.DownloadsOpened(SavedDir), output);
    }

    [Fact]
    public async Task DownloadsViewAndThumbs_OpenTheirWindowsOnTheFolder()
    {
        var opened = new List<string>();
        _openViewer = folder => opened.Add("view " + folder);
        _openThumbs = (folder, _) => opened.Add("thumbs " + folder);
        PushLine("/downloads view");
        PushLine("/downloads thumbs");
        PushLine("/exit");

        await RunAsync();

        Assert.Equal(["view " + SavedDir, "thumbs " + SavedDir], opened);
        Assert.True(Directory.Exists(SavedDir));
    }

    [Fact]
    public async Task DownloadsBrowse_ShowsThePictures_ThePlainOnesOfTheFolder()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        SomeDownloads();
        StepsWhenIdle(Line("/downloads browse"), input => input.Push(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("a.png", output);
        Assert.Contains("loved.png", output);
        Assert.DoesNotContain("paper.pdf", output);
        Assert.DoesNotContain("c.png", output);
    }

    /// <summary><c>/view</c> takes a full path there (2026-12-31): a picture and the folder in their windows, a PDF in the Browser window.</summary>
    [Fact]
    public async Task View_TakesAFullPathInTheDownloadsFolder()
    {
        PicturesFixture();
        string picture = Pictures(SavedDir, "one.png")[0];
        string pdf = Path.Combine(SavedDir, "paper.pdf");
        File.WriteAllText(pdf, "%PDF-1.7\n%%EOF\n");
        var opened = new List<string>();
        _viewPicture = opened.Add;
        _openViewer = opened.Add;
        var window = new FakeBrowserWindow { HoldVisit = true };
        _browserWindow = window;
        string? staged = null;
        StepsWhenIdle(
            Line("/view " + picture + " --window"),
            Line("/view " + SavedDir + " --window"),
            Line("/view " + pdf),
            input =>
            {
                staged = window.Browses.Count == 1 ? Viewer.PdfView.OriginalOf(window.Browses[0]!.AbsoluteUri) : null;
                window.EndVisit();
                PushLine(input, "/exit");
            });

        await RunAsync();

        Assert.Equal([picture, SavedDir], opened);
        Assert.Equal(pdf, staged);
    }

    /// <summary>
    /// A working directory that holds the folder (2027-01-01, the last-10 review's second series, its #12): the picture window's Print still prints one
    /// there, and the pane's copy into the working folder is offered and made.
    /// </summary>
    [WindowsFact]
    public async Task AWorkingDirectoryHoldingIt_PrintsAndCopiesAPictureThere()
    {
        _settings.Update(d => { d.TtsOutput = false; d.WorkingDirectory = _settings.ProfileDirectory; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        Directory.CreateDirectory(SavedDir);
        string picture = Path.Combine(SavedDir, "square.bmp");
        File.WriteAllBytes(picture, SmokeChecks.SolidBmp(4, 4));
        StepsWhenIdle(
            _ => _running!.PrintPicture(picture),
            Line("/downloads browse"),
            input => input.Push(Keys.Alt('y'), Keys.Down, Keys.Enter),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Single(_printSpooler.Jobs);
        string copy = Assert.Single(Directory.GetFiles(_settings.ProfileDirectory, "square.bmp", SearchOption.AllDirectories), p => p != picture);
        Assert.Equal(File.ReadAllBytes(picture), File.ReadAllBytes(copy));
        Assert.DoesNotContain("Error", output);
    }

    /// <summary><c>/downloads purge</c>: the plain picture alone goes; the favorite, the PDF and the folder stay, each told in the question.</summary>
    [Fact]
    public async Task DownloadsPurge_TakesThePicturesAlone()
    {
        var bin = Bin();
        SomeDownloads();
        PushLine("/downloads purge");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(DownloadText.PicturesPrompt(SavedDir, 1, 5, toBin: true, null, spared: 1, others: 2), output);
        Assert.Contains("1 favorite is kept; 2 other items kept", output);
        Assert.Contains(DownloadText.PicturesSent(SavedDir, 1, 5), output);
        Assert.Equal([Path.Combine(SavedDir, "a.png")], bin.Moved);
        Assert.Equal(["loved.png", "paper.pdf", "sub"], Left());
    }

    [Fact]
    public async Task DownloadsPurge_WithNoPicture_OrNoFolder_AsksNothing()
    {
        Bin();
        Directory.CreateDirectory(SavedDir);
        File.WriteAllText(Path.Combine(SavedDir, "paper.pdf"), "1234");
        PushLine("/downloads purge");
        PushLine("/downloads purge now");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(DownloadText.NoPictures(SavedDir, 1), output);
        Assert.Contains(DownloadText.Usage, output);
        Assert.DoesNotContain(ChatScreen.KeptNotice, output);
        Assert.Equal(["paper.pdf"], Left());
    }

    /// <summary><c>/browser clear downloads</c>: all but the favorite and what still comes, its part file too; a part file with nothing behind it goes.</summary>
    [Fact]
    public async Task BrowserClearDownloads_KeepsFavorites_AndWhatStillRuns()
    {
        var bin = Bin();
        SomeDownloads();
        _browserDownloads = new BrowserDownloads(() => SavedDir, _time);
        foreach (string name in (string[])["coming.zip", "coming.zip.crdownload", "left.zip.crdownload"])
        {
            File.WriteAllText(Path.Combine(SavedDir, name), "1");
        }

        using var running = _browserDownloads.Running(Path.Combine(SavedDir, "coming.zip"));
        PushLine("/browser clear downloads");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(DownloadText.FolderPrompt(SavedDir, "4 files, 1 folder, 12 B", toBin: true, null, spared: 1, running: 1), output);
        Assert.Contains("1 favorite is kept; 1 download still running is left alone", output);
        Assert.Equal(["a.png", "left.zip.crdownload", "paper.pdf", "sub"], bin.Moved.Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal));
        Assert.Equal(["coming.zip", "coming.zip.crdownload", "loved.png"], Left());
    }

    [Theory]
    [InlineData("/browser clear downloads")]
    [InlineData("/downloads purge")]
    public async Task ADownloadsPurge_AnsweredNo_KeepsAll(string line)
    {
        var bin = Bin();
        SomeDownloads();
        PushLine(line);
        _console.Input.PushKey(Keys.Enter);   // the cursor starts on No
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.KeptNotice, output);
        Assert.Empty(bin.Moved);
        Assert.Equal(["a.png", "loved.png", "paper.pdf", "sub"], Left());
    }

    /// <summary>For good while the setting is off, and the folder itself stays for the window that saves there.</summary>
    [Fact]
    public async Task BrowserClearDownloads_WithTheBinOff_DeletesForGood()
    {
        var bin = Bin();
        _settings.Update(d => d.FileDeletesToRecycleBin = false);
        SomeDownloads(favorite: false);
        PushLine("/browser clear downloads");
        PickYes();
        PushLine("/browser clear downloads");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(DownloadText.FolderPrompt(SavedDir, "4 files, 1 folder, 14 B", toBin: false, null, 0, 0), output);
        Assert.Contains(ChatScreen.PurgedNotice(SavedDir, 4, 1, 14), output);
        Assert.Contains(ChatScreen.PurgeEmptyNotice(SavedDir), output);
        Assert.Empty(bin.Moved);
        Assert.Empty(Left());
    }

    /// <summary><c>/browser clear all</c>: one question for the window's data and the files, one line for both; the data first.</summary>
    [Fact]
    public async Task BrowserClearAll_TakesTheDownloadsToo_AfterOneQuestion()
    {
        Bin();
        _browserWindow = new FakeBrowserWindow();
        SomeDownloads();
        PushLine("/browser clear all");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(BotCheckText.ClearAllWithDownloads("3 files, 1 folder, 11 B", "go to the " + FileText.RecycleBinName, " (1 favorite is kept)").Split('\n')[1], output);
        Assert.Contains(BotCheckText.ClearedAllWithDownloads("3 files, 1 folder, 11 B", "sent the downloads to the " + FileText.RecycleBinName), output);
        Assert.Equal([Viewer.BrowserClear.All], _browserWindow.Clears);
        Assert.Equal(["loved.png"], Left());
    }

    /// <summary>The window's data can't be cleared (a bot check waiting): the files stay, and the error says so.</summary>
    [Fact]
    public async Task BrowserClearAll_ThatFails_KeepsTheDownloads()
    {
        var bin = Bin();
        _browserWindow = new FakeBrowserWindow { ClearAnswer = Viewer.BrowserText.ClearDuringCheck };
        SomeDownloads();
        PushLine("/browser clear all");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(BotCheckText.ClearFailed(Viewer.BrowserText.ClearDuringCheck) + BotCheckText.DownloadsKept, output);
        Assert.Empty(bin.Moved);
        Assert.Equal(["a.png", "loved.png", "paper.pdf", "sub"], Left());
    }

    [Fact]
    public async Task BrowserClearHistory_DeletesNoFile()
    {
        Bin();
        _browserWindow = new FakeBrowserWindow();
        SomeDownloads();
        PushLine("/browser clear history");
        PushLine("/exit");

        await RunAsync();

        Assert.Equal([Viewer.BrowserClear.History], _browserWindow.Clears);
        Assert.Equal(4, Left().Length);
    }

    /// <summary>The model's own view of the folder still refuses a delete once the user's purge works, and the working directory's root is never emptied.</summary>
    [Fact]
    public void OnlyTheUsersFolder_CanBeEmptied()
    {
        SomeDownloads(favorite: false);
        var models = new WorkingDirectory(() => SavedDir, _time, WorkingDirectoryOptions.Downloads);
        Assert.Equal(FileOutcome.InDownloadsFolder, models.ListPurge(".").Outcome);
        Assert.Equal(FileOutcome.InDownloadsFolder, WriteGuard.AsApp(() => models.Delete(Path.Combine(SavedDir, "a.png"))).Outcome);
        var files = new WorkingDirectory(() => SavedDir, _time);
        Assert.Equal((FileOutcome.OutsideRoot, WorkingDirectory.PurgeRootRefusal), (files.ListPurge(".").Outcome, files.ListPurge(".").Detail));

        var users = new WorkingDirectory(() => SavedDir, _time, WorkingDirectoryOptions.DownloadsOfTheUser);
        var listing = WriteGuard.AsApp(() => users.ListPurge("."));
        Assert.Equal(FileOutcome.OutsideRoot, models.PurgeFolder(listing, null).Outcome);
        Assert.Equal(FileOutcome.OutsideRoot, files.PurgeFolder(listing, null).Outcome);
        Assert.Equal(4, Left().Length);
        Assert.Equal(FileOutcome.Ok, users.PurgeFolder(listing, null).Outcome);
        Assert.Empty(Left());
    }

    [Fact]
    public async Task ProfileDelete_NamesTheDownloads_WhenThereAreAny()
    {
        WorkProfile();
        string theirs = Path.Combine(ProfileDir("work"), AppSettings.DownloadsFolderName);
        Directory.CreateDirectory(theirs);
        File.WriteAllText(Path.Combine(theirs, "a.zip"), "12345");
        PushLine("/profile delete work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.EndsWith("\nIts downloads folder goes too, for good: 1 file, 5 B.", ChatScreen.DeleteProfilePrompt("work", 1, 5));
        Assert.Contains("Its downloads folder goes too, for good: 1 file, 5 B.", output);
        Assert.False(Directory.Exists(ProfileDir("work")));
    }

    /// <summary>A favorite in the folder is found by <i>Find missing</i>'s look, and keeps its mark when the profile is renamed (its path is the profile's).</summary>
    [Fact]
    public void AFavoriteThere_SurvivesARename()
    {
        SomeDownloads();
        string renamed = _settings.ProfileDirectory + "-moved";
        Directory.Move(_settings.ProfileDirectory, renamed);
        var item = Assert.Single(new PictureFavorites(renamed).Snapshot().Items);
        Assert.Equal(Path.Combine(renamed, AppSettings.DownloadsFolderName, "loved.png"), item.FullPath);
        Assert.True(File.Exists(item.FullPath));
        Directory.Move(renamed, _settings.ProfileDirectory);
    }
}

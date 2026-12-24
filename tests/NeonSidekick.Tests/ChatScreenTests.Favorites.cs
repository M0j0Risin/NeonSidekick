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

    /// <summary>Review #87: a picture marked while the purge's question waits is spared after the yes.</summary>
    [Fact]
    public async Task APurge_SparesAPictureMarked_WhileItsQuestionWaits()
    {
        _settings.Update(d => d.TtsOutput = false);
        var bin = new FakeRecycleBin();
        _recycleBin = bin;
        Directory.CreateDirectory(CameraImagesDir);
        string a = Path.Combine(CameraImagesDir, "a.png");
        string b = Path.Combine(CameraImagesDir, "b.png");
        File.WriteAllBytes(a, [1]);
        File.WriteAllBytes(b, [2]);
        StepsWhenIdle(
            Line("/camera purge"),
            input =>
            {
                Assert.Equal(FavoriteOutcome.Done, new PictureFavorites(_settings.ProfileDirectory).Add(b, null, out _));
                input.Push(Keys.Down, Keys.Enter);
            },
            Line("/exit"));

        await RunAsync();

        Assert.Equal([a], bin.Moved);
        Assert.True(File.Exists(b));
    }

    /// <summary>Review #32: while favorites.json can't be read, a purge refuses: it can't tell what to spare.</summary>
    [Fact]
    public async Task APurge_Refuses_WhileTheFavoritesCantBeRead()
    {
        _settings.Update(d => d.TtsOutput = false);
        Directory.CreateDirectory(CameraImagesDir);
        string a = Path.Combine(CameraImagesDir, "a.png");
        File.WriteAllBytes(a, [1]);
        string file = Settings.Profiles.ConfigPath(_settings.ProfileDirectory, PictureFavorites.FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{ not json");
        PushLine("/camera purge");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.FavoritesUnreadable, output);
        Assert.True(File.Exists(a));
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
    public async Task APin_ThatNoLongerFits_IsKeptButNotSent_SaidOnce()
    {
        // Review #92 (2026-11-29): Model › Max images lowered under twice the pin's pictures: the pin stays (📌 not sent) and the requests go
        // without it, the warning said once.
        _settings.Update(d => { d.TtsOutput = false; d.LlmPictureKeep = 10; });
        _console.Profile.Width = 220;
        TwoPets();
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        _chat.EnqueueText("Three.");
        StepsWhenIdle(
            Line("/favorites pin pets"),
            Line("first"),
            input =>
            {
                _settings.Update(d => d.LlmPictureKeep = 3);
                PushLine(input, "second");
            },
            Line("third"),
            Line("/exit"));

        string output = await RunAsync();

        static int Pictures(IEnumerable<ChatMessage> request) => request.SelectMany(m => m.Contents).OfType<DataContent>().Count();
        Assert.Equal(2, Pictures(_chat.Requests[0]));
        Assert.Equal(0, Pictures(_chat.Requests[1]));
        Assert.Equal(0, Pictures(_chat.Requests[2]));
        string warning = FavoritesText.PinNotSentTooLarge("pets", 3, _settings.Current.LlmPictureMegabytes);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(output, System.Text.RegularExpressions.Regex.Escape(warning)));
    }

    [Fact]
    public async Task AResumedPin_WhileTheFavoritesCantBeRead_IsKeptWithTheSession()
    {
        // Review #11 (2026-11-29): the saved name isn't dropped at the next save when favorites.json can't be read at the resume.
        _settings.Update(d => d.TtsOutput = false);
        TwoPets();
        long id = SeedSession();
        using (var store = OpenSessions())
        {
            var history = new Llm.ConversationHistory("");
            history.AddUser("Look at them.");
            history.AddAssistant("Cute.");
            store.SaveHistory(id, Sessions.SessionHistory.ToJson(history.Messages, pinnedSet: "pets"));
        }

        _chat.EnqueueText("Still cute.");
        string output;
        using (new FileStream(new PictureFavorites(_settings.ProfileDirectory).FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            StepsWhenIdle(Line("/sessions " + id.ToString(System.Globalization.CultureInfo.InvariantCulture)), Line("again"), Line("/exit"));
            output = await RunAsync();
        }

        Assert.Contains(FavoritesText.PinUnrestored("pets"), output);
        using var after = OpenSessions();
        Assert.Equal("pets", Sessions.SessionHistory.PinnedSetOf(after.Load(id)!.HistoryJson));
    }

    /// <summary>
    /// A resumed favorites pin none of whose folders can be reached (2026-12-24, the review's #12: a share offline lost the pin for good) is kept with
    /// the session, as a picture folder's is; one whose folder is there and whose files are gone isn't.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AResumedPin_WhoseFoldersCantBeReached_IsKeptWithTheSession(bool folderGone)
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Width = 220;
        var (a, b) = TwoPets();
        long id = SeedSession();
        using (var store = OpenSessions())
        {
            var history = new Llm.ConversationHistory("");
            history.AddUser("Look at them.");
            history.AddAssistant("Cute.");
            store.SaveHistory(id, Sessions.SessionHistory.ToJson(history.Messages, pinnedSet: "pets"));
        }

        File.Delete(a);
        File.Delete(b);
        if (folderGone)
        {
            Directory.Delete(Path.GetDirectoryName(a)!);
        }

        _chat.EnqueueText("Still cute.");
        StepsWhenIdle(Line("/sessions " + id.ToString(System.Globalization.CultureInfo.InvariantCulture)), Line("again"), Line("/exit"));
        string output = await RunAsync();

        using var after = OpenSessions();
        string? kept = Sessions.SessionHistory.PinnedSetOf(after.Load(id)!.HistoryJson);
        if (folderGone)
        {
            Assert.Contains(FavoritesText.PinUnreachable("pets"), output);
            Assert.Equal("pets", kept);
        }
        else
        {
            Assert.DoesNotContain(FavoritesText.PinUnreachable("pets"), output);
            Assert.Null(kept);
        }
    }

    [Fact]
    public async Task List_MarksAMissingFile()
    {
        // Review #75 (2026-11-29): existence is read on a pool task and still marks the gone one.
        _settings.Update(d => d.TtsOutput = false);
        var (a, _) = TwoPets();
        File.Delete(a);
        PushLine("/favorites list pets");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("a.png", output);
        Assert.Contains(FavoritesText.MissingWord, output);
    }

    [Fact]
    public async Task View_OfASetWhoseFilesAreAllGone_SaysSo_AndOpensNothing()
    {
        // Review #69 (2026-11-29): no empty window; the set's files are checked on a pool task first.
        _settings.Update(d => d.TtsOutput = false);
        var (a, b) = TwoPets();
        File.Delete(a);
        File.Delete(b);
        var before = ChatScreen.FavoritesViewer;
        int opened = 0;
        ChatScreen.FavoritesViewer = _ => opened++;
        try
        {
            PushLine("/favorites view pets");
            PushLine("/exit");

            string output = await RunAsync();

            Assert.Contains(FavoritesText.AllMissing(2), output);
            Assert.Equal(0, opened);
        }
        finally
        {
            ChatScreen.FavoritesViewer = before;
        }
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

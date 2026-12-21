using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The picture folders' pane at the screen (2026-12-19, the user's ask): what opens it, what its picks do, under a reply too, and a folder's pin over a
/// resume. The pane itself is <see cref="PicturesMenuTests"/>'.
/// </summary>
public partial class ChatScreenTests
{
    private void PicturesFixture(int height = 40)
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = height;
        _geometry = new ScreenGeometry(() => null);
    }

    private string PictureRoot => Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);

    // Real pictures in a folder, the last named the newest.
    private static string[] Pictures(string folder, params string[] names)
    {
        Directory.CreateDirectory(folder);
        var made = new string[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            made[i] = Path.Combine(folder, names[i]);
            File.WriteAllBytes(made[i], FakeHeadlessBrowser.TinyPng);
            File.SetCreationTimeUtc(made[i], new DateTime(2026, 12, 19, 10, i, 0, DateTimeKind.Utc));
        }

        return made;
    }

    // The picture pane's window seam caught for a test, and put back.
    private sealed class PicturesWindows : IDisposable
    {
        private readonly (Action<string, bool>? Viewer, Action<string, string?>? Thumbs) _before = (ChatScreen.PicturesViewer, ChatScreen.FavoritesThumbsQuietly);

        public System.Collections.Concurrent.ConcurrentQueue<(string Window, string Picture)> Opened { get; } = new();

        public PicturesWindows()
        {
            ChatScreen.PicturesViewer = (picture, slides) => Opened.Enqueue((slides ? "slides" : "viewer", picture));
            ChatScreen.FavoritesThumbsQuietly = (folder, picture) => Opened.Enqueue(("thumbs", Path.Combine(folder, Path.GetFileName(picture!))));
        }

        public void Dispose() => (ChatScreen.PicturesViewer, ChatScreen.FavoritesThumbsQuietly) = _before;
    }

    // ── What opens it ──

    /// <summary>The bare <c>/view</c> is the working directory's own pictures, a folder its own, a picture its folder with the cursor on it.</summary>
    [Fact]
    public async Task View_OpensThePane_OnTheWorkingDirectory_AFolder_AndAPicture()
    {
        PicturesFixture();
        Pictures(PictureRoot, "root.png");
        Pictures(Path.Combine(PictureRoot, "docs"), "one.png", "two.png", "three.png");
        var viewed = new List<string>();
        _viewPicture = viewed.Add;
        _openViewer = viewed.Add;
        var seen = new List<string>();
        void See(ScriptedInput input)
        {
            seen.Add(Output[Output.LastIndexOf(PicturesText.PaneGlyph + " Pictures", StringComparison.Ordinal)..]);
            input.Push(Keys.Escape);
        }

        StepsWhenIdle(Line("/view"), See, TypedPastTheList("/view docs"), See, Line("/view docs/two.png"), See, Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(3, seen.Count);
        Assert.Contains("▸ root.png", seen[0]);
        Assert.DoesNotContain("one.png", seen[0]);   // nothing under the folder
        Assert.Contains("docs (3)", seen[1]);
        Assert.Contains("▸ three.png", seen[1]);
        Assert.Contains("▸ two.png", seen[2]);
        Assert.Empty(viewed);
        Assert.DoesNotContain(ChatScreen.ViewUsageError, output);
    }

    /// <summary><c>--window</c> opens the viewer as the path alone did; with another flag or no path it is the usage, with a PDF the PDF's error.</summary>
    [Fact]
    public async Task ViewWindow_OpensTheViewer_AndItsMixesAreRefused()
    {
        PicturesFixture();
        _console.Profile.Width = 240;
        string one = Pictures(Path.Combine(PictureRoot, "docs"), "one.png")[0];
        File.WriteAllText(Path.Combine(PictureRoot, "a.pdf"), "%PDF-1.7\n%%EOF\n");
        var pictures = new List<string>();
        var folders = new List<string>();
        _viewPicture = pictures.Add;
        _openViewer = folders.Add;
        StepsWhenIdle(
            Line("/view docs/one.png --window"),
            TypedPastTheList("/view --window docs"),
            Line("/view --window"),
            Line("/view docs --window --thumbs"),
            Line("/view docs --chat --window"),
            Line("/view a.pdf --window"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal([one], pictures);
        Assert.Equal([Path.Combine(PictureRoot, "docs")], folders);
        Assert.Contains("  ✗ " + ChatScreen.ViewUsageError, output);
        Assert.Contains("  ✗ " + ChatScreen.ViewPdfFlagsError, output);
        Assert.DoesNotContain(PicturesText.PaneKeys, output);
    }

    [Fact]
    public async Task View_OfABadPath_SaysWhy_AndOpensNothing()
    {
        PicturesFixture();
        Directory.CreateDirectory(PictureRoot);
        File.WriteAllText(Path.Combine(PictureRoot, "notes.txt"), "text");
        StepsWhenIdle(Line("/view nope.png"), Line("/view notes.txt"), Line("/view ../x.png"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(FileText.Missing("nope.png"), output);
        Assert.Contains(FileText.NotAnImage("notes.txt"), output);
        Assert.Contains(FileText.OutsideRoot("../x.png"), output);
        Assert.DoesNotContain(PicturesText.PaneKeys, output);
    }

    /// <summary>Each command's <c>browse</c> opens the pane on its own folder, made when missing; a copy into the working directory is offered there.</summary>
    [Theory]
    [InlineData("/comfy", "comfy")]
    [InlineData("/render", "render")]
    [InlineData("/screen", "screen")]
    [InlineData("/camera", "camera")]
    [InlineData("/pasted", "pasted")]
    [InlineData("/splash", "splash")]
    [InlineData("/ha stills", "home-cameras")]
    public async Task Browse_OpensThePane_OnTheCommandsFolder(string command, string folder)
    {
        PicturesFixture();
        string full = Path.Combine(_settings.ProfileImagesDirectory, folder);
        string now = "";
        StepsWhenIdle(
            Line(command + " browse"),
            input =>
            {
                Assert.True(Directory.Exists(full));
                Assert.Contains(PicturesText.PaneTitle(folder, 0, 0), Output);
                Assert.Equal(command == "/splash", Output.Contains("the built-in splash pictures show", StringComparison.Ordinal));
                Pictures(full, "one.png");
                input.Push(Keys.Escape);
            },
            Line(command + " browse"),
            input =>
            {
                now = Output[Output.LastIndexOf(PicturesText.PaneTitle(folder, 1, 1), StringComparison.Ordinal)..];
                input.Push(Keys.Alt('m'));
            },
            input =>
            {
                Assert.Contains(FavoritesText.CopyRowNote, Output);
                input.Push(Keys.Escape, Keys.Escape);
            },
            Line("/exit"));

        await RunAsync();

        Assert.Contains("▸ one.png", now);
    }

    [Fact]
    public async Task Browse_WithNoPane_SaysItNeedsTheScreen()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/comfy browse");
        PushLine("/ha stills browse");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(PicturesText.NeedsScreen("/comfy"), output);
        Assert.Contains(PicturesText.NeedsScreen("/ha stills"), output);
    }

    // ── What its picks do ──

    /// <summary>The rows shown go on the line and to the model, with nothing called a favorite.</summary>
    [Fact]
    public async Task Attach_PutsTheRowsShownOnTheLine()
    {
        PicturesFixture();
        _console.Profile.Width = 200;
        var made = Pictures(Path.Combine(_settings.ProfileImagesDirectory, "comfy"), "krea_1.png", "flux_1.png", "krea_2.png");
        _chat.EnqueueText("Nice.");
        StepsWhenIdle(
            Line("/comfy browse"),
            input => input.Push(Keys.Char('k'), Keys.Char('r')),
            Key(Keys.Alt('a')),
            Line("look"),
            Line("/exit"));

        string output = await RunAsync();

        string user = _chat.Requests[0].Last(m => m.Role == ChatRole.User).Text;
        Assert.Contains(PasteBlocks.FileLabel(1, made[2]), user);
        Assert.Contains(PasteBlocks.FileLabel(2, made[0]), user);
        Assert.DoesNotContain("flux_1", user);
        Assert.DoesNotContain("★", user);
        Assert.Contains("🌄 comfy: 2 pictures on the line", output);
        Assert.DoesNotContain("All favorites", output);
    }

    [Fact]
    public async Task Copy_PutsTheRowsShownInTheWorkingDirectory_AndAlbumIsNamedByTheFolder()
    {
        PicturesFixture();
        _console.Profile.Width = 200;
        Pictures(Path.Combine(_settings.ProfileImagesDirectory, "comfy"), "a.png", "b.png");
        StepsWhenIdle(
            Line("/comfy browse"),
            input => input.Push(Keys.Char('b'), Keys.Alt('y'), Keys.Down, Keys.Enter),
            Line("/comfy browse"),
            input => input.Push(Keys.Alt('b'), Keys.Down, Keys.Enter),   // a Word file
            Line("/exit"));

        string output = await RunAsync();

        Assert.True(File.Exists(Path.Combine(PictureRoot, "b.png")));
        Assert.False(File.Exists(Path.Combine(PictureRoot, "a.png")));
        Assert.Contains("🌄 comfy: 1 copied to the working folder", output);
        Assert.StartsWith("comfy-", Path.GetFileName(Assert.Single(Directory.GetFiles(PictureRoot, "*.docx"))));
    }

    /// <summary>The windows open over the pane on the picture under the cursor, and the Web UI's page is pointed at it, as <c>/view --window</c> does.</summary>
    [Fact]
    public async Task TheWindows_OpenQuietly_AndPointThePageAtThePicture()
    {
        PicturesFixture();
        var made = Pictures(Path.Combine(_settings.ProfileImagesDirectory, "comfy"), "a.png", "b.png");
        using var windows = new PicturesWindows();
        StepsWhenIdle(
            Line("/comfy browse"),
            input => input.Push(Keys.Alt('v'), Keys.Down, Keys.Alt('s'), Keys.Alt('t')),
            Key(Keys.Escape),
            Line("/exit"));

        await RunAsync();

        Assert.Equal([("viewer", made[1]), ("slides", made[0]), ("thumbs", made[0])], windows.Opened);
        Assert.Equal(WebPictureKey.Of(made[0]), _running!.PcPointForTests!.Key);
    }

    /// <summary>Under a reply the pane is over it at once; a window opens at once, and a pin waits for the end.</summary>
    [Theory]
    [InlineData("/comfy browse")]
    [InlineData("/view")]
    public async Task UnderAReply_ThePaneIsOverIt_AndAPinWaits(string line)
    {
        string one = Pictures(line == "/view" ? PictureRoot : Path.Combine(_settings.ProfileImagesDirectory, "comfy"), "one.png")[0];
        using var windows = new PicturesWindows();
        MidTurnHeldFixture(async ct =>
        {
            PushLine(line);
            await UntilAsync(() => Output.Contains("▸ one.png", StringComparison.Ordinal), ct);
            Scripted().Push(Keys.Alt('v'));
            await UntilAsync(() => !windows.Opened.IsEmpty, ct);
            Scripted().Push(Keys.Alt('p'));
            await UntilAsync(() => Output.Contains(PicturesText.AfterTheReply, StringComparison.Ordinal), ct);
            Assert.DoesNotContain("📌", Output);
        });

        string output = await RunAsync();

        Assert.Equal([("viewer", one)], windows.Opened);
        Assert.Contains(" pinned: 1 picture goes with every message", output);
        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
        Assert.DoesNotContain(ChatScreen.MidTurnDeferredNotice(line.Split(' ')[0]), output);
    }

    // ── The pin ──

    /// <summary>A folder's rows pinned go with every message, are kept with the session by name and files, and come back with it less the ones gone.</summary>
    [Fact]
    public async Task APinnedFolder_IsSent_Saved_AndBackOnAResume()
    {
        PicturesFixture();
        _console.Profile.Width = 220;
        var made = Pictures(Path.Combine(_settings.ProfileImagesDirectory, "comfy"), "a.png", "b.png", "x.png");
        _chat.EnqueueText("One.");
        StepsWhenIdle(
            Line("/comfy browse"),
            input => input.Push(Keys.Alt('p')),
            Line("first"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("📌 comfy pinned: 3 pictures go with every message", output);
        Assert.Equal(3, PicturesIn(_chat.Requests[0]));
        Assert.Contains("[Pinned pictures: comfy.", string.Concat(_chat.Requests[0].SelectMany(m => m.Contents).OfType<TextContent>().Select(t => t.Text)));
        long id;
        using (var store = OpenSessions())
        {
            id = store.List(10)[0].Id;
            string json = store.Load(id)!.HistoryJson;
            SessionHistory.FromJsonWhole(json, out var stored);
            Assert.Null(stored.PinnedSet);   // its "" would mean every favorite
            Assert.Equal("comfy", stored.PinnedPictures!.Label);
            Assert.Equal([made[2], made[1], made[0]], stored.PinnedPictures.Paths);
            Assert.Equal("comfy", SessionHistory.PinnedSetOf(json));   // what the export names
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AResumedFolderPin_IsTheFilesStillThere(bool allGone)
    {
        PicturesFixture();
        _console.Profile.Width = 220;
        var made = Pictures(Path.Combine(_settings.ProfileImagesDirectory, "comfy"), "a.png", "b.png");
        long id = SeedSession();
        using (var store = OpenSessions())
        {
            var history = new Llm.ConversationHistory("");
            history.AddUser("Look.");
            history.AddAssistant("Yes.");
            store.SaveHistory(id, SessionHistory.ToJson(history.Messages, pinnedPictures: new StoredPinnedPictures { Label = "comfy", Paths = [.. made] }));
        }

        File.Delete(made[0]);
        if (allGone)
        {
            File.Delete(made[1]);
        }

        _chat.EnqueueText("Again.");
        StepsWhenIdle(
            Line("/sessions " + id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Line("again"),
            Line("/favorites unpin"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(allGone ? 0 : 1, PicturesIn(_chat.Requests[0]));
        Assert.Contains(allGone ? PicturesText.PinGone("comfy") : FavoritesText.Pinned("comfy", 1, 1, null), output);
        Assert.Contains(allGone ? FavoritesText.NothingPinned : FavoritesText.Unpinned("comfy"), output);
    }

    // A stored session whose row pins the folder pictures at paths (2026-12-20); its id.
    private long SessionPinning(string label, IReadOnlyList<string> paths)
    {
        long id = SeedSession();
        using var store = OpenSessions();
        var history = new Llm.ConversationHistory("");
        history.AddUser("Look.");
        history.AddAssistant("Yes.");
        store.SaveHistory(id, SessionHistory.ToJson(history.Messages, pinnedPictures: new StoredPinnedPictures { Label = label, Paths = [.. paths] }));
        return id;
    }

    private StoredPinnedPictures? StoredPinOf(long id)
    {
        using var store = OpenSessions();
        SessionHistory.FromJsonWhole(store.Load(id)!.HistoryJson, out var stored);
        return stored.PinnedPictures;
    }

    /// <summary>
    /// A resumed folder pin whose folder can't be reached (2026-12-20, the review series' #5: a share offline lost the pin for good): said, nothing
    /// sent, and the session keeps the pin, so the next save writes it back and a resume once the folder is back pins it.
    /// </summary>
    [Fact]
    public async Task AResumedFolderPin_WhoseFolderCantBeReached_IsKeptWithTheSession()
    {
        PicturesFixture();
        _console.Profile.Width = 220;
        string offline = Path.Combine(_settings.ProfileImagesDirectory, "offline");
        string[] paths = [Path.Combine(offline, "a.png"), Path.Combine(offline, "b.png")];
        long id = SessionPinning("offline", paths);
        _chat.EnqueueText("Again.");
        StepsWhenIdle(Line("/sessions " + id.ToString(System.Globalization.CultureInfo.InvariantCulture)), Line("again"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(PicturesText.PinUnreachable("offline"), output);
        Assert.DoesNotContain(PicturesText.PinGone("offline"), output);
        Assert.Equal(0, PicturesIn(_chat.Requests[0]));
        var kept = StoredPinOf(id);
        Assert.Equal("offline", kept?.Label);
        Assert.Equal(paths, kept!.Paths);
    }

    /// <summary>Esc while a resumed pin loads (2026-12-20, the review series' #6: the load is off the screen's thread, under the watch): the session keeps it, said.</summary>
    [Fact]
    public async Task AResumedPinsLoad_StoppedByEsc_IsKeptWithTheSession()
    {
        PicturesFixture();
        _console.Profile.Width = 220;
        var made = Pictures(Path.Combine(_settings.ProfileImagesDirectory, "comfy"), "a.png", "b.png");
        long id = SessionPinning("comfy", made);
        bool cancelled = false;
        _chat.EnqueueText("Again.");
        StepsWhenIdle(
            input =>
            {
                _running!.PinLoadingForTests = token =>
                {
                    input.Push(Keys.Escape);
                    cancelled = token.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
                };
                PushLine(input, "/sessions " + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            },
            input =>
            {
                _running!.PinLoadingForTests = null;
                PushLine(input, "again");
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.True(cancelled);
        Assert.Contains(FavoritesText.PinRestoreStopped("comfy"), output);
        Assert.Equal(0, PicturesIn(_chat.Requests[0]));
        Assert.Equal(made, StoredPinOf(id)!.Paths);
    }

    /// <summary>A forget (an unpin, another resume, <c>/new</c>) while a resumed pin loads wins: the load's pictures are dropped, nothing pinned or kept.</summary>
    [Fact]
    public async Task AResumedPinsLoad_ForgottenWhileItLoads_PinsNothing()
    {
        PicturesFixture();
        _console.Profile.Width = 220;
        var made = Pictures(Path.Combine(_settings.ProfileImagesDirectory, "comfy"), "a.png");
        long id = SessionPinning("comfy", made);
        _chat.EnqueueText("Again.");
        StepsWhenIdle(
            input =>
            {
                _running!.PinLoadingForTests = _ => _running!.ForgetPin();
                PushLine(input, "/sessions " + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            },
            Line("again"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain(" pinned: ", output);
        Assert.DoesNotContain(FavoritesText.PinRestoreStopped("comfy"), output);
        Assert.Equal(0, PicturesIn(_chat.Requests[0]));
        Assert.Null(StoredPinOf(id));
    }

    /// <summary>Esc while a folder's pictures load for a pin stops it: nothing pinned, the screen back at its line.</summary>
    [Fact]
    public async Task APinBeingLoaded_IsStoppedByEsc()
    {
        PicturesFixture();
        _console.Profile.Width = 220;
        string folder = Path.Combine(_settings.ProfileImagesDirectory, "comfy");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "a.png"), FakeHeadlessBrowser.TinyPng);
        bool cancelled = false;
        StepsWhenIdle(
            Line("/comfy browse"),
            input =>
            {
                _running!.PinLoadingForTests = token =>
                {
                    input.Push(Keys.Escape);
                    cancelled = token.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
                };
                input.Push(Keys.Alt('p'));
            },
            Line("/favorites unpin"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.True(cancelled);
        Assert.Contains(FavoritesText.Stopped, output);
        Assert.Contains(FavoritesText.NothingPinned, output);
        Assert.DoesNotContain(" pinned: ", output);
    }

    /// <summary>A pin past half of either picture limit is refused before the rest is loaded, named by the limit it passed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APinPastALimit_IsRefused(bool megabytes)
    {
        PicturesFixture();
        _console.Profile.Width = 220;
        string folder = Path.Combine(_settings.ProfileImagesDirectory, "comfy");
        Directory.CreateDirectory(folder);
        var random = new Random(7);
        for (int i = 0; i < 4; i++)
        {
            var pixels = new byte[900 * 900 * 4];
            random.NextBytes(pixels);   // noise: as large as a picture of its size gets
            File.WriteAllBytes(Path.Combine(folder, "n" + i + ".jpg"), Camera.CameraJpeg.Encode(900, 900, pixels));
        }

        _settings.Update(d => (d.LlmPictureKeep, d.LlmPictureMegabytes) = megabytes ? (0, 1) : (4, 0));
        StepsWhenIdle(Line("/comfy browse"), Key(Keys.Alt('p')), Line("/favorites unpin"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(megabytes ? FavoritesText.PinTooManyMegabytes("comfy", 1) : FavoritesText.PinTooManyPictures("comfy", 4), output);
        Assert.Contains(FavoritesText.NothingPinned, output);
    }
}

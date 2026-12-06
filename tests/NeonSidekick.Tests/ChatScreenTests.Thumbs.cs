using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.Tests;

/// <summary>
/// The thumbnail browser on the screen (2026-10-04): <c>/view &lt;path&gt; --thumbs</c> (<c>/thumbs</c> until later that day), <c>/comfy
/// thumbs</c> and the toolbar's 🪟 open it, and the chat keeps it, the viewer
/// and the strip on one picture; the picture menu's attach, print and lines arrive from a window's thread.
/// </summary>
public partial class ChatScreenTests
{
    private Action<string, string?>? _openThumbs;   // ThumbsWindow.Open: null = none, as off Windows
    private Action<string>? _followThumbs;          // ThumbsWindow.Follow: null = none
    private Action<string>? _showInViewer;          // PictureWindow.ShowQuietly: null = none
    private Func<bool>? _closeThumbs;               // ThumbsWindow.Close: null = none

    [Fact]
    public async Task ViewThumbs_OpensOnAFolder_OrOnAPicturesFolderWithItSelected_AndTheErrors()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Width = 300;   // the keys line on one row: a Mac's is 242 cells (2026-12-01, the Mac CI leg)
        string files = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(Path.Combine(files, "docs"));
        File.WriteAllBytes(Path.Combine(files, "docs", "square.bmp"), SmokeChecks.SolidBmp(4, 4));
        File.WriteAllText(Path.Combine(files, "notes.txt"), "text");
        var opened = new List<(string Folder, string? Select)>();
        _openThumbs = (folder, select) => opened.Add((folder, select));
        PushLine("/view docs --thumbs");
        PushLine("/view --thumbs docs/square.bmp");
        PushLine("/view --thumbs");                  // no path: the usage error (the user's call, 2026-10-04)
        PushLine("/view --chat docs --thumbs");      // both: the usage error
        PushLine("/view nope --thumbs");
        PushLine("/view notes.txt --thumbs");
        string outside = OperatingSystem.IsWindows() ? @"..\x" : "../x";   // this system's spelling (2026-10-07: it ran on Windows only for it)
        PushLine($"/view {outside} --thumbs");
        PushLine("/exit");

        string output = await RunAsync();

        string docs = Path.Combine(files, "docs");
        Assert.Equal([(docs, null), (docs, Path.Combine(docs, "square.bmp"))], opened);
        Assert.Equal(2, Count(output, ThumbsText.Opened(docs)));
        Assert.Contains(ThumbsText.KeysHere, output);
        Assert.Equal(2, Count(output, "  ✗ " + ChatScreen.ViewUsageError));
        Assert.Contains("  ✗ " + FileText.Missing("nope"), output);
        Assert.Contains("  ✗ " + FileText.NotAnImage("notes.txt"), output);
        Assert.Contains("  ✗ " + FileText.OutsideRoot(outside), output);
        Assert.Empty(_chat.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ComfyThumbs_OpensOnTheOutputFolder_MadeFirst_OrIsAnErrorWithoutAWindow(bool available)
    {
        _settings.Update(d => d.TtsOutput = false);
        var opened = new List<(string Folder, string? Select)>();
        if (available)
        {
            _openThumbs = (folder, select) => opened.Add((folder, select));
        }

        Directory.CreateDirectory(Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName));   // the output folder is no longer under it (2026-10-09)
        PushLine("/comfy thumbs");
        PushLine("/view . --thumbs");
        PushLine("/exit");

        string output = await RunAsync();

        string folder = Path.GetDirectoryName(ComfyPicture("x.png"))!;
        if (available)
        {
            Assert.Equal((folder, null), opened[0]);
            Assert.True(Directory.Exists(folder));
            Assert.Contains(ThumbsText.Opened(folder), output);
            Assert.Equal(2, opened.Count);
        }
        else
        {
            Assert.Contains("  ✗ " + ThumbsText.UnavailableHere, output);
        }
    }

    /// <summary><c>/comfy thumbs</c> and <c>/view &lt;folder&gt; --thumbs</c> under a reply: the window opens, its line lands in the reply, the reply runs on.</summary>
    [Fact]
    public async Task MidTurn_Thumbs_OpensTheWindow_TheReplyRunsOn()
    {
        var opened = new List<string>();
        _openThumbs = (folder, _) => opened.Add(folder);
        MidTurnFixture(i =>
        {
            if (i == 1)
            {
                PushLine("/comfy thumbs");
                PushLine("/view . --thumbs");
            }
        });

        string output = await RunAsync();

        Assert.Equal(2, opened.Count);
        Assert.Contains(ThumbsText.Opened(Path.GetDirectoryName(ComfyPicture("x.png"))!), output);
        Assert.DoesNotContain(ChatScreen.MidTurnDeferredNotice("/comfy"), output);
        Assert.DoesNotContain(ChatScreen.MidTurnDeferredNotice("/view"), output);
        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
        Assert.Single(_chat.Requests);
        Assert.Equal(MidTurnClass.Quick, ChatScreen.MidTurnPolicy(SlashCommand.View, "docs --thumbs"));
        Assert.Equal(MidTurnClass.Quick, ChatScreen.MidTurnPolicy(SlashCommand.Comfy, "thumbs"));
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.View, "--thumbs"));
    }

    /// <summary>
    /// The toolbar's 🪟 (2026-10-04, the user's ask): a double-click opens the browser on the ComfyUI output folder, the next closes
    /// it, as 🎞️ does the viewer; the typed <c>/comfy thumbs</c> only opens. 🧮 opens <c>/theme</c>'s picker, which wears it.
    /// </summary>
    [Fact]
    public async Task TheToolbarsWindow_OpensAndClosesTheComfyThumbs_AndTheAbacusOpensTheThemes()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ToolbarItems = [ToolbarItems.Themes, ToolbarItems.ComfyThumbs]; });
        _console.Profile.Height = 40;
        _console.Profile.Width = 240;
        _geometry = new ScreenGeometry(() => null, () => 100);   // an empty line: row 100, the rule 101, the hint row 102, the toolbar 103
        bool open = false;
        var opened = new List<string>();
        int closed = 0;
        _openThumbs = (folder, _) => { opened.Add(folder); open = true; };
        _closeThumbs = () => { bool was = open; open = false; closed += was ? 1 : 0; return was; };
        StepsWhenIdle(
            input => { input.PushClick(3, 103); input.PushClick(3, 103); },   // 🪟: opened
            input => { input.PushClick(3, 103); input.PushClick(3, 103); },   // 🪟 again: closed
            Line("/comfy thumbs"),                                            // typed: opened
            Line("/comfy thumbs"),                                            // typed again: brought forward, never closed
            input => { input.PushClick(0, 103); input.PushClick(0, 103); },   // 🧮: the theme picker
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(3, opened.Count);
        Assert.Equal(1, closed);
        Assert.True(open);
        Assert.Contains(ThumbsText.Closed, output);
        Assert.Contains(SettingsMenu.ThemeTitle, output);
        Assert.Contains("\n" + ScreenPane.ToolbarRow(ChatScreen.ThemeToolGlyph + " " + ChatScreen.ComfyThumbsToolGlyph, "", 239), output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// A pick in the browser moves the viewer without the keyboard and highlights the strip's tile; the viewer's keys and the strip's
    /// arrows move the browser — with the strip off too — and nothing answers back.
    /// </summary>
    [Fact]
    public async Task ThePicturesStayInStep_TheBrowserTheViewerAndTheStrip()
    {
        ComfyServer();
        PaneOf40Rows();
        var shown = new List<string>();
        var followed = new List<string>();
        _showInViewer = shown.Add;
        _followThumbs = followed.Add;
        StepsWhenIdle(
            Line("/imagine a cat --seed 5"),
            Line("/imagine a dog --seed 6"),
            input =>
            {
                // The browser's thread, as it were: the older picture picked; then the viewer's keys on the newer one.
                _running!.ThumbsPicked(ComfyPicture("pony-5.png"));
                _running!.ViewerBrowsed(ComfyPicture("pony-6.png"));
                input.Push(Keys.Right);   // the strip's arrow: the browser follows
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal([ComfyPicture("pony-5.png")], shown);
        Assert.Equal([ComfyPicture("pony-6.png"), ComfyPicture("pony-5.png")], followed);
        Assert.Contains(NeonSidekick.Comfy.ComfyText.StripSelectedHint(2, 2), output);
    }

    [Fact]
    public async Task ViewerBrowsed_MovesTheBrowser_WithTheStripOff()
    {
        _settings.Update(d =>
        {
            d.TtsOutput = false;
            d.ComfyPictureStrip = false;
        });
        var followed = new List<string>();
        _followThumbs = followed.Add;
        StepsWhenIdle(input =>
        {
            _running!.ViewerBrowsed(@"D:\pics\a.png");
            PushLine(input, "/exit");
        });

        await RunAsync();

        Assert.Equal([@"D:\pics\a.png"], followed);
    }

    /// <summary>
    /// The picture menu's Attach puts the picture on the line as a paste (the draft's next word apart), Print prints it as
    /// <c>/print</c> would, and a row's line lands in the chat — all from another thread, waking the idle line.
    /// </summary>
    [WindowsFact]
    public async Task TheMenusAttachPrintAndLines_ReachTheIdleLine()
    {
        _settings.Update(d => d.TtsOutput = false);
        string files = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(files);
        string picture = Path.Combine(files, "square.bmp");
        File.WriteAllBytes(picture, SmokeChecks.SolidBmp(4, 4));
        _chat.EnqueueText("A square.");
        StepsWhenIdle(
            _ =>
            {
                _running!.PictureReported(PictureMenuText.Edited("wrote square-edited.bmp"), false);
                _running!.PictureReported("square.bmp: Error: nope", true);
                _running!.PrintPicture(picture);
                _running!.AttachPicture(picture);
            },
            Line("what is this?"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(PictureMenuText.Edited("wrote square-edited.bmp"), output);
        Assert.Contains("  ✗ square.bmp: Error: nope", output);
        Assert.Equal(FakePrintSpooler.Laser, Assert.Single(_printSpooler.Jobs).Printer);
        var user = _chat.Requests[0].Last(m => m.Role == ChatRole.User);
        Assert.StartsWith(PasteBlocks.FileLabel(1, picture) + " what is this?", user.Text);   // its file named by its full path (2026-11-24, review #26)
        Assert.Single(user.Contents.OfType<DataContent>());
        Assert.Contains("[Image #1] what is this?", output);   // the transcript keeps the bare label
        Assert.DoesNotContain(PasteBlocks.FileLabel(1, picture), output);
    }

    /// <summary>
    /// A picture attached from a file outside the working directory names its full path to the model (2026-11-23, the user's ask: a model handed
    /// "[Image #1]" to set_splash_image and hunted for the file), and set_splash_image takes that path as written. The picture sits in the
    /// profile's images folder (a ComfyUI picture, the case in the user's log), which set_splash_image reads by its full path; a folder
    /// outside both the working directory and the images folder stays refused (2026-11-24: the test used one, and the sandbox held).
    /// </summary>
    [WindowsFact]
    public async Task AnAttachedPicture_OutsideTheWorkingDirectory_NamesItsFullPath_ThatSetSplashImageTakes()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ImageTools = true; });
        string outside = Path.Combine(_settings.ProfileImagesDirectory, "comfy");
        Directory.CreateDirectory(outside);
        string picture = Path.Combine(outside, "lucia.png");
        File.WriteAllBytes(picture, Fakes.FakeHeadlessBrowser.TinyPng);
        _chat.Enqueue(FakeChatClient.Call("c1", "set_splash_image", new Dictionary<string, object?> { ["path"] = picture }));
        _chat.EnqueueText("Done.");
        StepsWhenIdle(
            _ => _running!.AttachPicture(picture),
            Line("add this to my splash images"),
            Line("/exit"));

        await RunAsync();

        var user = _chat.Requests[0].Last(m => m.Role == ChatRole.User);
        Assert.StartsWith(PasteBlocks.FileLabel(1, picture) + " add this to my splash images", user.Text);
        Assert.True(File.Exists(Path.Combine(_settings.ProfileSplashDirectory, "lucia.png")));
    }

    /// <summary>
    /// The picture menu's Use as ComfyUI input… (2026-12-05) from a window's thread: the idle line fills with <c>/imagine</c> on the one
    /// workflow that takes a picture, as <c>/favorites</c>' row does; with no ComfyUI address, the same error <c>/favorites</c> gives.
    /// </summary>
    [Fact]
    public async Task TheMenusComfyInput_FillsTheIdleLine_OrSaysWhyNot()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ComfyUrl = "http://comfy.lan:8188"; d.ComfyWorkflowsOffered = ["edit"]; });
        File.WriteAllText(Path.Combine(_settings.ProfileComfyDirectory, "edit.json"),
            "{\"3\":{\"class_type\":\"KSampler\",\"inputs\":{\"seed\":\"{{seed}}\"}},\"6\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{prompt}}\"}},\"10\":{\"class_type\":\"LoadImage\",\"inputs\":{\"image\":\"{{image}}\"}}}");
        string files = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(files);
        string picture = Path.Combine(files, "cat.png");
        File.WriteAllBytes(picture, Fakes.FakeHeadlessBrowser.TinyPng);
        StepsWhenIdle(
            _ => _running!.ComfyInputPicture(picture),
            input =>
            {
                input.Push(Keys.Escape);                                         // the filled line cleared
                _settings.Update(d => d.ComfyUrl = "");
                _running!.ComfyInputPicture(picture);
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("/imagine edit --image \"" + picture + "\"", output);
        Assert.Contains("  ✗ " + NeonSidekick.Favorites.FavoritesText.NoComfyInput, output);
        Assert.Empty(_chat.Requests);
    }
}

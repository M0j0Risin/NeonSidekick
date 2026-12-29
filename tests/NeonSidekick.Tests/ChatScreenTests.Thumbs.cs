using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.Tests;

/// <summary>
/// The thumbnail browser on the screen (2026-10-04): <c>/view &lt;path&gt; --thumbs</c> (<c>/thumbs</c> until later that day), <c>/comfy
/// thumbs</c> opens it, and the chat keeps it, the viewer
/// and the strip on one picture; the picture menu's attach, print and lines arrive from a window's thread.
/// </summary>
public partial class ChatScreenTests
{
    private Action<string, string?>? _openThumbs;   // ThumbsWindow.Open: null = none, as off Windows
    private Action<string>? _followThumbs;          // ThumbsWindow.Follow: null = none
    private Action<string>? _showInViewer;          // PictureWindow.ShowQuietly: null = none
    private Action<string>? _moveViewer;            // PictureWindow.MoveOpen: null = none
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

    /// <summary>
    /// <c>/view</c> by a full path in the profile's images folder (2026-12-16, found on the Mac): the viewer, the browser, the transcript and
    /// a PDF all open it, a missing one is named, and a path that climbs out of the folder is refused as any outside path is. Until then each
    /// was refused with the model's sentence, "this tool cannot reach it".
    /// </summary>
    [Fact]
    public async Task View_AFullPathInTheImagesFolder_Opens_WhateverTheForm()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Width = 400;   // the temp path and the keys line on one row
        string comfy = Path.Combine(_settings.ProfileImagesDirectory, AppSettingsData.ComfyFolderName);
        Directory.CreateDirectory(comfy);
        string picture = Path.Combine(comfy, "square.bmp");
        File.WriteAllBytes(picture, SmokeChecks.SolidBmp(4, 4));
        string pdf = Path.Combine(comfy, "phone.pdf");
        File.WriteAllText(pdf, "%PDF-1.7\n%%EOF\n");
        string missing = Path.Combine(comfy, "nope.png");
        string climbing = Path.Combine(_settings.ProfileImagesDirectory, "..", "x.png");
        var pictures = new List<string>();
        var folders = new List<string>();
        var thumbs = new List<(string Folder, string? Select)>();
        _viewPicture = pictures.Add;
        _openViewer = folders.Add;
        _openThumbs = (folder, select) => thumbs.Add((folder, select));
        PushLine("/view " + picture);
        PushLine("/view " + comfy);
        PushLine("/view " + picture + " --thumbs");
        PushLine("/view --chat " + picture);
        PushLine("/view " + pdf);
        PushLine("/view " + missing);
        PushLine("/view " + climbing);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal([picture], pictures);
        Assert.Equal([comfy], folders);
        Assert.Equal([(comfy, picture)], thumbs);
        Assert.Contains("▀▀▀▀", output);
        Assert.Equal([pdf], _openedFiles);   // no Browser window here: its own program
        Assert.Contains("  ✗ " + FileText.Missing(missing), output);
        Assert.Contains("  ✗ " + FileText.OutsideRoot(climbing), output);
        Assert.DoesNotContain("this tool cannot reach it", output);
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
    /// A MIDI button's <c>/comfy thumbs</c> opens the browser on the <c>comfy</c> folder and its next press closes it, as a chord does its window (the toolbar's
    /// 🪟 did until 2026-12-29); the typed <c>/comfy thumbs</c> only opens. 🧮 (2026-10-04, the user's ask) opens <c>/theme</c>'s picker, which wears it.
    /// </summary>
    [Fact]
    public async Task AMidiButton_OpensAndClosesTheComfyThumbs_AndTheAbacusOpensTheThemes()
    {
        var fake = MidiFixture(pane: true);
        MidiBind(Fs80, "/comfy thumbs");
        _settings.Update(d => d.ToolbarItems = [ToolbarItems.Themes]);
        _console.Profile.Height = 40;
        _console.Profile.Width = 240;
        _geometry = new ScreenGeometry(() => null, () => 100);   // an empty line: row 100, the rule 101, the hint row 102, the toolbar 103
        bool open = false;
        var opened = new List<string>();
        int closed = 0;
        // A gate is judged once a read, and a press starts no new one: so the opened window sends the second press, and the closed one the typed line.
        _openThumbs = (folder, _) =>
        {
            opened.Add(folder);
            open = true;
            if (opened.Count == 1)
            {
                fake.Send("FS-4", MidiUp80);   // a held button is one press
                Assert.True(fake.Send("FS-4", MidiDown80));   // again: closed
            }
        };
        var input = Scripted();
        _closeThumbs = () =>
        {
            bool was = open;
            open = false;
            if (was)
            {
                closed++;
                Line("/comfy thumbs")(input);   // typed: opened
            }

            return was;
        };
        int step = 0;
        input.OnWait = () =>
        {
            if (step == 0)
            {
                step = 1;
                Press(fake, MidiDown80);   // opened
            }
            else if (step == 1 && opened.Count == 2 && AtTheLine)
            {
                step = 2;
                Line("/comfy thumbs")(input);   // typed again: brought forward, never closed
            }
            else if (step == 2 && opened.Count == 3 && AtTheLine)
            {
                step = 3;
                input.PushClick(0, 103);
                input.PushClick(0, 103);   // 🧮: the theme picker
            }
            else if (step == 3 && Output.Contains(SettingsMenu.ThemeTitle, StringComparison.Ordinal))
            {
                step = 4;
                input.Push(Keys.Escape);
            }
            else if (step == 4 && AtTheLine)
            {
                step = 5;
                Line("/exit")(input);
            }
        };

        string output = await RunAsync();

        Assert.Equal(3, opened.Count);
        Assert.Equal(1, closed);
        Assert.True(open);
        Assert.Contains(ThumbsText.Closed, output);
        Assert.Contains(SettingsMenu.ThemeTitle, output);
        Assert.Contains("\n" + ScreenPane.ToolbarRow(ChatScreen.ThemeToolGlyph, "", 239), output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// A pick in the browser moves an open viewer (never asks for one to be opened, 2026-12-20) without the keyboard and highlights the strip's tile; the viewer's keys and the strip's
    /// arrows move the browser — with the strip off too — and nothing answers back.
    /// </summary>
    [Fact]
    public async Task ThePicturesStayInStep_TheBrowserTheViewerAndTheStrip()
    {
        ComfyServer();
        PaneOf40Rows();
        var shown = new List<string>();
        var moved = new List<string>();
        var followed = new List<string>();
        _showInViewer = shown.Add;
        _moveViewer = moved.Add;
        _followThumbs = followed.Add;
        StepsWhenIdle(
            Line("/comfy imagine a cat --seed 5"),
            Line("/comfy imagine a dog --seed 6"),
            input =>
            {
                // The browser's thread, as it were: the older picture picked; then the viewer's keys on the newer one.
                _running!.ThumbsPicked(ComfyPicture("pony-5.png"));
                _running!.ViewerBrowsed(ComfyPicture("pony-6.png"));
                input.Push(Keys.Right);   // the strip's arrow: the browser follows
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal([ComfyPicture("pony-5.png")], moved);
        Assert.Empty(shown);
        Assert.Equal([ComfyPicture("pony-6.png"), ComfyPicture("pony-5.png")], followed);
        Assert.Contains(NeonSidekick.Comfy.ComfyText.StripSelectedHint(2, 2), output);
    }

    /// <summary>A pick on a favorites set moves the viewer on the set (review #35), through the set's own seam, which opens none either (2026-12-20).</summary>
    [Fact]
    public async Task APickOnAFavoritesSet_MovesTheViewerOnThatSet()
    {
        _settings.Update(d => d.TtsOutput = false);
        var single = new List<string>();
        var sets = new List<FavoriteSetOpen>();
        _showInViewer = single.Add;
        _moveViewer = single.Add;
        var before = ChatScreen.FavoritesMoveSet;
        ChatScreen.FavoritesMoveSet = sets.Add;
        try
        {
            StepsWhenIdle(input =>
            {
                _running!.ThumbsPicked(@"D:\pics\a.png", new FavoriteSetOpen("Cats", Select: @"D:\pics\a.png"));
                PushLine(input, "/exit");
            });

            await RunAsync();
        }
        finally
        {
            ChatScreen.FavoritesMoveSet = before;
        }

        var set = Assert.Single(sets);
        Assert.Equal(("Cats", @"D:\pics\a.png"), (set.Category, set.Select));
        Assert.Empty(single);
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
        Assert.Contains("[🖼️ #1] what is this?", output);   // the transcript keeps the bare label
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
    /// The picture menu's Use as ComfyUI input… (2026-12-05) from a window's thread: the idle line fills with <c>/comfy imagine</c> on the one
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

        Assert.Contains("/comfy imagine edit --image \"" + picture + "\"", output);
        Assert.Contains("  ✗ " + NeonSidekick.Favorites.FavoritesText.NoComfyInput, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// Under a reply (2026-12-07, the user's asks) the picture menu's Attach lands on the live row at once, an <c>[Image #N]</c> per picture
    /// at the caret, so a message typed after them and queued carries both; a print from the same menu still waits for the idle line.
    /// </summary>
    [WindowsFact]
    public async Task MidTurn_TheMenusAttach_LandsOnTheLiveRow_TheQueuedMessageCarriesThePictures_APrintWaits()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        string files = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(files);
        string first = Path.Combine(files, "one.bmp");
        string second = Path.Combine(files, "two.bmp");
        File.WriteAllBytes(first, SmokeChecks.SolidBmp(4, 4));
        File.WriteAllBytes(second, SmokeChecks.SolidBmp(4, 4));
        _chat.EnqueueText("One ", "two ", "three.");
        _chat.EnqueueText("Two squares.");
        int printedUnderTheReply = -1;
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (_chat.Requests.Count == 1 && i == 1)
            {
                // 2026-12-08, review #21: waits on the live row holding each picture (a paste is one private-use token there), never a
                // fixed delay (an empty attach queue only says the row work was taken, not done).
                int Pasted() => (_keys!.LiveRowTextForTests ?? "").Count(c => c is >= '\uE000' and <= '\uF8FF');
                _running!.AttachPicture(first);
                await WaitUntilAsync(() => Pasted() == 1);
                _running!.AttachPicture(second);
                _running!.PrintPicture(first);
                await WaitUntilAsync(() => Pasted() == 2);
                Assert.Equal(2, Pasted());
                printedUnderTheReply = _printSpooler.Jobs.Count;
                foreach (char c in "what are these?")
                {
                    _scripted!.Push(Keys.Char(c));
                }

                _scripted!.Push(Keys.Enter);
                await WaitUntilAsync(() => _scripted.Queued == 0);
                await Task.Delay(60, CancellationToken.None);
            }

            await Task.Delay(40, CancellationToken.None);
        };
        LinesWhenIdle("hi", "/exit");

        string output = await RunAsync();

        Assert.Equal(0, printedUnderTheReply);
        Assert.Single(_printSpooler.Jobs);
        Assert.Equal(2, _chat.Requests.Count);
        var user = _chat.Requests[1].Last(m => m.Role == ChatRole.User);
        Assert.StartsWith(PasteBlocks.FileLabel(1, first) + " " + PasteBlocks.FileLabel(2, second) + " what are these?", user.Text);
        Assert.Equal(2, user.Contents.OfType<DataContent>().Count());
        Assert.Contains(ChatScreen.QueuedRulePart(1), output);
    }

    /// <summary>
    /// An attach made as the reply ends (2026-12-07) lands once: the live row and the idle line drain the one queue, so whichever takes it,
    /// the next message carries one picture.
    /// </summary>
    [WindowsFact]
    public async Task MidTurn_AnAttachAsTheReplyEnds_LandsOnce()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        string files = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(files);
        string picture = Path.Combine(files, "square.bmp");
        File.WriteAllBytes(picture, SmokeChecks.SolidBmp(4, 4));
        _chat.EnqueueText("One ", "two ", "three.");
        _chat.EnqueueText("A square.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (_chat.Requests.Count == 1 && i == 2)
            {
                _running!.AttachPicture(picture);
            }

            return Task.CompletedTask;
        };
        LinesWhenIdle("hi", "what is this?", "/exit");

        await RunAsync();

        Assert.Equal(2, _chat.Requests.Count);
        var user = _chat.Requests[1].Last(m => m.Role == ChatRole.User);
        Assert.StartsWith(PasteBlocks.FileLabel(1, picture) + " what is this?", user.Text);
        Assert.DoesNotContain("[Image #2]", user.Text);
        Assert.Single(user.Contents.OfType<DataContent>());
    }

    /// <summary>
    /// Use as ComfyUI input… under a reply (2026-12-07, the user's asks): with two workflows the picker opens over the reply, the pick fills
    /// the live row with <c>/comfy imagine</c>, and the draft typed before it is kept for ↑ (here recalled and sent once the reply ends).
    /// </summary>
    [Fact]
    public async Task MidTurn_TheMenusComfyInput_PicksOverTheReply_FillsTheLiveRow_TheDraftKeptForUp()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ComfyUrl = "http://comfy.lan:8188"; d.ComfyWorkflowsOffered = ["edit", "remix"]; });
        const string flow = "{\"3\":{\"class_type\":\"KSampler\",\"inputs\":{\"seed\":\"{{seed}}\"}},\"6\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{prompt}}\"}},\"10\":{\"class_type\":\"LoadImage\",\"inputs\":{\"image\":\"{{image}}\"}}}";
        File.WriteAllText(Path.Combine(_settings.ProfileComfyDirectory, "edit.json"), flow);
        File.WriteAllText(Path.Combine(_settings.ProfileComfyDirectory, "remix.json"), flow);
        string files = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(files);
        string picture = Path.Combine(files, "cat.png");
        File.WriteAllBytes(picture, Fakes.FakeHeadlessBrowser.TinyPng);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One ", "two ", "three.");
        _chat.EnqueueText("Sent.");
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (_chat.Requests.Count == 1 && i == 1)
            {
                foreach (char c in "a cat")
                {
                    _scripted!.Push(Keys.Char(c));
                }

                // 2026-12-08, review #57: each step waits on what the screen shows, never a fixed delay.
                await WaitUntilAsync(() => _scripted!.Queued == 0 && Output.Contains("a cat", StringComparison.Ordinal));
                _running!.ComfyInputPicture(picture);
                await WaitUntilAsync(() => Output.Contains(NeonSidekick.Favorites.FavoritesText.ComfyPickTitle("cat.png"), StringComparison.Ordinal));
                Assert.Contains(NeonSidekick.Favorites.FavoritesText.ComfyPickTitle("cat.png"), Output, StringComparison.Ordinal);
                _scripted!.Push(Keys.Down, Keys.Enter);   // the second workflow
                await WaitUntilAsync(() => Output.Contains("/comfy imagine remix", StringComparison.Ordinal));
            }

            await Task.Delay(40, CancellationToken.None);
        };
        StepsWhenIdle(
            Line("hi"),
            input => input.Push(Keys.Escape, Keys.Escape),   // the completion list closed, then the filled row cleared at the idle line
            input => input.Push(Keys.Up, Keys.Up, Keys.Enter),   // past the cleared /comfy imagine line, the draft the fill set aside, recalled and sent
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(NeonSidekick.Favorites.FavoritesText.ComfyPickTitle("cat.png"), output);
        Assert.Contains("/comfy imagine remix --image \"" + picture + "\"", output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("a cat", _chat.Requests[1].Last(m => m.Role == ChatRole.User).Text);
    }
}

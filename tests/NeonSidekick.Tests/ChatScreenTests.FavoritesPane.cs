using NeonSidekick.App;
using NeonSidekick.Favorites;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.Tests;

/// <summary>
/// The Favorites pane's fixes (2026-11-29, the review of the favorites commits): the tab kept by kind (#10), the set buttons only on All and a
/// category's tab (#22), a folded category opened on its own page and read again (#40, #104), Keep this one refused on a missing twin (#98),
/// and 💖 heading the pane (the user's ask).
/// </summary>
public partial class ChatScreenTests
{
    private static readonly ConsoleKeyInfo LetterA = Keys.Alt('a');   // Alt since 2026-12-09 (Item #11): the pane types to filter

    // TwoPets with a's file gone: tabs All, pets, Missing (1).
    private (string A, string B) PetsOneMissing()
    {
        var (a, b) = TwoPets();
        File.Delete(a);
        return (a, b);
    }

    [Fact]
    public async Task ThePane_SetButtons_RefuseOnMissing_AndTheTabIsKept()
    {
        // #22: a set button on Missing is refused, not acted on every favorite; #10: the pane stays on Missing after it, so a second press is
        // refused again rather than attaching All.
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        PetsOneMissing();
        StepsWhenIdle(
            Line("/favorites"),
            input => input.Push(Keys.Right, Keys.Right, LetterA),   // Missing, then a
            Key(LetterA),
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(FavoritesText.SetNeedsATab, output);
        Assert.DoesNotContain("on the line", output);
    }

    [Fact]
    public async Task ThePane_OpensAFoldedCategory_OnItsOwnPage()
    {
        // #40: Show its pictures for a category folded under More opens its own page (the 💖 and the name, its rows), not All; Esc lands on More.
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        TwoPets();
        var store = new PictureFavorites(_settings.ProfileDirectory);
        for (int i = 1; i <= FavoritesMenu.MaxCategoryTabs; i++)
        {
            Assert.Equal(FavoriteOutcome.Done, store.AddCategory("c" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        Assert.Equal(FavoriteOutcome.Done, store.MoveCategory("pets", int.MaxValue));   // the ninth: folded
        StepsWhenIdle(
            Line("/favorites categories"),
            input => input.Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter),   // pets, the ninth
            input => input.Push(Keys.Down, Keys.Down, Keys.Enter),   // Show its pictures
            Key(Keys.Escape),   // back to More
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(FavoritesText.FoldedKeys, output);   // the folded category's own page
        Assert.Contains(FavoritesText.CategoryTitle("pets"), output);
        Assert.Contains(FavoritesText.MoreTab, output);
    }

    [Fact]
    public async Task ThePane_KeepOne_RefusesAMissingTwin()
    {
        // #98: on Duplicates, Enter on the missing one while its twin is there is refused (the one there would be unmarked).
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        var (a, b) = TwoPets();   // the same bytes: twins once fingerprinted
        var store = new PictureFavorites(_settings.ProfileDirectory);
        Assert.Equal(2, store.FillFingerprints(CancellationToken.None));
        File.Delete(a);
        PushLine("/favorites");
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Right);   // All, pets, Missing, Duplicates
        _console.Input.PushKey(Keys.Enter);   // a, the first by date: the missing one
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.KeepOneMissing, output);
        Assert.Equal(2, new PictureFavorites(_settings.ProfileDirectory).Snapshot().Count);
        Assert.True(File.Exists(b));
    }

    [Fact]
    public async Task ThePane_TellsTheWindows_ARenameAndADelete()
    {
        // #41: a window showing a category's set follows a rename in the pane, and a delete (null) shows every favorite.
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        TwoPets();
        var told = new List<(string From, string? To)>();
        var saved = ChatScreen.FavoritesSetRenamed;
        ChatScreen.FavoritesSetRenamed = (from, to) =>
        {
            lock (told)
            {
                told.Add((from, to));
            }
        };
        try
        {
            StepsWhenIdle(
                Line("/favorites categories"),
                input => input.Push(Keys.Down, Keys.Enter, Keys.Enter, new ConsoleKeyInfo('2', ConsoleKey.D2, false, false, false), Keys.Enter),   // pets (under New category…), Rename…, "pets2"
                input => input.Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter),   // pets2, Delete
                input => input.Push(Keys.Down, Keys.Enter),   // yes
                Key(Keys.Escape),   // the Categories page
                Key(Keys.Escape),   // the pane
                Line("/exit"));

            await RunAsync();
        }
        finally
        {
            ChatScreen.FavoritesSetRenamed = saved;
        }

        Assert.Equal([("pets", (string?)"pets2"), ("pets2", null)], told);
    }

    // The windows' seams caught for a test, and put back.
    private sealed class FavoritesWindows : IDisposable
    {
        private readonly (Action<FavoriteSetOpen>? Viewer, Action<FavoriteSetOpen>? Thumbs, Action<string, string?>? One, Action<string>? Picked) _before =
            (ChatScreen.FavoritesViewer, ChatScreen.FavoritesThumbs, ChatScreen.FavoritesThumbsQuietly, ChatScreen.FavoritesViewerQuietly);

        public System.Collections.Concurrent.ConcurrentQueue<(string Window, FavoriteSetOpen? Set, string? Picture)> Opened { get; } = new();

        public FavoritesWindows()
        {
            ChatScreen.FavoritesViewer = set => Opened.Enqueue(("viewer", set, null));
            ChatScreen.FavoritesThumbs = set => Opened.Enqueue(("thumbs", set, null));
            ChatScreen.FavoritesThumbsQuietly = (folder, picture) => Opened.Enqueue(("thumbs", null, Path.Combine(folder, Path.GetFileName(picture!))));
            ChatScreen.FavoritesViewerQuietly = picture => Opened.Enqueue(("viewer", null, picture));
        }

        public void Dispose() =>
            (ChatScreen.FavoritesViewer, ChatScreen.FavoritesThumbs, ChatScreen.FavoritesThumbsQuietly, ChatScreen.FavoritesViewerQuietly) = _before;
    }

    /// <summary>The pane's windows open without the keyboard, which stays in the pane (2026-12-19, the user's ask); a typed <c>/favorites view</c>'s takes it.</summary>
    [Fact]
    public async Task ThePanesWindows_OpenQuietly_TheTypedOnesDoNot()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        var (a, _) = TwoPets();
        new PictureFavorites(_settings.ProfileDirectory).FillFingerprints(CancellationToken.None);
        using var windows = new FavoritesWindows();
        StepsWhenIdle(
            Line("/favorites"),
            input => input.Push(Keys.Right, Keys.Alt('v'), Keys.Alt('t'), Keys.Alt('s')),   // pets: one pane, three sets
            input => input.Push(Keys.Enter, Keys.Enter, Keys.Enter, Keys.Down, Keys.Enter),   // a in the viewer, then in the thumbnails
            Key(Keys.Escape),
            Line("/favorites view pets"),
            Line("/favorites thumbs"),
            Line("/favorites show pets"),
            Line("/exit"));

        await RunAsync();

        Assert.Equal(
        [
            ("viewer", new FavoriteSetOpen("pets", Quiet: true), null),
            ("thumbs", new FavoriteSetOpen("pets", Quiet: true), null),
            ("viewer", new FavoriteSetOpen("pets", Slides: true, Quiet: true), null),
            ("viewer", null, a),   // the pane's own pick, which stops a show (2026-12-20, the review series' #8)
            ("thumbs", null, a),
            ("viewer", new FavoriteSetOpen("pets"), null),
            ("thumbs", new FavoriteSetOpen(null), null),
            ("viewer", new FavoriteSetOpen("pets", Slides: true), null),
        ], windows.Opened);
        Assert.Empty(_shotsShown);   // never the shots' opener, which leaves a show running
    }

    /// <summary>Over a reply the window opens at once with the pane still up, nothing left for the reply's end.</summary>
    [Fact]
    public async Task ThePanesWindows_UnderAReply_OpenAtOnce()
    {
        var (a, _) = TwoPets();
        new PictureFavorites(_settings.ProfileDirectory).FillFingerprints(CancellationToken.None);
        using var windows = new FavoritesWindows();
        MidTurnHeldFixture(async ct =>
        {
            PushLine("/favorites");
            await UntilAsync(() => Output.Contains(FavoritesText.AttachButton, StringComparison.Ordinal), ct);
            Scripted().Push(Keys.Alt('v'), Keys.Enter, Keys.Enter);
            await UntilAsync(() => windows.Opened.Count == 2, ct);
            Scripted().Push(Keys.Escape);
        });

        string output = await RunAsync();

        Assert.Equal([("viewer", new FavoriteSetOpen(null, Quiet: true), null), ("viewer", null, a)], windows.Opened);
        Assert.Empty(_shotsShown);
        Assert.DoesNotContain(FavoritesText.AfterTheReply, output);
        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
    }

    // The file browser's seam caught for a test, and put back (2026-12-20).
    private sealed class FileBrowser : IDisposable
    {
        private readonly Func<string, Task<string?>>? _before = ChatScreen.FavoritesReveal;

        public System.Collections.Concurrent.ConcurrentQueue<string> Shown { get; } = new();

        public FileBrowser() => ChatScreen.FavoritesReveal = path =>
        {
            Shown.Enqueue(path);
            return Task.FromResult<string?>(null);
        };

        public void Dispose() => ChatScreen.FavoritesReveal = _before;
    }

    /// <summary>Alt+E in both panes shows the highlighted picture in the system's file browser (2026-12-20), at once over a reply too, with nothing left for its end.</summary>
    [Theory]
    [InlineData("/favorites", false)]
    [InlineData("/favorites", true)]
    [InlineData("/comfy browse", false)]
    [InlineData("/comfy browse", true)]
    public async Task ShowInTheFileBrowser_FromEachPane_OverAReplyToo(string command, bool underAReply)
    {
        PicturesFixture();
        bool favorites = command == "/favorites";
        string picture = favorites ? TwoPets().A : Pictures(Path.Combine(_settings.ProfileImagesDirectory, "comfy"), "one.png")[0];
        new PictureFavorites(_settings.ProfileDirectory).FillFingerprints(CancellationToken.None);
        using var browser = new FileBrowser();
        if (underAReply)
        {
            MidTurnHeldFixture(async ct =>
            {
                PushLine(command);
                await UntilAsync(() => Output.Contains(FavoritesText.AttachButton, StringComparison.Ordinal), ct);
                Scripted().Push(Keys.Alt('e'));
                await UntilAsync(() => !browser.Shown.IsEmpty, ct);
                Scripted().Push(Keys.Escape);
            });
        }
        else
        {
            StepsWhenIdle(Line(command), input => input.Push(Keys.Alt('e')), Key(Keys.Escape), Line("/exit"));
        }

        string output = await RunAsync();

        Assert.Equal([picture], browser.Shown);
        Assert.DoesNotContain(FavoritesText.AfterTheReply, output);
        Assert.DoesNotContain(PicturesText.AfterTheReply, output);
    }

    /// <summary>The pane's set copy asks, and a yes copies into the working folder it named; a typed <c>/favorites copy</c> never asks (2026-12-19).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CopyingASet_FromThePane_Asks_TypedItDoesNot(bool pane)
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        TwoPets();
        Action<Fakes.ScriptedInput>[] steps = pane
            ? [Line("/favorites"), Key(Keys.Right), Key(Keys.Alt('y')), input => input.Push(Keys.Down, Keys.Enter), Line("/exit")]
            : [Line("/favorites copy pets"), Line("/exit")];
        StepsWhenIdle(steps);

        string output = await RunAsync();

        Assert.Equal(pane, output.Contains("Copy 2 favorites from pets into ", StringComparison.Ordinal));
        Assert.Contains(FavoritesText.CopySummary("pets", null, 2, 0, 0, 0, FavoritesText.TheWorkingFolder), output);
    }

    /// <summary>
    /// A yes given under a reply is done when it ends (2026-12-19), in the folder its question named: a working folder changed meanwhile stops it, said.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACopyWaitingForTheReply_IsMadeOnlyInTheFolderItNamed(bool changed)
    {
        TwoPets();
        string other = Path.Combine(_settings.ProfileDirectory, "elsewhere");
        Directory.CreateDirectory(other);
        MidTurnHeldFixture(async ct =>
        {
            PushLine("/favorites");
            await UntilAsync(() => Output.Contains(FavoritesText.AttachButton, StringComparison.Ordinal), ct);
            Scripted().Push(Keys.Right, Keys.Alt('y'), Keys.Down, Keys.Enter);
            await UntilAsync(() => Output.Contains(FavoritesText.AfterTheReply, StringComparison.Ordinal), ct);
            if (changed)
            {
                _settings.Update(d => d.WorkingDirectory = other);
            }
        });

        string output = await RunAsync();

        Assert.Contains(FavoritesText.AfterTheReply, output);
        Assert.Equal(changed, output.Contains("not copied: the working folder is no longer ", StringComparison.Ordinal));
        Assert.Equal(!changed, output.Contains(" copied to " + FavoritesText.TheWorkingFolder, StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(other, "a.png")));
    }

    [Fact]
    public async Task ThePane_IsHeadedBy_TheHeart_AndOneSpace()
    {
        // The user's ask (2026-11-29): "💖 Favorites", the glyph, exactly one space, the word; the toolbar item that opens it wears the same glyph.
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        TwoPets();
        PushLine("/favorites");
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.PaneGlyph + " Favorites", output);
        Assert.Equal(FavoritesText.PaneGlyph, ChatScreen.FavoritesToolGlyph);
    }
}

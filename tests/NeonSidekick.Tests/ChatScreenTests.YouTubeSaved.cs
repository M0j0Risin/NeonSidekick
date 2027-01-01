using System.Net;
using NeonSidekick.App;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.YouTube;

namespace NeonSidekick.Tests;

/// <summary>
/// The saved videos' pane since 2027-01-01 (the user's four gaps): adding from it by link, id, words or Enter alone, marking a row watched and
/// rewinding it, and every length filled in while it is open.
/// </summary>
public partial class ChatScreenTests
{
    private YouTubeLibrary SavedPaneFixture(bool key = false, bool window = true)
    {
        YouTubeFixture(key, window);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        return new YouTubeLibrary(_settings.ProfileDirectory, _time);
    }

    // Alt+A, the text, Enter.
    private void PushAdd(string text)
    {
        _console.Input.PushKey(Keys.Alt('a'));
        foreach (char c in text)
        {
            _console.Input.PushKey(Keys.Char(c));
        }

        _console.Input.PushKey(Keys.Enter);
    }

    [Fact]
    public async Task SavedPane_TheEmptyList_AddsALink_AndTheLastOneRemovedLeavesItOpen()
    {
        var library = SavedPaneFixture();
        PushLine("/youtube");
        _console.Input.PushKey(Keys.Alt('w'));             // nothing to mark, rewind or clear
        _console.Input.PushKey(Keys.Alt('r'));
        _console.Input.PushKey(Keys.Alt('c'));
        PushAdd("https://youtu.be/jNQXAC9IVRw");
        _console.Input.PushKey(Keys.Delete);
        _console.Input.PushKey(Keys.Down);                 // Yes
        _console.Input.PushKey(Keys.Enter);
        PushAdd("https://example.com/watch");              // a link is never searched for
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("▸ " + YouTubeText.EmptyRow, output);
        Assert.Contains(YouTubeText.AddCaption(null), output);
        Assert.Contains("Saved \"Me at the zoo\"; it resumes where it is left.", output);
        Assert.Contains("1 video · 1 not played", output);
        Assert.Contains("Removed \"Me at the zoo\" from the saved videos.", output);
        Assert.Contains(YouTubeText.NotAVideo("https://example.com/watch")["Error: ".Length..], output);
        Assert.Empty(library.List());
        Assert.DoesNotContain(_http.Requests, r => r.Uri.AbsolutePath == "/results");
    }

    /// <summary>An eleven-letter word reads as an id: known it is saved, unknown it is searched for, and the picker's Esc comes back to the list.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SavedPane_ABareId_IsLookedUp_ThenSearchedFor(bool known)
    {
        if (!known)
        {
            _http.Map("https://www.youtube.com/oembed", HttpStatusCode.NotFound, "Not Found");
        }

        var library = SavedPaneFixture();
        _http.Map("https://www.youtube.com/results", HttpStatusCode.OK, YouTubeFixtureFile("results-videos.html"), "text/html");
        PushLine("/youtube");
        PushAdd("documentary");
        if (!known)
        {
            _console.Input.PushKey(Keys.Char('s'));        // the first hit
            _console.Input.PushKey(Keys.Escape);           // back to the saved list, on it
        }

        _console.Input.PushKey(Keys.Alt('w'));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        var saved = Assert.Single(library.List());
        Assert.Equal(known, saved.Id == "documentary");
        Assert.True(saved.Watched);                        // the cursor was on the new one
        Assert.Equal(!known, output.Contains(YouTubeText.PickTitle("documentary"), StringComparison.Ordinal));
    }

    /// <summary>Words search; with no video window the picker still saves, and Enter says there is none to play in. A filter that hides the new one goes.</summary>
    [Fact]
    public async Task SavedPane_Words_OpenThePicker_WithoutAWindowToo_AndAFilterThatHidesTheNewOneGoes()
    {
        var library = SavedPaneFixture(key: true, window: false);
        library.Add("zzzzzzzzzzz", "Qqqq", "someone", 60);
        PushLine("/youtube");
        _console.Input.PushKey(Keys.Char('q'));            // the filter: the one row
        PushAdd("big buck bunny");
        _console.Input.PushKey(Keys.Enter);                // no window
        _console.Input.PushKey(Keys.Char('s'));
        _console.Input.PushKey(Keys.Escape);
        _console.Input.PushKey(Keys.Alt('r'));
        _console.Input.PushKey(Keys.Escape);               // no filter left to clear
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(YouTubeText.PickTitle("big buck bunny"), output);
        Assert.Contains(YouTubeText.NoWindowHere, output);
        Assert.Equal(["zzzzzzzzzzz", "aqz-KE-bpKQ"], library.List().Select(v => v.Id));
        Assert.Contains("\"Big Buck Bunny 60fps 4K - Official Blender Foundation Short Film\" is at its start already.", output);
    }

    /// <summary>Enter's play from the add's picker comes back to the saved list with the player's answer, and Enter alone then saves the one playing.</summary>
    [Fact]
    public async Task SavedPane_EnterAlone_SavesTheOnePlaying_WhichTheCaptionNames()
    {
        var library = SavedPaneFixture(key: true);
        PushLine("/youtube");
        PushAdd("big buck bunny");
        _console.Input.PushKey(Keys.Enter);                // plays the first hit
        PushAdd("");
        PushAdd("");
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal("aqz-KE-bpKQ", Assert.Single(_videoPlayer!.Plays).VideoId);
        Assert.Contains("Enter alone saves the one playing, \"Big Buck Bunny", output);
        Assert.Contains("is saved already (not played · 10:35).", output);   // the second time
        Assert.Equal("aqz-KE-bpKQ", Assert.Single(library.List()).Id);
    }

    [Fact]
    public async Task SavedPane_EnterAlone_WithNothingPlaying_SaysSo_AndEscTypesNothing()
    {
        var library = SavedPaneFixture();
        PushLine("/youtube");
        PushAdd("");
        _console.Input.PushKey(Keys.Alt('a'));
        _console.Input.PushKey(Keys.Escape);               // the line, not the pane
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(YouTubeText.NothingToSave, output);
        Assert.Empty(library.List());
    }

    /// <summary><c>w</c> both ways and <c>r</c>, each under a typed filter too; the one open in the player keeps its own place.</summary>
    [Fact]
    public async Task SavedPane_WatchedAndRewind_ActOnTheRow_ButNotTheOnePlaying()
    {
        var library = SavedPaneFixture();
        library.Add("aqz-KE-bpKQ", "Big Buck Bunny", "Blender", 635, 100);
        library.Add("jNQXAC9IVRw", "Me at the zoo", "jawed", 870, 273);
        PushLine("/youtube play aqz-KE-bpKQ");
        PushLine("/youtube");
        _console.Input.PushKey(Keys.Alt('w'));             // the bunny, playing
        _console.Input.PushKey(Keys.Alt('r'));
        foreach (char c in "zoo")
        {
            _console.Input.PushKey(Keys.Char(c));
        }

        _console.Input.PushKey(Keys.Alt('r'));
        _console.Input.PushKey(Keys.Alt('w'));
        _console.Input.PushKey(Keys.Alt('w'));
        _console.Input.PushKey(Keys.Escape);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(YouTubeText.MarkWhilePlaying(library.Find("aqz-KE-bpKQ")!)["Error: ".Length..], output);
        Assert.Contains("Rewound \"Me at the zoo\"; it was at 4:33.", output);
        Assert.Contains("Marked \"Me at the zoo\" watched.", output);
        Assert.Contains("watched · 14:30", output);
        Assert.Contains("Marked \"Me at the zoo\" not watched.", output);
        Assert.Equal((false, 0.0), (library.Find("jNQXAC9IVRw")!.Watched, library.Find("jNQXAC9IVRw")!.Position));
        Assert.False(library.Find("aqz-KE-bpKQ")!.Watched);
    }

    /// <summary>The missing lengths are looked up while the list is open and drawn by its watch, the cursor staying on its video; a length known is not asked about.</summary>
    [Fact]
    public async Task SavedPane_FillsInTheLengths_AndStaysOnItsRow()
    {
        var library = SavedPaneFixture();
        _http.Map("https://www.youtube.com/watch?v=jNQXAC9IVRw", HttpStatusCode.OK, YouTubeFixtureFile("watch.html"), "text/html");
        library.Add("aqz-KE-bpKQ", "Big Buck Bunny", "Blender", 635);
        library.Add("jNQXAC9IVRw", "Me at the zoo", "jawed");
        bool opened = false, drawn = false;
        int waits = 0;
        var input = Scripted();
        input.OnWait = () =>
        {
            waits++;
            if (waits == 1)
            {
                PushLine(input, "/youtube");
            }
            else if (!opened && Output.Contains("2 videos · 2 not played", StringComparison.Ordinal))
            {
                opened = true;
                input.Push(Keys.Down);
                SpinWait.SpinUntil(() => library.Find("jNQXAC9IVRw")!.Duration > 0, TimeSpan.FromSeconds(10));
                _time.Advance(YouTubeSavedMenu.WatchEvery);
            }
            else if (!drawn && Output.Contains("▸ Me at the zoo   jawed    not played · 0:19", StringComparison.Ordinal))
            {
                drawn = true;
                input.Push(Keys.Escape);
                PushLine(input, "/exit");
            }
            else if (waits > 400)
            {
                input.OnWait = null;
                input.Push(Keys.Escape);
                PushLine(input, "/exit");
            }
            else if (opened)
            {
                _time.Advance(YouTubeSavedMenu.WatchEvery);
            }
        };

        await RunAsync(input);

        Assert.True(drawn);
        Assert.Equal("jNQXAC9IVRw", Assert.Single(_http.Requests, r => r.Uri.AbsolutePath == "/watch").Uri.Query.Split('=', '&')[1]);
    }

    /// <summary>The list printed without a pane: its first line names it, since there is no title over it.</summary>
    [Fact]
    public async Task SavedList_Printed_LeadsWithItsName()
    {
        var library = SavedPaneFixture();
        _geometry = null;
        library.Add("aqz-KE-bpKQ", "Big Buck Bunny", "Blender", 635);
        PushLine("/youtube list");
        PushLine("/exit");

        Assert.Contains("  · 📺 Saved videos: 1 video · 1 not played", await RunAsync());
    }
}

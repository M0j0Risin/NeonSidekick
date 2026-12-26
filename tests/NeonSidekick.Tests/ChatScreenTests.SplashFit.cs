using NeonSidekick.App;
using NeonSidekick.Images;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The welcome splash's place in the window (2026-12-26, the user's ask): the spare rows split above and below the whole picture, and the
/// picture fitted again when the window is resized, once the size holds.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>The transcript with the splash on it: its rows as text, the picture's first and last row, its width, its id.</summary>
    private sealed record SplashShot(string[] Rows, int First, int Last, int Width, int? Id)
    {
        public int Height => First < 0 ? 0 : Last - First + 1;

        /// <summary>The blank rows straight above the picture.</summary>
        public int Above => Rows.Take(Math.Max(0, First)).Reverse().TakeWhile(row => row.Trim().Length == 0).Count();
    }

    private SplashShot Shot()
    {
        var (lines, id) = _running!.SplashForTests;
        string[] rows = [.. lines.Select(TextFind.LineText)];
        int first = Array.FindIndex(rows, row => row.Contains('▀'));
        int last = Array.FindLastIndex(rows, row => row.Contains('▀'));
        return new SplashShot(rows, first, last, first < 0 ? 0 : rows[first].Count(c => c == '▀'), id);
    }

    /// <summary>The window at another size, held long enough for the pane to say so.</summary>
    private void ResizeTo(int width, int height)
    {
        _console.Profile.Width = width;
        _console.Profile.Height = height;
        _time.Advance(ScreenPane.Tick * 4);
    }

    private void SplashFitFixture(params (int Width, int Height)[] sizes)
    {
        _settings.Update(d => d.TtsOutput = false);
        PaneOf40Rows();
        SplashOf(sizes);
    }

    [WindowsFact]
    public async Task SplashFit_AWidePicture_StandsInTheMiddle_ATallOneTakesEveryRow()
    {
        SplashFitFixture((2380, 100), (100, 4000));
        _random = new Random(7);
        var shots = new List<SplashShot>();
        StepsWhenIdle(input => { shots.Add(Shot()); input.Push(Keys.Right); }, input => { shots.Add(Shot()); PushLine(input, "/exit"); });

        await RunAsync();

        var wide = shots.Single(s => s.Width == 238);
        var tall = shots.Single(s => s.Width != 238);
        Assert.Equal(5, wide.Height);
        Assert.Equal((tall.Height - 5) / 2, wide.Above);   // the tall one's rows are the room: half the spare ones above
        Assert.InRange(tall.Height, 30, 33);
        Assert.Equal(0, tall.Above);
    }

    [WindowsFact]
    public async Task SplashFit_AResize_FitsThePictureAgain_TheDraftTheIdAndTheWebEntryKept()
    {
        SplashFitFixture((2380, 1000));
        var shots = new List<SplashShot>();
        var entries = new List<WebEntry>();
        _chat.EnqueueText("Hello.");
        StepsWhenIdle(
            input => { shots.Add(Shot()); entries.AddRange(SplashEntries()); foreach (char c in "hi") { input.Push(Keys.Char(c)); } },
            _ => ResizeTo(120, 40),
            _ => { shots.Add(Shot()); ResizeTo(200, 60); },
            input => { shots.Add(Shot()); entries.AddRange(SplashEntries()); input.Push(Keys.Enter); },
            Line("/exit"));

        await RunAsync();

        Assert.Equal(3, shots.Count);
        Assert.Equal(118, shots[1].Width);
        Assert.Equal(198, shots[2].Width);
        Assert.All(shots, s => Assert.Equal(1, s.Rows.Count(row => row.Contains(ScreenMarker))));
        Assert.All(shots, s => Assert.True(s.First > Array.FindIndex(s.Rows, row => row.Contains(ScreenMarker))));
        Assert.Single(shots.Select(s => s.Id).Distinct());
        Assert.Equal([SplashName(0)], _splashLoads);   // never read again
        Assert.Equal(2, entries.Count);
        Assert.Equal(entries[0].Seq, entries[1].Seq);
        Assert.Equal("hi", UserText(Assert.Single(_chat.Requests)));   // the draft outlived both
    }

    [WindowsFact]
    public async Task SplashFit_ANarrowerWindow_KeepsTheConnectsLineUnderIt_Once_AndCentersOverIt()
    {
        SplashFitFixture((2380, 400));
        _settings.Update(d => { d.LlmServers = []; d.LlmUrl = ""; });
        string line = "✗ " + LlmSession.NoServerLine;
        var shots = new List<SplashShot>();
        StepsWhenIdle(
            Key(Keys.Escape),   // the Connect a model page
            _ => { shots.Add(Shot()); ResizeTo(160, 40); },
            input => { shots.Add(Shot()); PushLine(input, "/exit"); });

        await RunAsync();

        Assert.Equal([238, 158], shots.Select(s => s.Width));
        Assert.All(shots, s =>
        {
            Assert.StartsWith(line[..20], s.Rows[s.Last + 1].Trim());   // right under the picture
            Assert.Equal(1, s.Rows.Count(row => row.Contains(line[..20])));
            Assert.True(s.Above > 0);
        });
        Assert.True(shots[1].Above > shots[0].Above);   // a smaller picture, more to split
    }

    [WindowsFact]
    public async Task SplashFit_AfterAProfileSwitch_KeepsTheNoticeAboveIt()
    {
        SplashFitFixture((2380, 400));
        WorkProfile("http://127.0.0.1:1234/v1");
        string notice = SettingsMenu.SwitchedNotice("work");
        var shot = new List<SplashShot>();
        StepsWhenIdle(Line("/profile work"), _ => ResizeTo(160, 40), input => { shot.Add(Shot()); PushLine(input, "/exit"); });

        await RunAsync();

        var after = Assert.Single(shot);
        Assert.Equal(158, after.Width);
        int at = Array.FindIndex(after.Rows, row => row.Contains(notice));
        Assert.InRange(at, 0, after.First - 1);
        Assert.Equal(1, after.Rows.Count(row => row.Contains(notice)));
    }

    [WindowsFact]
    public async Task SplashFit_ATooSmallWindow_LeavesIt_AndALargerOneFitsItAgain()
    {
        SplashFitFixture((2380, 400));
        var shots = new List<SplashShot>();
        StepsWhenIdle(
            _ => ResizeTo(240, 6),
            _ => ResizeTo(120, 40),
            input => { shots.Add(Shot()); PushLine(input, "/exit"); });

        var log = await SplashLogAsync(async () => await RunAsync());

        Assert.Contains(SplashImages.LeftLogLine(240, 6), log);
        Assert.Contains(SplashImages.FittedLogLine(120, 40), log);
        Assert.Equal(118, Assert.Single(shots).Width);
    }

    [WindowsFact]
    public async Task SplashFit_WithAPaneOpen_WaitsUntilItCloses()
    {
        SplashFitFixture((2380, 400));
        int whileOpen = -1;
        int after = -1;
        StepsWhenIdle(
            input => { input.PushClick(3, 102); input.PushClick(3, 102); },   // the hint row: the status bar's page
            input => { ResizeTo(160, 40); whileOpen = Shot().Width; input.Push(Keys.Escape); },
            Key(Keys.Escape),
            Key(Keys.Escape),
            input => { after = Shot().Width; PushLine(input, "/exit"); });

        await RunAsync();

        Assert.NotEqual(158, whileOpen);
        Assert.Equal(158, after);
    }

    [WindowsFact]
    public async Task SplashFit_AfterTheFirstLine_OrWithTheRobot_DoesNothing()
    {
        SplashFitFixture((2380, 400));
        _chat.EnqueueText("Hello.");
        StepsWhenIdle(Line("hi"), input => { ResizeTo(160, 40); PushLine(input, "/exit"); });
        var log = await SplashLogAsync(async () => await RunAsync());
        Assert.DoesNotContain(log, l => l.Contains("160 × 40", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SplashFit_TheRobot_HasNoPictureToFit()
    {
        RobotSplashOn();
        StepsWhenIdle(input => { RobotRuns(); ResizeTo(160, 40); PushLine(input, "/exit"); });
        var log = await SplashLogAsync(async () => await RunAsync());
        Assert.DoesNotContain(log, l => l.Contains("160 × 40", StringComparison.Ordinal));
    }

    [WindowsFact]
    public async Task SplashFit_AMidiButtonsLine_IsKeptUnderIt_AndItsTurnLeavesTheSplashAlone()
    {
        var fake = MidiFixture(pane: true);
        SplashFitFixture((2380, 400));
        MidiBind(Fs80, "/echo the pedal spoke");
        Directory.CreateDirectory(Path.Combine(_settings.ProfileDirectory, "commands"));
        File.WriteAllText(Path.Combine(_settings.ProfileDirectory, "commands", "pedal.md"), "Say hello.");
        MidiBind(Fs81, "/pedal");
        _chat.EnqueueText("Hello.");
        var shots = new List<SplashShot>();
        GatedSteps(
            Now(_ => Press(fake, MidiDown80)),
            Shown("the pedal spoke", _ => ResizeTo(160, 40)),
            Now(_ => { shots.Add(Shot()); Assert.True(fake.Send("FS-4", MidiDown81)); }),
            Shown("Hello.", _ => ResizeTo(120, 40)),
            Now(input => { shots.Add(Shot()); PushLine(input, "/exit"); }));

        var log = await SplashLogAsync(async () => await RunAsync());

        Assert.Equal(158, shots[0].Width);
        Assert.Contains("the pedal spoke", shots[0].Rows[(shots[0].Last + 1)..].Single(row => row.Contains("the pedal spoke")));
        Assert.Contains(SplashImages.LeftLogLine(120, 40), log);
        Assert.Contains(shots[^1].Rows, row => row.Contains("Hello."));   // the reply still there
    }

    /// <summary>The strip's rows are the picture's to leave while it holds one (a theme change before the first message), and its to take once a switch emptied it.</summary>
    [WindowsFact]
    public async Task SplashFit_ThePictureStrip_TakesItsRows_OnlyWhileItHoldsAPicture()
    {
        ComfyServer();
        SplashFitFixture((100, 4000));
        WorkProfile("http://127.0.0.1:1234/v1");
        var shots = new List<SplashShot>();
        StepsWhenIdle(
            input => { shots.Add(Shot()); PushLine(input, "/comfy imagine a cat --seed 5"); },
            Line("/theme paper"),
            input => { shots.Add(Shot()); PushLine(input, "/profile work"); },
            input => { shots.Add(Shot()); PushLine(input, "/exit"); });

        await RunAsync();

        Assert.Equal(3, shots.Count);
        Assert.InRange(shots[0].Height - shots[1].Height, ScreenPane.StripPaneRows, ScreenPane.StripPaneRows + 2);
        // The switched notice and work's own bars take a few rows; the emptied strip's are the picture's again.
        Assert.InRange(shots[2].Height, shots[0].Height - (ScreenPane.StripPaneRows - 2), shots[0].Height);
    }

    [WindowsFact]
    public async Task SplashFit_ADoubleClickOnABlankRow_OpensNothing()
    {
        SplashFitFixture((2380, 100));
        int height = 0;
        StepsWhenIdle(input => { height = Shot().Height; DoubleClickDown(120)(input); }, Line("/exit"));

        await RunAsync();

        Assert.Equal(5, height);
        Assert.Equal(height, _openedFiles.Count);   // every row over the draft was tried: the picture's opened it, the blank ones nothing
    }
}

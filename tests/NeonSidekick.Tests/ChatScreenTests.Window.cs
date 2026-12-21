using System.Reflection;
using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/window</c> (2026-12-20, the user's ask): <c>size</c> or nothing shows the terminal window's size as since 2026-09-19; <c>reset</c> closes the
/// app's own windows first, then forgets every remembered place, so a place a window writes while closing is gone too.
/// </summary>
public partial class ChatScreenTests
{
    private Func<int>? _closeWindows;   // Program's CloseAppWindows: null = none
    private Func<TimeSpan, bool>? _waitLiveClosed;   // PictureWindow.WaitLiveClosed: null = none

    /// <summary>Every window place in <see cref="AppSettingsData"/>: its <c>int?</c> properties named <c>…Left</c> or <c>…Top</c> (tests may reflect).</summary>
    internal static PropertyInfo[] WindowPlaceProperties() =>
        [.. typeof(AppSettingsData).GetProperties()
            .Where(p => p.PropertyType == typeof(int?) && (p.Name.EndsWith("Left", StringComparison.Ordinal) || p.Name.EndsWith("Top", StringComparison.Ordinal)))];

    private void SetEveryWindowPlace(int value) =>
        _settings.Update(d =>
        {
            foreach (var place in WindowPlaceProperties())
            {
                place.SetValue(d, value);
            }
        });

    /// <summary>
    /// Two windows from Program's closer and the Browser window closed as the user's close: three counted, the Browser window told to forget its place
    /// (2026-12-21, the review series' #1: its close's last write can land after the forget, so it writes none), every place null afterwards,
    /// including the ones the other windows wrote as they closed (the order: close first, then forget).
    /// </summary>
    [Fact]
    public async Task WindowReset_ClosesTheWindowsFirst_ThenForgetsEveryPlace()
    {
        _console.Profile.Width = 200;
        SetEveryWindowPlace(40);
        int closes = 0;
        _closeWindows = () =>
        {
            closes++;
            _settings.Update(d => (d.ViewerLeft, d.LogWindowTop) = (5, 6));   // written while closing, as the real windows do
            return 2;
        };
        var browser = new FakeBrowserWindow { CloseAsUserAnswer = BrowserCloseOutcome.Closing };
        browser.OnUserClose = () => _settings.Update(d => d.BrowserWindowLeft = 7);   // a close that kept its place would write this
        _browserWindow = browser;
        PushLine("/window reset");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(1, closes);
        Assert.Equal(1, browser.UserCloses);
        Assert.True(browser.LastForgetPlace);
        Assert.Contains("  · " + WindowText.ResetNotice(3), output);
        Assert.Contains("Closed 3 windows;", WindowText.ResetNotice(3), StringComparison.Ordinal);
        Assert.Equal(16, WindowPlaceProperties().Length);
        Assert.All(WindowPlaceProperties(), place => Assert.Null(place.GetValue(_settings.Current)));
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// The camera's live window (2026-12-20, the review series' #1): its end is only posted, and its close writes its place, so the reset waits for it
    /// (the fake writes the place when waited for, as the real close does on its own thread) and only then forgets: the place is null afterwards.
    /// </summary>
    [Fact]
    public async Task WindowReset_WaitsForTheLiveWindowsClose_BeforeForgetting()
    {
        _console.Profile.Width = 200;
        _cameraSystem = new FakeCameraSystem();
        _settings.Update(d => d.TtsOutput = false);
        SetEveryWindowPlace(40);
        var view = new FakeLiveView();
        _liveView = (_, _) => view;
        var waits = new List<TimeSpan>();
        _waitLiveClosed = timeout =>
        {
            Assert.True(view.Disposed);   // waited for only after the use's end
            waits.Add(timeout);
            _settings.Update(d => (d.CameraWindowLeft, d.CameraWindowTop) = (5, 6));
            return true;
        };
        StepsWhenIdle(
            Key(Keys.CtrlAlt(ConsoleKey.V)),
            Line("/window reset"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal([ChatScreen.WindowCloseWait], waits);
        Assert.Contains("  · " + WindowText.ResetNotice(1), output);
        Assert.Null(_settings.Current.CameraWindowLeft);
        Assert.Null(_settings.Current.CameraWindowTop);
    }

    /// <summary>With nothing open, the places are forgotten all the same and the notice says none was open.</summary>
    [Fact]
    public async Task WindowReset_WithNoneOpen_SaysSo_AndForgetsThePlaces()
    {
        _console.Profile.Width = 200;
        SetEveryWindowPlace(40);
        _closeWindows = () => 0;
        _browserWindow = new FakeBrowserWindow();   // no visit held: None
        PushLine("/window reset");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · " + WindowText.ResetNotice(0), output);
        Assert.StartsWith(NoticeGlyphs.Window + "No window was open;", WindowText.ResetNotice(0), StringComparison.Ordinal);
        Assert.All(WindowPlaceProperties(), place => Assert.Null(place.GetValue(_settings.Current)));
    }

    /// <summary>A Browser window holding a bot check stays open and keeps its place, said so; every other place goes.</summary>
    [Fact]
    public async Task WindowReset_LeavesABotCheck_ItsPlaceKept()
    {
        _console.Profile.Width = 200;
        SetEveryWindowPlace(40);
        var browser = new FakeBrowserWindow { CloseAsUserAnswer = BrowserCloseOutcome.BotCheck };
        _browserWindow = browser;
        PushLine("/window reset");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · " + WindowText.ResetNotice(0), output);
        Assert.Contains(BotCheckText.KeptForBotCheck, output);
        Assert.Equal(40, _settings.Current.BrowserWindowLeft);
        Assert.Equal(40, _settings.Current.BrowserWindowTop);
        Assert.All(WindowPlaceProperties().Where(p => !p.Name.StartsWith("BrowserWindow", StringComparison.Ordinal)),
            place => Assert.Null(place.GetValue(_settings.Current)));
    }

    /// <summary>
    /// Bare <c>/window</c> and <c>/window size</c> show today's size line and close nothing; another word is the usage error. <c>/windowsize</c> stays
    /// unknown (until later on 2026-09-19).
    /// </summary>
    [Fact]
    public async Task Window_PrintsTheConsoleProfileDimensions()
    {
        _console.Profile.Height = 30;
        _closeWindows = () => throw new InvalidOperationException("size closes nothing");
        PushLine("/window");
        PushLine("/window SIZE");
        PushLine("/window 80");
        PushLine("/windowsize");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(2, output.Split("  · " + ChatScreen.WindowNotice(240, 30)).Length - 1);
        Assert.Contains("  ✗ " + WindowText.UsageError("80"), output);
        Assert.Contains(ChatScreen.UnknownCommandError("/windowsize"), output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>Under a reply, reset waits for it (a tool may be using the Browser window); size, bare and a bad word answer at once.</summary>
    [Theory]
    [InlineData("", MidTurnClass.Quick)]
    [InlineData("size", MidTurnClass.Quick)]
    [InlineData("reset", MidTurnClass.Deferred)]
    [InlineData(" RESET ", MidTurnClass.Deferred)]
    [InlineData("80", MidTurnClass.Quick)]
    public void MidTurnPolicy_ClassesEachWindowForm(string args, MidTurnClass expected) =>
        Assert.Equal(expected, ChatScreen.MidTurnPolicy(SlashCommand.Window, args));

    /// <summary>The completion offers the two words with their notes, one word only.</summary>
    [Fact]
    public void WindowChoices_OfferSizeAndReset()
    {
        Assert.Equal(["size", "reset"], ChatScreen.WindowChoices("").Select(i => i.Text));
        Assert.Equal(["reset"], ChatScreen.WindowChoices("r").Select(i => i.Text));
        Assert.Equal(WindowText.ResetNote, ChatScreen.WindowChoices("r").Single().Note);
        Assert.Empty(ChatScreen.WindowChoices("reset "));
    }
}

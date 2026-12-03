using NeonSidekick.App;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>--session &lt;id&gt;|last</c> at the full screen (2026-11-30, Item #5: restored as a typed <c>/sessions &lt;id&gt;</c>, its › row drawn) and
/// the <c>To carry on:</c> lines the app prints after the screen closes (Item #6, <see cref="ChatScreen.ExitLines"/>).
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>The <c>--session</c> the next run starts with; null (the default) = none.</summary>
    private SessionAtStart? _startSession;

    /// <summary>The profile a bare launch loads, for the carry-on command's <c>--profile</c>.</summary>
    private string _bareProfile = NeonSidekick.Settings.Profiles.DefaultName;

    [Fact]
    public async Task StartSession_ById_RestoresItAsTypedSessions_TheRowDrawn_AndTheNextRequestCarriesIt()
    {
        _settings.Update(d => d.TtsOutput = false);
        long id = SeedSession();
        _startSession = new SessionAtStart(id, Last: false);
        _chat.EnqueueText("Carried on.");
        LinesWhenIdle("and then?", "/exit");

        string output = await RunAsync();

        int row = output.IndexOf("› /sessions " + id, StringComparison.Ordinal);
        Assert.True(row >= 0, "the › row");
        Assert.True(output.IndexOf("Pass the folder to the detector.", StringComparison.Ordinal) > row);
        Assert.Contains(_chat.Requests[0], m => m.Text == "Pass the folder to the detector.");
    }

    [Fact]
    public async Task StartSession_Last_RestoresTheNewest()
    {
        _settings.Update(d => d.TtsOutput = false);
        SeedSession(reply: "The older reply.");
        _time.Advance(TimeSpan.FromMinutes(5));
        long newer = SeedSession(reply: "The newer reply.");
        _startSession = new SessionAtStart(null, Last: true);
        LinesWhenIdle("/exit");

        string output = await RunAsync();

        Assert.Contains("› /sessions " + newer, output);
        Assert.Contains("The newer reply.", output);
        Assert.DoesNotContain("The older reply.", output);
    }

    [Fact]
    public async Task StartSession_AnUnknownId_AnswersAsTypedSessions_AndTheScreenCarriesOn()
    {
        _settings.Update(d => d.TtsOutput = false);
        _startSession = new SessionAtStart(4242, Last: false);
        _chat.EnqueueText("Fresh.");
        LinesWhenIdle("hi", "/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.SessionMissingError(4242), output);
        Assert.Contains("Fresh.", output);
    }

    [Fact]
    public async Task StartSession_LastWithNoneStored_SaysSo()
    {
        _settings.Update(d => d.TtsOutput = false);
        _startSession = new SessionAtStart(null, Last: true);
        LinesWhenIdle("/exit");

        string output = await RunAsync();

        Assert.Contains(HeadlessText.NoSessions, output);
        Assert.DoesNotContain("› /sessions", output);
    }

    [Fact]
    public async Task ExitLines_AfterAReply_NameTheSession_AndTheConsoleHoldsNeither()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hello.");
        LinesWhenIdle("hi", "/exit");

        string output = await RunAsync();

        using var store = OpenSessions();
        long id = store.List(1).Single().Id;
        string command = SessionText.CarryOnCommand(SessionText.CarryOnExe(null, null), null, id);
        Assert.Equal([SessionText.CarryOnLabel, command], _running!.ExitLines);
        Assert.DoesNotContain(SessionText.CarryOnLabel, output);
    }

    [Theory]
    [InlineData("architect", true)]
    [InlineData("NEON", false)]   // the bare launch's profile in another case
    public async Task ExitLines_NameTheProfile_OnlyWhenItIsntTheBareLaunchs(string bare, bool named)
    {
        _settings.Update(d => d.TtsOutput = false);
        _bareProfile = bare;
        _chat.EnqueueText("Hello.");
        LinesWhenIdle("hi", "/exit");

        await RunAsync();

        Assert.Equal(named, _running!.ExitLines[^1].Contains(" --profile " + _settings.ProfileName + " ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExitLines_AreEmpty_WithNoReply()
    {
        _settings.Update(d => d.TtsOutput = false);
        LinesWhenIdle("/exit");
        await RunAsync();
        Assert.Empty(_running!.ExitLines);
    }

    [Fact]
    public async Task ExitLines_AreEmpty_WithSessionLoggingOff()
    {
        _settings.Update(d => { d.TtsOutput = false; d.SessionLogging = false; });
        _chat.EnqueueText("Hello.");
        LinesWhenIdle("hi", "/exit");

        await RunAsync();

        Assert.Empty(_running!.ExitLines);
    }

    /// <summary>Session logging turned off after the row was made: no carry-on (2026-12-03, the review's #107), as the row it would name stops changing.</summary>
    [Fact]
    public async Task ExitLines_LoggingTurnedOffMidSession_OfferNone()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hello.");
        StepsWhenIdle(Line("hi"), input => { _settings.Update(d => d.SessionLogging = false); Line("/exit")(input); });

        await RunAsync();

        Assert.Empty(_running!.ExitLines);
    }
}

using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>Sessions › Tab title</c> on the screen (2026-12-07, the user's ask): the terminal tab follows the session's name as the setting says.</summary>
public partial class ChatScreenTests
{
    /// <summary>The default, <c>profile</c>: a restore and a rename leave the tab as launch set it.</summary>
    [Fact]
    public async Task TabTitle_Profile_TheDefault_NamesTheProfileAlone()
    {
        _settings.Update(d => { d.TtsOutput = false; d.SessionShowName = "all"; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        long id = SeedSession();
        StepsWhenIdle(
            Line("/sessions " + id),
            input => _ = Task.Run(async () =>
            {
                PushLine(input, "/rename HELLO");
                await WaitUntilAsync(() => Output.Contains(SessionsMenu.RenamedNotice("HELLO"), StringComparison.Ordinal));   // the rename landed (review #59)
                await TicksAsync(() => false, rounds: 20);
                PushLine(input, "/exit");
            }));

        await RunAsync();

        Assert.Contains(SessionsMenu.RenamedNotice("HELLO"), Output, StringComparison.Ordinal);
        Assert.Equal(["neon"], _titles);
    }

    /// <summary>
    /// With the pane the launch's title waits for the pane's tick (2026-12-08, review fix #8): set under the pane's lock, it never lands between two
    /// writes of a frame.
    /// </summary>
    [Fact]
    public async Task TabTitle_WithThePane_TheLaunchsTitle_ComesOnTheTick()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        int beforeTick = -1;
        StepsWhenIdle(input => _ = Task.Run(async () =>
        {
            lock (_titles)
            {
                beforeTick = _titles.Count;
            }

            await TicksAsync(() => LastTitle() == "neon");
            PushLine(input, "/exit");
        }));

        await RunAsync();

        Assert.Equal(0, beforeTick);
        Assert.Equal(["neon"], _titles);
    }

    /// <summary><c>profile-session</c> with the pane: the tick sets the tab when the name lands, moves or goes.</summary>
    [Fact]
    public async Task TabTitle_ProfileSession_FollowsARestoreARenameAndNew_OnTheTick()
    {
        _settings.Update(d => { d.TtsOutput = false; d.SessionShowName = "all"; d.SessionTabTitle = "profile-session"; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        long id = SeedSession();
        StepsWhenIdle(
            input => _ = Task.Run(async () =>
            {
                await TicksAsync(() => LastTitle() == "neon");   // the launch's title, on the tick (review fix #8)
                PushLine(input, "/sessions " + id);
                await TicksAsync(() => LastTitle().StartsWith("neon · How do I wire", StringComparison.Ordinal));
                PushLine(input, "/rename HELLO");
                await TicksAsync(() => LastTitle() == "neon · HELLO");
                PushLine(input, "/new");
                await TicksAsync(() => LastTitle() == "neon");
                PushLine(input, "/exit");
            }));

        await RunAsync();

        Assert.Equal(4, _titles.Count);
        Assert.Equal("neon", _titles[0]);
        Assert.StartsWith("neon · How do I wire", _titles[1], StringComparison.Ordinal);
        Assert.Equal(["neon · HELLO", "neon"], _titles[2..]);
    }

    /// <summary>Without the pane its tick never runs: the writers of the name set the tab themselves.</summary>
    [Fact]
    public async Task TabTitle_Session_WithoutThePane_FollowsARestoreARenameAndNew()
    {
        _settings.Update(d => { d.TtsOutput = false; d.SessionShowName = "all"; d.SessionTabTitle = "session"; });
        long id = SeedSession();
        LinesWhenIdle("/sessions " + id, "/rename HELLO", "/new", "/exit");

        await RunAsync();

        Assert.Equal(4, _titles.Count);
        Assert.Equal("neon", _titles[0]);
        Assert.StartsWith("How do I wire", _titles[1], StringComparison.Ordinal);
        Assert.Equal(["HELLO", "neon"], _titles[2..]);
    }

    /// <summary>A hand-edited value warns once, however many ticks read it, and the tab names the profile.</summary>
    [Fact]
    public async Task TabTitle_AHandEditedValue_WarnsOnce_AcrossTicks()
    {
        _settings.Update(d => { d.TtsOutput = false; d.SessionTabTitle = "bogus"; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        var warnings = new List<DiagnosticEvent>();
        Action<DiagnosticEvent> capture = e => { if (e.Message.StartsWith("SessionTabTitle=", StringComparison.Ordinal)) { lock (warnings) { warnings.Add(e); } } };
        DiagnosticLog.Emitted += capture;
        try
        {
            StepsWhenIdle(input => _ = Task.Run(async () =>
            {
                await TicksAsync(() => false, rounds: 20);
                PushLine(input, "/exit");
            }));

            await RunAsync();
        }
        finally
        {
            DiagnosticLog.Emitted -= capture;
        }

        Assert.Single(warnings);
        Assert.Equal(["neon"], _titles);
    }

    private string LastTitle()
    {
        lock (_titles)
        {
            return _titles.Count > 0 ? _titles[^1] : "";
        }
    }

    /// <summary>Steps the manual clock a pane tick at a time until <paramref name="done"/> or <paramref name="rounds"/> ticks (the tests' clock never moves alone).</summary>
    private async Task TicksAsync(Func<bool> done, int rounds = 400)
    {
        for (int i = 0; i < rounds && !done(); i++)
        {
            _time.Advance(ScreenPane.Tick);
            await Task.Delay(5, CancellationToken.None);
        }
    }
}

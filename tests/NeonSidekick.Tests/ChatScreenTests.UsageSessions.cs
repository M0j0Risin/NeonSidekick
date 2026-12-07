using NeonSidekick.App;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage</c> › Sessions (2026-12-04, the user's ask: the <c>/sessions</c> picker folded into <c>/usage</c>, after Context, before Bench):
/// the list with its filter and box, Enter's row page, Del's purge after a yes, the Session database section after the list, and
/// <c>/usage sessions …</c> as <c>/sessions …</c>.
/// </summary>
public partial class ChatScreenTests
{
    private void SessionsPane()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 60;
        _geometry = new ScreenGeometry(() => null);
    }

    /// <summary>
    /// The Sessions tab is the list alone since 2026-12-06 (the user's ask); <c>/usage database</c> opens the Database tab, the Session database
    /// section then Models, with no Biggest rows; Bench has neither.
    /// </summary>
    [Fact]
    public async Task UsageSessions_IsTheListAlone_AndUsageDatabase_DrawsTheSectionThenModels()
    {
        SessionsPane();
        long id = SeedSession();
        StepsWhenIdle(Line("/usage sessions"), Key(Keys.Escape), Line("/usage database"), Key(Keys.Escape), Line("/usage bench"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        int tab = output.IndexOf(Titled(UsageSessionsPaneTitle), StringComparison.Ordinal);
        Assert.True(tab >= 0, output);
        int database = output.IndexOf("/usage database", tab, StringComparison.Ordinal);
        int bench = output.IndexOf("/usage bench", database, StringComparison.Ordinal);
        Assert.Contains("#" + id + "  ", output[tab..database], StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.SessionsDatabaseHeading, output[tab..database], StringComparison.Ordinal);
        int section = output.IndexOf(SectionRule.Lead + " " + UsageText.SessionsDatabaseHeading, database, StringComparison.Ordinal);
        int models = output.IndexOf(SectionRule.Lead + " " + UsageText.ModelsHeading, database, StringComparison.Ordinal);
        Assert.True(section > database && models > section && models < bench, output[database..bench]);
        Assert.Contains(UsageText.DbFileLabel + "  ", output[section..models], StringComparison.Ordinal);
        Assert.DoesNotContain("Biggest", output[database..bench], StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.SessionsDatabaseHeading, output[bench..], StringComparison.Ordinal);
        Assert.DoesNotContain(SectionRule.Lead + " " + UsageText.ModelsHeading, output[bench..], StringComparison.Ordinal);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>Typing filters (the user's pick): the caption counts what is left, the section hides, the first Esc clears, the next closes.</summary>
    [Fact]
    public async Task UsageSessions_TypingFilters_TheCaptionCounts_TheFirstEscClears()
    {
        SessionsPane();
        SeedSession("Wire the Vosk model");
        SeedSession("Bake some bread");
        StepsWhenIdle(Line("/sessions"), Key(Keys.Char('v')), Key(Keys.Char('o')), Key(Keys.Escape), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        int caption = output.IndexOf(MenuFilter.Caption("vo", 1, 2), StringComparison.Ordinal);
        Assert.True(caption >= 0, output);
        Assert.Contains(InfoPane.FilterHint(UsageText.SessionsStopKeys, "vo", cursor: true), output, StringComparison.Ordinal);
        Assert.Contains(InfoPane.FilterHint(UsageText.SessionsStopKeys, "", cursor: true), output, StringComparison.Ordinal);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>Del asks to purge the cursor's session: No keeps it, Yes purges it and the tab opens again with the notice.</summary>
    [Fact]
    public async Task UsageSessions_DelAsks_NoKeeps_YesPurges()
    {
        SessionsPane();
        long id = SeedSession();
        StepsWhenIdle(Line("/usage sessions"), Key(Keys.Delete), Key(Keys.Enter),   // No
            Key(Keys.Delete), Key(Keys.Down), Key(Keys.Enter),                         // Yes
            Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ChatScreen.KeptNotice, output, StringComparison.Ordinal);
        Assert.Contains(SessionsMenu.PurgedNotice(id), output, StringComparison.Ordinal);
        using var store = OpenSessions();
        Assert.Null(store.Load(id));
    }

    /// <summary>With a filter typed Backspace only erases: held past the filter's end it never purges.</summary>
    [Fact]
    public async Task UsageSessions_BackspaceOnAFilter_ErasesIt_AndNeverPurges()
    {
        SessionsPane();
        long id = SeedSession();
        StepsWhenIdle(Line("/sessions"), Key(Keys.Char('h')), Key(Keys.Backspace), Key(Keys.Backspace), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain("Purge session #" + id, output, StringComparison.Ordinal);
        using var store = OpenSessions();
        Assert.NotNull(store.Load(id));
    }

    /// <summary>Enter opens the row page; restore ends the visit and runs <c>/sessions &lt;id&gt;</c> as typed.</summary>
    [Fact]
    public async Task UsageSessions_EnterOpensTheRowPage_AndRestoreRestores()
    {
        SessionsPane();
        long id = SeedSession();
        StepsWhenIdle(Line("/usage sessions"), Key(Keys.Enter), Key(Keys.Enter), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(SessionsMenu.RowWords[0] + "  ", output, StringComparison.Ordinal);
        Assert.Contains("Pass the folder to the detector.", output, StringComparison.Ordinal);
        Assert.Contains("#" + id, output, StringComparison.Ordinal);
        Assert.Empty(_chat.Requests);
    }

    /// <summary><c>/usage sessions 12</c> is <c>/sessions 12</c> (the parser's fold): it restores.</summary>
    [Fact]
    public async Task UsageSessions_WithAnId_Restores()
    {
        _settings.Update(d => d.TtsOutput = false);
        long id = SeedSession();
        StepsWhenIdle(Line("/usage sessions " + id), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("Pass the folder to the detector.", output, StringComparison.Ordinal);
    }

    /// <summary>Alt+H presses 📁 here: lit, the list held to the working folder's sessions (none here: the session was saved with no folder).</summary>
    [Fact]
    public async Task UsageSessions_AltH_KeepsToThisFolder()
    {
        SessionsPane();
        SeedSession();
        StepsWhenIdle(Line("/usage sessions"), Key(new ConsoleKeyInfo('h', ConsoleKey.H, false, true, false)), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(SessionText.NoneHere, output, StringComparison.Ordinal);
    }

    /// <summary>With no pane the Sessions tab prints its list alone (2026-12-06); <c>/usage database</c> the section, a blank line, then Models.</summary>
    [Fact]
    public async Task UsageSessions_WithoutThePane_PrintsTheListAlone_AndUsageDatabase_TheSectionThenModels()
    {
        _settings.Update(d => d.TtsOutput = false);
        long id = SeedSession();
        StepsWhenIdle(Line("/usage sessions"), Line("/usage database"), Line("/exit"));

        string output = await RunAsync();

        int row = output.IndexOf("#" + id + " · ", StringComparison.Ordinal);
        Assert.True(row >= 0, output);
        int database = output.IndexOf("/usage database", row, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.SessionsDatabaseHeading, output[row..database], StringComparison.Ordinal);
        int section = output.IndexOf(UsageText.SessionsDatabaseHeading, database, StringComparison.Ordinal);
        Assert.True(section > database);
        Assert.True(output.IndexOf(SectionRule.Lead + " " + UsageText.ModelsHeading, section, StringComparison.Ordinal) > section);
    }
}

using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>Sessions › Tab title</c> (2026-12-07, the user's ask): the setting's words and the terminal tab's title it gives.</summary>
public class SessionTabTitleTests
{
    [Theory]
    [InlineData("profile", TabTitleMode.Profile, true)]
    [InlineData(" Profile-Session ", TabTitleMode.ProfileSession, true)]
    [InlineData("session", TabTitleMode.Session, true)]
    [InlineData("tab", TabTitleMode.Profile, false)]
    [InlineData("", TabTitleMode.Profile, false)]
    [InlineData(null, TabTitleMode.Profile, false)]
    public void TryParse_AcceptsTheThreeWords(string? text, TabTitleMode expected, bool ok)
    {
        Assert.Equal(ok, SessionTabTitle.TryParse(text, out var mode));
        Assert.Equal(expected, mode);
    }

    [Fact]
    public void Names_Default_Name_AndDescribe_ArePinned()
    {
        Assert.Equal(new[] { "profile", "profile-session", "session" }, SessionTabTitle.Names);
        Assert.Equal("profile", SessionTabTitle.Default);   // the user's call: the tab as it was
        Assert.Equal(SessionTabTitle.Default, new AppSettingsData().SessionTabTitle);
        Assert.All(Enum.GetValues<TabTitleMode>(), m => Assert.True(SessionTabTitle.TryParse(SessionTabTitle.Name(m), out var back) && back == m));
        Assert.Equal("the tab names the profile alone: 🤖 neon", SessionTabTitle.Describe("profile"));
        Assert.Equal("the profile, then the session's name: 🤖 neon · HELLO", SessionTabTitle.Describe("profile-session"));
        Assert.Equal("the session's name, the profile until it has one: 🤖 HELLO", SessionTabTitle.Describe("session"));
        Assert.Equal("", SessionTabTitle.Describe("other"));
        Assert.Equal("Tab title", SettingsMenu.FieldName(SettingsField.SessionTabTitle));   // "Session tab title" until 2026-12-12
        Assert.Equal("profile-session", SettingsMenu.FieldValue(SettingsField.SessionTabTitle, new AppSettingsData { SessionTabTitle = "profile-session" }, ""));
        Assert.False(SettingsMenu.IsToggle(SettingsField.SessionTabTitle));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.SessionTabTitle));
    }

    /// <summary>The picker's notes start in one column, two cells after the longest word (<c>profile-session</c>).</summary>
    [Fact]
    public void TheLabels_StartTheirNotesInOneColumn()
    {
        int longest = SessionTabTitle.Names.Max(n => n.Length);
        Assert.All(SessionTabTitle.Names, n =>
        {
            string label = SettingsMenu.SessionTabTitleLabel(n);
            Assert.StartsWith(n + new string(' ', longest + 2 - n.Length) + "[", label, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Resolve_WarnsOnAHandEditedValue_AndUsesTheDefault()
    {
        var warnings = new List<DiagnosticEvent>();
        Action<DiagnosticEvent> capture = e => { if (e.Category == "Sessions") { warnings.Add(e); } };
        DiagnosticLog.Emitted += capture;
        try
        {
            Assert.Equal(TabTitleMode.Session, SessionTabTitle.Resolve(new AppSettingsData { SessionTabTitle = "session" }));
            Assert.Empty(warnings);
            Assert.Equal(TabTitleMode.Profile, SessionTabTitle.Resolve(new AppSettingsData { SessionTabTitle = "tab" }));
        }
        finally
        {
            DiagnosticLog.Emitted -= capture;
        }

        var warning = Assert.Single(warnings);
        Assert.Equal(DiagnosticLevel.Warning, warning.Level);
        Assert.Equal("SessionTabTitle='tab' is not one of profile, profile-session, session. Using profile.", warning.Message);
    }

    [Fact]
    public void WindowTitle_EachMode_WithAndWithoutAName()
    {
        const string robot = "🤖";
        Assert.Equal("🤖 neon", ChatScreen.WindowTitle("neon", robot, "HELLO", TabTitleMode.Profile));
        Assert.Equal("🤖 neon · HELLO", ChatScreen.WindowTitle("neon", robot, "HELLO", TabTitleMode.ProfileSession));
        Assert.Equal("🤖 HELLO", ChatScreen.WindowTitle("neon", robot, "HELLO", TabTitleMode.Session));
        Assert.Equal("neon · HELLO", ChatScreen.WindowTitle("neon", null, "HELLO", TabTitleMode.ProfileSession));
        Assert.Equal("HELLO", ChatScreen.WindowTitle("neon", null, "HELLO", TabTitleMode.Session));

        // No name: the profile alone, whatever the mode.
        foreach (var mode in Enum.GetValues<TabTitleMode>())
        {
            Assert.Equal("🤖 neon", ChatScreen.WindowTitle("neon", robot, "", mode));
            Assert.Equal("🤖 neon", ChatScreen.WindowTitle("neon", robot, null, mode));
            Assert.Equal("🤖 neon", ChatScreen.WindowTitle("neon", robot, "   ", mode));
        }
    }

    /// <summary>
    /// A name with control characters (2026-12-08, review fix #11): ESC and BEL would end the terminal's title escape early, so the name is one line of
    /// printable text, its breaks and tabs spaces.
    /// </summary>
    [Fact]
    public void WindowTitle_FlattensTheName()
    {
        Assert.Equal("neon · a b c[2Jd", ChatScreen.WindowTitle("neon", null, "a\r\nb\tc\u001b[2J\u0007d", TabTitleMode.ProfileSession));
        Assert.Equal("neon", ChatScreen.WindowTitle("neon", null, "\u001b\u0007\n", TabTitleMode.Session));   // nothing printable: the profile
    }

    /// <summary>
    /// The title the app found is put back at its end (2026-12-08, review fix #85): Windows reads it back at the first set; a Mac pushes the
    /// terminal's title stack then and pops it; once, and nothing when no title was set.
    /// </summary>
    [Fact]
    public void TitleKeeper_PutsBackTheTitleItFound()
    {
        var set = new List<string>();
        int reads = 0;
        var windows = new TitleKeeper(set.Add, read: () => { reads++; return "pwsh"; });
        windows.Restore();
        Assert.Empty(set);   // nothing set, nothing put back
        Assert.True(windows.TrySet("neon"));
        Assert.True(windows.TrySet("neon · HELLO"));
        Assert.Equal(1, reads);   // kept at the first set alone
        Assert.Equal("neon · HELLO", windows.Last);
        windows.Restore();
        windows.Restore();
        Assert.Equal(["neon", "neon · HELLO", "pwsh"], set);

        var mac = new List<string>();
        var escapes = new List<string>();
        var keeper = new TitleKeeper(mac.Add, escape: escapes.Add);
        Assert.True(keeper.TrySet("neon"));
        keeper.Restore();
        Assert.Equal([ConsoleTitle.PushTitle, ConsoleTitle.PopTitle], escapes);
        Assert.Equal("\u001b[22;0t", ConsoleTitle.PushTitle);
        Assert.Equal("\u001b[23;0t", ConsoleTitle.PopTitle);
        Assert.Equal(["neon"], mac);

        var failing = new TitleKeeper(_ => throw new IOException("no console"), read: () => throw new IOException("no console"));
        Assert.False(failing.TrySet("neon"));
        failing.Restore();   // never throws
    }

    /// <summary>A long name is cut first, so the profile always shows in <c>profile-session</c>; every title within the cap.</summary>
    [Fact]
    public void WindowTitle_CutsTheNameFirst()
    {
        string name = new('x', 80);
        string both = ChatScreen.WindowTitle("neon", "🤖", name, TabTitleMode.ProfileSession);
        Assert.StartsWith("🤖 neon · xxx", both, StringComparison.Ordinal);
        Assert.EndsWith("…", both, StringComparison.Ordinal);
        Assert.Equal(ChatScreen.SessionWindowTitleCells, TextCells.Width(both));

        string alone = ChatScreen.WindowTitle("neon", "🤖", name, TabTitleMode.Session);
        Assert.StartsWith("🤖 xxx", alone, StringComparison.Ordinal);
        Assert.Equal(ChatScreen.SessionWindowTitleCells, TextCells.Width(alone));

        // A profile name at its own cap still leaves room for the name.
        string longProfile = ChatScreen.WindowTitle("averyveryverylongprofilename1234", "🤖", "HELLO", TabTitleMode.ProfileSession);
        Assert.Equal("🤖 averyveryverylongprof… · HELLO", longProfile);
    }
}

using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;

namespace NeonSidekick.Sessions;

/// <summary>What the terminal tab's title names (<c>Sessions › Tab title</c>, 2026-12-07, the user's ask: Claude Code's tab names the conversation).</summary>
public enum TabTitleMode
{
    /// <summary>The profile alone (<c>🤖 neon</c>), the title before the setting.</summary>
    Profile,

    /// <summary>The profile, then the session's name (<c>🤖 neon · HELLO</c>); the profile alone while there is no name.</summary>
    ProfileSession,

    /// <summary>The session's name (<c>🤖 HELLO</c>); the profile until it has one.</summary>
    Session,
}

/// <summary>
/// The tab-title setting (2026-12-07, the user's name for it, the Sessions tab's rows all starting "Session"): the three words
/// (<c>profile</c>, <c>profile-session</c>, <c>session</c>) and their mapping to <see cref="TabTitleMode"/>, the
/// <see cref="SessionShowName"/> shape. <see cref="Resolve"/> is the one place the saved string becomes the enum: a hand-edited value
/// that is none of them falls back to <see cref="Default"/> with a warning. The session's name is whatever the upper rule shows, so
/// <c>Sessions › Show name</c> and a private conversation hold here too.
/// </summary>
public static class SessionTabTitle
{
    /// <summary>The profile alone (2026-12-07, the user's call: the tab as it was). Pinned by <c>AppSettingsTests</c>; a saved value stays the profile's.</summary>
    public const string Default = "profile";

    /// <summary>The choices in menu order.</summary>
    public static readonly string[] Names = { "profile", "profile-session", "session" };

    private const string Category = "Sessions";

    /// <summary>Trims and ignores case; false for anything that is not one of <see cref="Names"/>.</summary>
    public static bool TryParse(string? text, out TabTitleMode mode)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "profile": mode = TabTitleMode.Profile; return true;
            case "profile-session": mode = TabTitleMode.ProfileSession; return true;
            case "session": mode = TabTitleMode.Session; return true;
            default: mode = TabTitleMode.Profile; return false;
        }
    }

    /// <summary>The saved word for <paramref name="mode"/>.</summary>
    public static string Name(TabTitleMode mode) => mode switch
    {
        TabTitleMode.ProfileSession => "profile-session",
        TabTitleMode.Session => "session",
        _ => "profile",
    };

    /// <summary>The menu hint next to a choice. Pinned.</summary>
    public static string Describe(string name) => name switch
    {
        "profile" => "the tab names the profile alone: 🤖 neon",
        "profile-session" => "the profile, then the session's name: 🤖 neon · HELLO",
        "session" => "the session's name, the profile until it has one: 🤖 HELLO",
        _ => "",
    };

    /// <summary>The choice in force for <paramref name="effective"/>; an unknown saved value warns and uses <see cref="Default"/>.</summary>
    public static TabTitleMode Resolve(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (TryParse(effective.SessionTabTitle, out var mode))
        {
            return mode;
        }

        DiagnosticLog.Warn(Category,
            $"{nameof(AppSettingsData.SessionTabTitle)}='{effective.SessionTabTitle}' is not one of {string.Join(", ", Names)}. Using {Default}.");
        TryParse(Default, out mode);
        return mode;
    }
}

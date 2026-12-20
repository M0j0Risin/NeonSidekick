using NeonSidekick.Files;

namespace NeonSidekick.App;

/// <summary>
/// <c>/window</c>'s words (2026-12-20, the user's ask): <c>size</c>, the terminal window's size as bare <c>/window</c> has shown since 2026-09-19, and
/// <c>reset</c>, which closes the app's own windows and forgets where they were. The size line itself stays <see cref="ChatScreen.WindowNotice"/>. Pinned.
/// </summary>
public static class WindowText
{
    public const string SizeWord = "size";
    public const string ResetWord = "reset";

    /// <summary>Completion's note for <see cref="SizeWord"/>. Pinned.</summary>
    public const string SizeNote = "the terminal window's size";

    /// <summary>Completion's note for <see cref="ResetWord"/>. Pinned.</summary>
    public const string ResetNote = "close the app's windows and forget where they were";

    /// <summary><c>/window</c> given a word it doesn't take. Pinned.</summary>
    public static string UsageError(string args) => $"/window takes nothing, {SizeWord} or {ResetWord}, not '{args}'.";

    /// <summary>
    /// <c>/window reset</c>'s notice: how many of the app's windows it closed (none: that none was open); either way every place is forgotten. Pinned.
    /// </summary>
    public static string ResetNotice(int closed) => closed == 0
        ? NoticeGlyphs.Window + "No window was open; each opens where the system puts it next time."
        : NoticeGlyphs.Window + "Closed " + FileText.Count(closed, "window", "windows") + "; each opens where the system puts it next time.";
}

using System.Globalization;

namespace NeonSidekick.App;

/// <summary>
/// <c>/tangent [&lt;name&gt;]</c>'s words (2026-12-20, the user's ask and picks: the conversation so far kept as its own session, carried on in a copy; "fork"
/// means something else in code, so neither it nor "branch" shows). Pinned.
/// </summary>
public static class TangentText
{
    public const string Word = "/tangent";

    /// <summary>The ending a copy's name takes when none is typed: <c>Trip plan (tangent)</c>, then <c>(tangent 2)</c> and on. Pinned.</summary>
    public static string Ending(int n) => n <= 1 ? " (tangent)" : string.Create(CultureInfo.InvariantCulture, $" (tangent {n})");

    /// <summary>The notice that marks the point the conversation went on in the copy. Pinned.</summary>
    public static string StartedNotice(long copy, string title, long original) =>
        string.Create(CultureInfo.InvariantCulture, $"(on a tangent: you're now in #{copy}, \"{title}\"; the original is /sessions {original})");

    /// <summary>No stored session yet: nothing to keep. Pinned.</summary>
    public const string NothingYetError = "/tangent needs a conversation with a reply in it: there's nothing stored to keep yet.";

    /// <summary>A private conversation has no stored original to keep. Pinned.</summary>
    public const string PrivateError = "/tangent doesn't work in a private conversation: it keeps no stored session to go back to.";

    /// <summary><i>Session logging</i> off: no stored original to keep. Pinned.</summary>
    public const string LoggingOffError = "/tangent needs Session logging on (/settings › Client › Sessions): the original is kept as a stored session.";

    /// <summary>A Ralph loop, a code audit or a gap review under way holds the session. Pinned.</summary>
    public const string BusyError = "/tangent waits until the Ralph loop, code audit or gap review running here ends.";

    /// <summary>The copy couldn't be written: nothing changed. Pinned.</summary>
    public const string FailedError = "The copy couldn't be saved, so the conversation goes on where it was. See /log.";

    /// <summary>The plan file couldn't be copied for the copy (2026-12-20): it saves a new one; the original keeps its file. Pinned.</summary>
    public const string PlanNotCopiedWarning =
        "The plan file couldn't be copied, so this copy saves its plan to a new file next time; the original keeps its file. See /log.";

    /// <summary>Headless: the screen's alone. Pinned.</summary>
    public const string NotHeadlessError = "/tangent is the interactive screen's; headless keeps one conversation.";
}

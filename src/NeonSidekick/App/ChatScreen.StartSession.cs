using System.Globalization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// The session <c>--session &lt;id&gt;|last</c> names at the full screen (2026-11-30, the user's ask: the switch resumes a session when the
/// screen starts, exactly as a typed <c>/sessions &lt;id&gt;</c> does, the folder question included). <see cref="Id"/> null with
/// <see cref="Last"/>: the row updated most recently, resolved when the restore is due.
/// </summary>
internal sealed record SessionAtStart(long? Id, bool Last);

/// <summary>
/// The screen's start-and-exit lines for carrying a session across launches (2026-11-30): <c>--session</c>'s restore at the start
/// (<see cref="StartSession"/>) and the <c>To carry on:</c> lines after the screen closes (<see cref="ExitLines"/>).
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary><c>--session</c> at the full screen (2026-11-30), set by <see cref="SidekickApp"/>; spent once, at the start.</summary>
    public SessionAtStart? StartSession { get; set; }

    /// <summary>
    /// The profile a bare launch loads (<c>NEONSIDEKICK_PROFILE</c>, else <see cref="Profiles.DefaultName"/>), set by <see cref="SidekickApp"/>:
    /// <see cref="ExitLines"/>' command names <c>--profile</c> only when the profile in use differs from it.
    /// </summary>
    public string BareLaunchProfile { get; set; } = Profiles.DefaultName;

    /// <summary>
    /// What the app prints after the screen closes (2026-11-30, the user's ask and pick): <c>To carry on:</c> and the command that carries the
    /// saved conversation on, or empty. Built at the exit; <c>Program</c> prints them last, after the update's line.
    /// </summary>
    public IReadOnlyList<string> ExitLines { get; private set; } = [];

    /// <summary>The launch profile's name, taken before the start's offers and connects, which may switch it.</summary>
    private string? _startSessionProfile;

    /// <summary>Notes the launch profile for <see cref="PendStartSession"/>, before anything at the start can switch it.</summary>
    private void NoteStartSessionProfile()
    {
        if (StartSession is not null)
        {
            _startSessionProfile = _settings.ProfileName;
        }
    }

    /// <summary>
    /// <c>--session</c>'s restore (2026-11-30), once, at the idle loop's first top: pended as a typed <c>/sessions &lt;id&gt;</c>, so it draws
    /// its › row and runs through the same road (the folder question, a private start's own rule) before anything typed. <c>last</c> is
    /// resolved here as headless resolves it; a profile switched since the launch restores nothing, since the id belongs to the launch
    /// profile's store.
    /// </summary>
    private void PendStartSession()
    {
        if (StartSession is not { } start)
        {
            return;
        }

        StartSession = null;
        if (!string.Equals(_settings.ProfileName, _startSessionProfile, StringComparison.OrdinalIgnoreCase))
        {
            _transcript.Notice(SessionText.StartSessionProfileChanged);
            return;
        }

        long id;
        if (start.Id is { } given)
        {
            id = given;
        }
        else if (!_sessions.Available)
        {
            _transcript.Error(HeadlessText.SessionsUnavailable);   // never "no sessions" over a store that won't open (the headless review's #62)
            return;
        }
        else if (_sessions.List(1) is [var newest, ..])
        {
            id = newest.Id;
        }
        else
        {
            _transcript.Notice(HeadlessText.NoSessions);
            return;
        }

        string line = SlashCommands.SessionsWord + " " + id.ToString(CultureInfo.InvariantCulture);
        Pend(new SubmittedLine(line, line, [], line));
    }

    /// <summary>
    /// The <c>To carry on:</c> lines (2026-11-30): only for a conversation with a saved row, not private (its row is deleted at the end) and
    /// not on a temporary profile. The command names the app's file (led by <c>.\</c>), <c>--profile</c> when the profile isn't the bare launch's, then
    /// <c>--session</c>. Logged too.
    /// </summary>
    private IReadOnlyList<string> CarryOnLines()
    {
        // Not while Session logging is off (2026-12-03, the review's #107): the row it names stops changing, and may be gone.
        if (_sessionId is not { } id || _private.IsPrivate || Profiles.IsTemporary(_settings.ProfileName) || !SavesSession(_effective()))
        {
            return [];
        }

        string? profile = string.Equals(_settings.ProfileName, BareLaunchProfile, StringComparison.OrdinalIgnoreCase) ? null : _settings.ProfileName;
        string command = SessionText.CarryOnCommand(SessionText.CarryOnExe(Environment.ProcessPath, Environment.CurrentDirectory), profile, id);
        DiagnosticLog.Info(AppCategory, SessionText.CarryOnLabel + " " + command);
        return [SessionText.CarryOnLabel, command];
    }
}

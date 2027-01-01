using System.Globalization;
using NeonSidekick.Files;

namespace NeonSidekick.Sessions;

/// <summary>The words of <c>/usage</c> › Database's 📗 export and 🧹 reclaim (2026-12-31).</summary>
public static class SessionFiguresText
{
    /// <summary>The workbook's extension.</summary>
    public const string Extension = ".xlsx";

    /// <summary>The workbook's own title.</summary>
    public const string Title = "Neon Sidekick saved sessions";

    // The workbook's three sheets. Pinned.
    public const string ModelsSheet = "Models";
    public const string SessionsSheet = "Sessions";
    public const string TurnsSheet = "Turns";

    /// <summary>A row a model, in the tab's order, its seven figures first.</summary>
    public static IReadOnlyList<string> ModelsColumns { get; } =
        ["Model", "Turns", "Sessions", "Calls/turn", "Errors %", "Canceled %", "Output/turn", "Output tok/s", "Turns timed", "Last used"];

    /// <summary>A row a session, newest first.</summary>
    public static IReadOnlyList<string> SessionsColumns { get; } =
    [
        "Session", "Title", "Started", "Last used", "Model", "Folder", "Turns", "Tool calls", "Errors", "Canceled", "Input tokens", "Output tokens", "Output tok/s",
    ];

    /// <summary>A row a turn, newest first.</summary>
    public static IReadOnlyList<string> TurnsColumns { get; } =
    [
        "Session", "Turn", "At", "Model", "Folder", "Tool calls", "Tools used", "Errors", "Canceled", "Input tokens", "Output tokens", "Thinking tokens",
        "Context tokens", "First token (s)", "Output time (s)", "Output tok/s",
    ];

    /// <summary>The made-up file name, <c>neon-sessions-2026-12-31-1504.xlsx</c>, the next with <c>-2</c>.</summary>
    public static string FileName(DateTimeOffset at, int n) =>
        "neon-sessions-" + at.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture) + (n > 1 ? "-" + n.ToString(CultureInfo.InvariantCulture) : "") + Extension;

    /// <summary>The question: how many sessions, what the file holds and doesn't, and the file's full path as its caption.</summary>
    public static string Question(int count, string path) =>
        (count == 1 ? "Export the saved session's figures to a spreadsheet?" : string.Create(CultureInfo.InvariantCulture, $"Export the figures of {count} saved sessions to a spreadsheet?"))
        + " It holds titles and folders, but no messages.\n" + path;

    /// <summary>The notice after the write.</summary>
    public static string Exported(int count, string shownPath) =>
        string.Create(CultureInfo.InvariantCulture, $"(wrote the figures of {count} {(count == 1 ? "session" : "sessions")} to {shownPath})");

    /// <summary>With no session saved.</summary>
    public const string NoneSaved = "(no saved sessions to export)";

    /// <summary>A name taken since the question: never written over.</summary>
    public static string Exists(string shownPath) => $"{shownPath} is already there; the export never writes over a file.";

    /// <summary>A write that failed (locked, no access).</summary>
    public static string WriteFailed(string shownPath, string reason) => $"Could not write {shownPath}: {reason}";

    /// <summary>The store couldn't be read: no file is made.</summary>
    public static string Unread(string reason) => $"Could not read the saved sessions, so nothing was exported: {reason}";

    // ── 🧹 reclaim ──────────────────────────────────────────────────────────

    /// <summary>The spinner while the file is rebuilt.</summary>
    public const string ReclaimingLabel = "🧹 reclaiming the session database's free space…";

    /// <summary>What a reclaim did, as the status line says it, and whether it is an error.</summary>
    public static (string Line, bool Failed) Reclaimed(SessionReclaim done)
    {
        ArgumentNullException.ThrowIfNull(done);
        return done.Outcome switch
        {
            TidyOutcome.Done => ($"(reclaimed {FileText.Size(Math.Max(0, done.Before - done.After))} · the session database is now {FileText.Size(done.After)})", false),
            TidyOutcome.Held => ("(space freed, but another window is reading the session database: the file shrinks once that window lets go, at the latest when both close)", false),
            TidyOutcome.Busy => ("Could not reclaim the space: another window is using the session database. Nothing changed; close it, or try again.", true),
            TidyOutcome.Full => ("Could not reclaim the space: too little free disk space. It can take up to twice the file's size while it works. Nothing was lost.", true),
            _ => ($"Could not reclaim the space: {done.Error ?? SessionStore.Unavailable}. Nothing was lost.", true),
        };
    }
}

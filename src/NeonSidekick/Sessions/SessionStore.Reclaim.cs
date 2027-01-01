using Microsoft.Data.Sqlite;

namespace NeonSidekick.Sessions;

/// <summary>How a <c>VACUUM</c> and checkpoint ended (2026-12-31; only logged until then).</summary>
public enum TidyOutcome
{
    /// <summary>The file is rebuilt and as small as it gets.</summary>
    Done,

    /// <summary>The space is freed, but another reader held back the checkpoint: the file shrinks when a later one gets through.</summary>
    Held,

    /// <summary>Another window holds the file: nothing was done.</summary>
    Busy,

    /// <summary>Too little free disk space for the rebuilt copy.</summary>
    Full,

    /// <summary>Anything else: the reason beside it.</summary>
    Failed,
}

/// <summary>What <see cref="SessionStore.Reclaim"/> did, with the database's size (the file and its WAL) before and after.</summary>
public sealed record SessionReclaim(TidyOutcome Outcome, long Before, long After, string? Error = null);

public sealed partial class SessionStore
{
    /// <summary>
    /// The free pages given back to the disk (2026-12-31, <c>/usage</c> › Database's 🧹 reclaim, the user's ask): <see cref="Tidy"/>'s <c>VACUUM</c> and
    /// checkpoint with the same bounded wait for another window. The search index is rebuilt first, as the private delete does: FTS5 keeps a deleted
    /// turn's words in its segments, which a <c>VACUUM</c> alone would carry over. No session, turn or history line goes. A success settles a private
    /// delete's owed tidy too; a held checkpoint is owed as that one's is, and finished by <see cref="Dispose"/>.
    /// </summary>
    public SessionReclaim Reclaim()
    {
        lock (_gate)
        {
            if (Open() is not { } connection)
            {
                return new SessionReclaim(TidyOutcome.Failed, 0, 0, Unavailable);
            }

            long Size() => SizeOf(_filePath) + SizeOf(_filePath + "-wal");
            long before = Size();
            var (outcome, error) = RebuildIndex(connection) ?? Tidy(connection, ReclaimUnfinishedWarning);
            return new SessionReclaim(outcome, before, Size(), error);
        }
    }

    /// <summary>The search index rebuilt with the tidy's bounded wait; null when it was, else how it failed.</summary>
    private (TidyOutcome Outcome, string? Error)? RebuildIndex(SqliteConnection connection)
    {
        try
        {
            using var rebuild = connection.CreateCommand();
            rebuild.CommandText = "INSERT INTO turns_fts(turns_fts) VALUES('rebuild')";
            rebuild.CommandTimeout = TidySeconds;
            rebuild.ExecuteNonQuery();
            return null;
        }
        catch (SqliteException ex)
        {
            Diagnostics.DiagnosticLog.Warn(Category, ReclaimUnfinishedWarning(ex.Message));
            return (OutcomeOf(ex), ex.Message);
        }
    }

    /// <summary>SQLite's code as an outcome: 5 and 6 busy or locked, 13 full.</summary>
    private static TidyOutcome OutcomeOf(SqliteException ex) => ex.SqliteErrorCode switch
    {
        5 or 6 => TidyOutcome.Busy,
        13 => TidyOutcome.Full,
        _ => TidyOutcome.Failed,
    };

    /// <summary>The log's warning when a reclaim couldn't finish. Pinned.</summary>
    public static string ReclaimUnfinishedWarning(string reason) => $"Reclaiming {FileName}'s free space didn't finish ({reason}).";
}

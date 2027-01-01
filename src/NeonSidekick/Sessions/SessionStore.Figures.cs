using Microsoft.Data.Sqlite;

namespace NeonSidekick.Sessions;

/// <summary>One saved session's figures for the export (2026-12-31): its own answered turns summed, so a <c>/tangent</c> copy counts none it carried over. Never a message.</summary>
public sealed record SessionFigure(long Id, string Title, DateTimeOffset Started, DateTimeOffset LastUsed, string Model, string? Folder, int Turns, long ToolCalls,
    long Errors, int Cancelled, long Input, long Output, long TimedOutput, long OutputMs);

/// <summary>One saved turn's figures for the export (2026-12-31), null for what wasn't measured (or whose column is missing). Never what was written.</summary>
public sealed record TurnFigure(long SessionId, int Ordinal, DateTimeOffset At, string Model, string? Folder, int ToolCalls, string Tools, int Errors, bool Cancelled,
    long Input, long Output, long? Reasoning, long? Context, long? FirstTokenMs, long? TimedOutput, long? OutputMs)
{
    /// <summary>Whether the turn has a speed (<see cref="ModelStat.TimedOutput"/>'s rule).</summary>
    public bool Timed => OutputMs > 0 && TimedOutput > 0;
}

/// <summary>What the export reads at one moment: each model's figures (<see cref="SessionStore.ModelStats"/>), the sessions and the turns, newest first.</summary>
public sealed record SessionFigures(IReadOnlyList<ModelStat> Models, IReadOnlyList<SessionFigure> Sessions, IReadOnlyList<TurnFigure> Turns);

public sealed partial class SessionStore
{
    /// <summary>
    /// The saved sessions' figures for <c>/usage</c> › Database's 📗 export (2026-12-31, the user's ask; their pick: figures and titles), read in one
    /// transaction under the store's lock, so a turn saved meanwhile can't make the three lists disagree. No <c>user_text</c>, <c>reply_text</c>,
    /// <c>history_json</c> or <c>command_history</c> is selected. The rules are <see cref="ModelStats"/>': a turn without a model takes its session's, a
    /// copy's turns count once, a missing column reads null. Null with the reason when anything can't be read: never part of the figures.
    /// </summary>
    public (SessionFigures? Figures, string? Error) Figures()
    {
        lock (_gate)
        {
            if (Open() is not { } connection)
            {
                return (null, Unavailable);
            }

            try
            {
                using var transaction = connection.BeginTransaction(deferred: true);
                return (new SessionFigures(ReadModelStats(connection), ReadSessionFigures(connection), ReadTurnFigures(connection)), null);
            }
            catch (SqliteException ex)
            {
                Fail("read the figures to export", ex);
                return (null, ex.Message);
            }
        }
    }

    /// <summary>The reason a read gives when the store can't be opened.</summary>
    public const string Unavailable = "the session database can't be opened";

    private List<SessionFigure> ReadSessionFigures(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        string timed = _extraColumns ? "t.output_ms > 0 AND t.timed_output > 0" : "0";
        command.CommandText = $"""
            SELECT s.id, s.title, s.started_at, s.updated_at, s.model, {(_extraColumns ? "s.cwd" : "NULL")}, count(t.id), COALESCE(sum(t.tool_calls), 0),
                   COALESCE(sum(min(t.errors, t.tool_calls)), 0), COALESCE(sum(t.cancelled), 0), COALESCE(sum(t.input_tokens), 0), COALESCE(sum(t.output_tokens), 0),
                   COALESCE(sum(CASE WHEN {timed} THEN {(_extraColumns ? "t.timed_output" : "0")} END), 0),
                   COALESCE(sum(CASE WHEN {timed} THEN {(_extraColumns ? "t.output_ms" : "0")} END), 0)
            FROM sessions s LEFT JOIN turns t ON t.session_id = s.id{NotCopied("AND", "t")}
            GROUP BY s.id ORDER BY s.updated_at DESC, s.id DESC
            """;
        using var reader = command.ExecuteReader();
        var sessions = new List<SessionFigure>();
        while (reader.Read())
        {
            sessions.Add(new SessionFigure(reader.GetInt64(0), reader.GetString(1), Parse(reader.GetString(2)), Parse(reader.GetString(3)), reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetInt32(6), reader.GetInt64(7), reader.GetInt64(8), reader.GetInt32(9), reader.GetInt64(10),
                reader.GetInt64(11), reader.GetInt64(12), reader.GetInt64(13)));
        }

        return sessions;
    }

    private List<TurnFigure> ReadTurnFigures(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        string extra = _extraColumns ? "COALESCE(NULLIF(t.model, ''), s.model), COALESCE(t.cwd, s.cwd), t.timed_output, t.output_ms" : "s.model, NULL, NULL, NULL";
        string reply = _replyColumns ? "t.reasoning_tokens, t.context_tokens, t.first_token_ms" : "NULL, NULL, NULL";
        command.CommandText = $"""
            SELECT t.session_id, t.ordinal, t.at, t.tool_calls, t.tool_names, min(t.errors, t.tool_calls), t.cancelled, t.input_tokens, t.output_tokens, {extra}, {reply}
            FROM turns t JOIN sessions s ON s.id = t.session_id{NotCopied("WHERE", "t")} ORDER BY t.at DESC, t.id DESC
            """;
        using var reader = command.ExecuteReader();
        long? Number(int column) => reader.IsDBNull(column) ? null : reader.GetInt64(column);
        var turns = new List<TurnFigure>();
        while (reader.Read())
        {
            turns.Add(new TurnFigure(reader.GetInt64(0), reader.GetInt32(1), Parse(reader.GetString(2)), reader.GetString(9), reader.IsDBNull(10) ? null : reader.GetString(10),
                reader.GetInt32(3), reader.GetString(4), reader.GetInt32(5), reader.GetInt64(6) != 0, reader.GetInt64(7), reader.GetInt64(8),
                Number(13), Number(14), Number(15), Number(11), Number(12)));
        }

        return turns;
    }
}

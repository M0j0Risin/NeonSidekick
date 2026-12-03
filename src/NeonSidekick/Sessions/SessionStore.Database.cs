using System.Globalization;
using Microsoft.Data.Sqlite;

namespace NeonSidekick.Sessions;

/// <summary>
/// One of the biggest saved sessions (2026-11-29, <c>/usage</c> › Bench's Session database): its stored history's size in bytes
/// (<c>octet_length</c>, read without loading the text), its turns and its last update.
/// </summary>
public sealed record BigSession(long Id, string Title, long Bytes, int Turns, DateTimeOffset Updated);

/// <summary>
/// The session database's own figures (2026-11-29, the user's ask: a Session database section at the bottom of <c>/usage</c> › Bench).
/// <paramref name="WithModel"/> and <paramref name="Timed"/> are null while the per-turn model and timing columns are missing for the
/// run, <paramref name="WithContext"/> while the reply columns are; <paramref name="Weeks"/> the turns a 7-day bucket, the last ending
/// today, oldest first; <paramref name="RetentionDue"/> the sessions <c>Session retention (days)</c> takes at the next start (0 when it keeps
/// them forever). <see cref="Unreadable"/> stands for a store that can't be read now.
/// </summary>
public sealed record SessionDbStats(long FileBytes, long WalBytes, long FreeBytes, int Sessions, int Turns, DateTimeOffset? Oldest, DateTimeOffset? Newest,
    int RetentionDue, int? WithModel, int? Timed, int? WithContext, IReadOnlyList<int> Weeks, IReadOnlyList<BigSession> Biggest)
{
    /// <summary>The store can't be read now (<see cref="SessionStore.Available"/> false or a failed query): the section's one dim line.</summary>
    public static readonly SessionDbStats Unreadable = new(0, 0, 0, 0, 0, null, null, 0, null, null, null, [], []);

    /// <summary>Whether this is <see cref="Unreadable"/>.</summary>
    public bool IsUnreadable => ReferenceEquals(this, Unreadable);

    /// <summary>The local day the last week ends on (the months under the weekly bars).</summary>
    public DateOnly Today { get; init; }

    /// <summary>The zone the figures were read in (2026-12-03, the review's #26): the dates shown convert with it, as the weeks do.</summary>
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

    /// <summary><c>Session retention (days)</c> as the figures were read (0: forever).</summary>
    public int RetentionDays { get; init; }

    /// <summary><c>Session logging</c>, set by the screen (the store doesn't know it).</summary>
    public bool Logging { get; init; } = true;
}

public sealed partial class SessionStore
{
    /// <summary>The weekly buckets the Session database section shows at most (2026-11-29).</summary>
    public const int DatabaseWeeks = 14;

    /// <summary>How many of the biggest sessions it lists (2026-11-29).</summary>
    public const int DatabaseBiggest = 3;

    /// <summary>
    /// The database's figures for <c>/usage</c> › Bench (2026-11-29, the user's ask), read-only, under the store's lock; null while the
    /// store is unavailable or a query fails (logged as <see cref="ModelStats"/> logs). The weeks are counted per UTC hour and each hour
    /// put on its day in <paramref name="zone"/> (the local zone when null), so a turn at 11 pm lands on the day the user saw.
    /// </summary>
    public SessionDbStats? DatabaseStats(DateTimeOffset now, int retentionDays, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        lock (_gate)
        {
            if (Open() is not { } connection)
            {
                return null;
            }

            try
            {
                long Scalar(string sql, params (string Name, object Value)[] args)
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = sql;
                    foreach (var (name, value) in args)
                    {
                        command.Parameters.AddWithValue(name, value);
                    }

                    return command.ExecuteScalar() is long scalar ? scalar : 0;
                }

                long free = Scalar("PRAGMA freelist_count") * Scalar("PRAGMA page_size");
                int sessions = (int)Scalar("SELECT count(*) FROM sessions");
                int turns = (int)Scalar("SELECT count(*) FROM turns");
                DateTimeOffset? oldest = null, newest = null;
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT min(started_at), max(updated_at) FROM sessions";
                    using var reader = command.ExecuteReader();
                    if (reader.Read() && !reader.IsDBNull(0))
                    {
                        oldest = Parse(reader.GetString(0));
                        newest = Parse(reader.GetString(1));
                    }
                }

                int due = retentionDays > 0
                    ? (int)Scalar("SELECT count(*) FROM sessions WHERE updated_at < $cutoff", ("$cutoff", Stamp(now.ToUniversalTime().AddDays(-retentionDays))))
                    : 0;
                int? withModel = null, timed = null, withContext = null;
                if (_extraColumns)
                {
                    withModel = (int)Scalar("SELECT count(*) FROM turns WHERE model IS NOT NULL AND model <> ''");
                    timed = (int)Scalar("SELECT count(*) FROM turns WHERE output_ms > 0 AND timed_output > 0");
                }

                if (_replyColumns)
                {
                    withContext = (int)Scalar("SELECT count(*) FROM turns WHERE context_tokens > 0");
                }

                var weeks = new int[DatabaseWeeks];
                var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
                using (var command = connection.CreateCommand())
                {
                    // By the minute (2026-12-03, the review's #10): a zone off the hour (+5:30, +5:45) puts part of an hour on another day.
                    command.CommandText = "SELECT substr(at, 1, 16), count(*) FROM turns WHERE at >= $since GROUP BY 1";
                    command.Parameters.AddWithValue("$since", Stamp(now.ToUniversalTime().AddDays(-(DatabaseWeeks * 7) - 1)));
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        if (!DateTime.TryParseExact(reader.GetString(0), "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture,
                                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var hour))
                        {
                            continue;
                        }

                        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(new DateTimeOffset(hour, TimeSpan.Zero), zone).DateTime);
                        int back = today.DayNumber - day.DayNumber;
                        if (back >= 0 && back < DatabaseWeeks * 7)
                        {
                            weeks[DatabaseWeeks - 1 - (back / 7)] += reader.GetInt32(1);
                        }
                    }
                }

                var biggest = new List<BigSession>();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT id, title, octet_length(history_json), turns, updated_at FROM sessions ORDER BY octet_length(history_json) DESC, id DESC LIMIT $n";
                    command.Parameters.AddWithValue("$n", DatabaseBiggest);
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        biggest.Add(new BigSession(reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? 0 : reader.GetInt64(2), reader.GetInt32(3), Parse(reader.GetString(4))));
                    }
                }

                return new SessionDbStats(SizeOf(_filePath), SizeOf(_filePath + "-wal"), free, sessions, turns, oldest, newest, due, withModel, timed, withContext, weeks, biggest)
                {
                    Today = today,
                    Zone = zone,
                    RetentionDays = Math.Max(0, retentionDays),
                };
            }
            catch (SqliteException ex)
            {
                Fail("read the database figures", ex);
                return null;
            }
        }
    }

    /// <summary>A file's size, 0 when it isn't there (2026-11-29: <c>FileInfo.Length</c> throws on a missing file).</summary>
    private static long SizeOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            info.Refresh();
            return info.Exists ? info.Length : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}

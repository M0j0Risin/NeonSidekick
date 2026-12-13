using System.Globalization;
using System.Text.Json;

namespace NeonSidekick.Claude;

/// <summary>One of the plan's usage windows as a <c>rate_limit_event</c> line reports it: its key (<c>five_hour</c>, <c>seven_day</c>…), the share used (0–1) and when it resets.</summary>
public sealed record ClaudePlanWindow(string Key, double Utilization, DateTimeOffset? ResetsAt);

/// <summary>
/// What the Claude Code CLI's last <c>rate_limit_event</c> said about the plan (2026-12-11, the user's ask: a limit was only seen when a
/// reply failed): the status (<c>allowed</c>; a warning or <c>rejected</c> as the CLI words it, kept as given), the window the status is
/// about, when that one resets, and every window the line listed (<c>unifiedWindows</c>). The shape is the spike's fixtures'
/// (<c>text-reply.jsonl</c>, <c>server-*.jsonl</c>); only the warning and rejected statuses are unseen, so the status is read as a string.
/// </summary>
public sealed record ClaudePlanLimit(string Status, string? Type, DateTimeOffset? ResetsAt, IReadOnlyList<ClaudePlanWindow> Windows)
{
    /// <summary>The status that is no news. Pinned.</summary>
    public const string Allowed = "allowed";

    /// <summary>Whether the status is anything but <see cref="Allowed"/>: a warning, a refusal, or a word this app has never seen.</summary>
    public bool Warns => !string.Equals(Status, Allowed, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the CLI refused the plan's requests (<c>rejected</c>).</summary>
    public bool Rejected => Status.Contains("reject", StringComparison.OrdinalIgnoreCase);

    /// <summary>The window the status is about, from <see cref="Windows"/>, or null when the line named none of them.</summary>
    public ClaudePlanWindow? Current => Type is { } type ? Windows.FirstOrDefault(w => string.Equals(w.Key, type, StringComparison.Ordinal)) : null;

    /// <summary>
    /// The limit a <c>rate_limit_event</c> line's root carries, or null when it has no <c>rate_limit_info</c> object (a bare event stays
    /// nothing, as it always was). A field of the wrong kind is left out, never a failure.
    /// </summary>
    public static ClaudePlanLimit? Read(JsonElement root)
    {
        if (!root.TryGetProperty("rate_limit_info", out var info) || info.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var windows = new List<ClaudePlanWindow>();
        if (info.TryGetProperty("unifiedWindows", out var unified) && unified.ValueKind == JsonValueKind.Object)
        {
            foreach (var window in unified.EnumerateObject())
            {
                if (window.Value.ValueKind == JsonValueKind.Object)
                {
                    double used = window.Value.TryGetProperty("utilization", out var u) && u.ValueKind == JsonValueKind.Number && u.TryGetDouble(out double share) ? share : 0;
                    windows.Add(new ClaudePlanWindow(window.Name, Math.Clamp(used, 0, 10), Epoch(window.Value, "resetsAt")));
                }
            }
        }

        string status = info.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String && s.GetString() is { Length: > 0 } word ? word : Allowed;
        string? type = info.TryGetProperty("rateLimitType", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        return new ClaudePlanLimit(status, type, Epoch(info, "resetsAt"), windows);
    }

    // Through UnixTime (2026-12-13, review #5): a millisecond resetsAt past FromUnixTimeSeconds' range failed the turn, the parsers catching JsonException only.
    private static DateTimeOffset? Epoch(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long seconds)
            ? Platform.UnixTime.FromSeconds(seconds)
            : null;
}

/// <summary>
/// The plan's limits for the run (2026-12-11, the user's ask): the account's, so every Claude Code process the app starts — the chat's,
/// a bot's, an advisor's, a side loop's, a one-shot title, a <c>/claude</c> run — writes the latest it read here, and <c>/usage</c> reads
/// it from here, never from one client. A warning is said once per window, reset and status (<see cref="TakeWarnings"/>). Thread-safe:
/// clients write from their own reads.
/// </summary>
public sealed class ClaudePlanLimits
{
    private readonly object _gate = new();
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    private readonly List<ClaudePlanLimit> _unsaid = [];
    private ClaudePlanLimit? _latest;

    /// <summary>The latest limit read this run, or null before any.</summary>
    public ClaudePlanLimit? Latest
    {
        get
        {
            lock (_gate)
            {
                return _latest;
            }
        }
    }

    /// <summary>
    /// Raised, on the writer's thread, when a warning starts waiting for <see cref="TakeWarnings"/>: the screen wakes its idle line with it (a
    /// bot's or a side loop's process reads one between turns). Must not block.
    /// </summary>
    public event Action? Warned;

    /// <summary>Whether a warning waits for <see cref="TakeWarnings"/>.</summary>
    public bool HasWarnings
    {
        get
        {
            lock (_gate)
            {
                return _unsaid.Count > 0;
            }
        }
    }

    /// <summary>Keeps <paramref name="limit"/> as the latest; a status not yet warned of for its window and reset waits for <see cref="TakeWarnings"/>.</summary>
    public void Note(ClaudePlanLimit limit)
    {
        ArgumentNullException.ThrowIfNull(limit);
        bool warned = false;
        lock (_gate)
        {
            _latest = limit;
            if (limit.Warns && _warned.Add(WarningKey(limit)))
            {
                _unsaid.Add(limit);
                warned = true;
            }
        }

        if (warned)
        {
            Warned?.Invoke();
        }
    }

    /// <summary>The limits whose warning has not been said yet, each once (the screen's idle line and turn end, headless after a turn).</summary>
    public IReadOnlyList<ClaudePlanLimit> TakeWarnings()
    {
        lock (_gate)
        {
            if (_unsaid.Count == 0)
            {
                return [];
            }

            var taken = _unsaid.ToList();
            _unsaid.Clear();
            return taken;
        }
    }

    private static string WarningKey(ClaudePlanLimit limit) =>
        (limit.Type ?? "") + "|" + (limit.ResetsAt?.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) ?? "") + "|" + limit.Status.ToLowerInvariant();
}

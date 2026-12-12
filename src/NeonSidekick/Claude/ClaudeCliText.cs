using System.Globalization;
using System.Text;
using Microsoft.Extensions.AI;

namespace NeonSidekick.Claude;

/// <summary>The words of the Claude Code server (2026-09-30): the transcript's, the model's and the log's. Pinned where marked.</summary>
public static class ClaudeCliText
{
    // ── the model's ──────────────────────────────────────────────────────────

    /// <summary>
    /// The text ahead of a user message that carries the turn's seeded tool answers (the clock, the working directory, the
    /// memory, a process that ended): the app ran them, the model did not, and the CLI is sent no call for them. Pinned.
    /// </summary>
    public static string SeededContext(IReadOnlyList<string> lines) =>
        "(From the app, not typed by the user: what these tools answered at the start of this turn.)\n" + string.Join("\n", lines);

    /// <summary>One seeded answer: <c>get_time: …</c>. Pinned.</summary>
    public static string SeededLine(string tool, string result) => tool + ": " + result.Trim();

    /// <summary>
    /// The system prompt's last line when the turn offers tools: the rules above name them bare (<c>read_file</c>), the CLI
    /// shows them prefixed. Pinned.
    /// </summary>
    public const string ToolNamesNote =
        "Your tools are this app's, reached through its MCP server: each appears to you as " + ClaudeArguments.McpToolPrefix + "<name>, and the instructions above call it by <name> alone.";

    /// <summary>The opening line of a session that starts over with the conversation so far. Pinned.</summary>
    public const string PreambleHeader = "(The conversation so far, from before this session — for context, not a new request:)";

    /// <summary>A user's line in the preamble. Pinned.</summary>
    public static string PreambleUser(string text) => "User: " + text.Trim();

    /// <summary>The assistant's line in the preamble. Pinned.</summary>
    public static string PreambleAssistant(string text) => "Assistant: " + text.Trim();

    /// <summary>
    /// A request asked beside the chat, flattened for a one-shot <c>claude -p</c>'s stdin: a lone user message as it is,
    /// else each message on its own as <c>User:</c> / <c>Assistant:</c> / <c>Tool result:</c>. Pinned.
    /// </summary>
    public static string Flatten(IReadOnlyList<ChatMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (messages is [{ Role: var role } only] && role == ChatRole.User)
        {
            return only.Text;
        }

        var sb = new StringBuilder();
        foreach (var message in messages)
        {
            string text = message.Text;
            if (message.Role == ChatRole.Tool || message.Contents.Any(c => c is FunctionResultContent))
            {
                text = string.Join("\n", message.Contents.OfType<FunctionResultContent>().Select(ClaudeServerInput.ResultText));
                Append(sb, "Tool result: ", text);
            }
            else if (message.Role == ChatRole.Assistant)
            {
                Append(sb, "Assistant: ", text);
            }
            else
            {
                Append(sb, "User: ", text);
            }
        }

        return sb.ToString().TrimEnd();

        static void Append(StringBuilder sb, string label, string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                sb.Append(label).Append(text.Trim()).Append("\n\n");
            }
        }
    }

    /// <summary>An MCP call answered when the turn it belonged to ended first (an interrupt, a failure). Pinned.</summary>
    public const string CallCancelled = "Error: the turn was canceled before this tool ran.";

    /// <summary>A call the loop gave no result for. Pinned.</summary>
    public const string NoResultError = "Error: the app returned no result for this call.";

    /// <summary>An MCP call that arrives with no turn to answer it. Pinned.</summary>
    public const string NoTurnError = "Error: no turn is waiting for this call.";

    /// <summary>An MCP call that could not be paired with a call of the stream. Pinned.</summary>
    public const string UnmatchedCallError = "Error: this call could not be matched to the model's turn.";

    // ── the transcript's ─────────────────────────────────────────────────────

    /// <summary>The CLI stopped mid-turn: its exit code and stderr's tail. Pinned.</summary>
    public static string EndedError(int? exitCode, string stderr) =>
        "Claude Code ended" + (exitCode is { } code ? " with exit code " + code.ToString(CultureInfo.InvariantCulture) : "")
        + (string.IsNullOrWhiteSpace(stderr) ? "" : ": " + stderr.ReplaceLineEndings(" ").Trim());

    /// <summary>A write to a CLI that is not running. Pinned.</summary>
    public const string NotRunningError = "Claude Code is not running";

    /// <summary>A response past <c>LLM request timeout</c>. Pinned.</summary>
    public static string RequestTimedOut(TimeSpan timeout) =>
        "Claude Code did not answer within " + Llm.LlmTimeouts.Format(timeout);

    /// <summary>The app's own path is unknown (no relay to name). Pinned.</summary>
    public const string NoOwnExecutable = "the app's own executable path is unknown, so the Claude Code server has no way to reach its tools";

    /// <summary><c>/server claude-code</c> while the Claude Code server is off or the CLI is missing. Pinned.</summary>
    public const string NotOfferedError = "The Claude Code server is not offered: turn on Claude Code server on /settings › Frontier › Anthropic, and install Claude Code (or set Claude Code executable on the same tab).";

    /// <summary>A saved Claude CLI URL the switch or a missing CLI turns off: logged at connect, a blank URL's discovery follows. Pinned.</summary>
    public const string NotOfferedWarning = "The LLM URL names the Claude Code server, which is not offered (Claude Code server off, or Claude Code not found); looking for a server instead.";

    /// <summary>
    /// What the Claude Code server is, on the band under <c>/server</c>'s list (2026-12-06, the user's ask: the row itself counts its models as the
    /// Anthropic and OpenAI rows do, <see cref="Llm.LlmEndpointProbe.ChatModels"/>; the row's detail until then). A typed filter reads it too. Pinned.
    /// </summary>
    public const string BandDetail = "Claude Code, the app's tools over MCP";

    // ── the relay's (stderr, which the CLI logs) ─────────────────────────────

    public static string RelayBadAddress(string address) => $"neonsidekick relay: '{address}' is not a host:port address";

    public static string RelayCouldNotConnect(string address, string why) => $"neonsidekick relay: could not connect to {address}: {why}";

    // ── the log ──────────────────────────────────────────────────────────────

    public static string StartedLog(int pid, ClaudeServerLaunch launch, bool resume, int tools) =>
        $"Claude Code server: started pid {pid.ToString(CultureInfo.InvariantCulture)} ({(resume ? "resume" : "new")} {launch.SessionId}, {ClaudeServerHost.Describe(launch)}, {tools.ToString(CultureInfo.InvariantCulture)} tools) in {launch.WorkingDirectory}";

    public static string EndedLog(int? code) =>
        "Claude Code server: ended" + (code is { } exit ? " (exit code " + exit.ToString(CultureInfo.InvariantCulture) + ")" : "");

    public const string StoppedLog = "Claude Code server: stopped";

    public const string InterruptedLog = "Claude Code server: turn interrupted";

    public const string StoppedMidTurnLog = "Claude Code server: a turn left mid-way did not end on an interrupt; stopping the CLI (the next turn resumes the session)";

    /// <summary>A linked profile's own host (2026-10-13) failed to close its MCP listener after its CLI stopped.</summary>
    public static string HostDisposeFailedLog(Exception ex) => "Claude Code server: an advisor's or bot's process host did not close cleanly: " + ex.Message;

    public static string SessionLostLog(string id) => $"Claude Code server: session {id} could not be resumed; starting it over with the conversation so far";

    public static string SessionInUseLog(string id) => $"Claude Code server: session {id} exists already; resuming it";

    /// <summary>What the CLI says when <c>--resume</c> names a session it does not have (the same words <c>/claude</c> reads).</summary>
    public const string SessionLostMarker = "No conversation found";

    /// <summary>What the CLI says when <c>--session-id</c> names a session it has.</summary>
    public const string SessionInUseMarker = "already in use";

    public static string TurnLog(ClaudeServerEvent.Result result, decimal cost) =>
        $"Claude Code server: turn {(result.IsError ? "ended with " + (result.TerminalReason ?? "an error") : "done")}, {ClaudeText.Dollars(cost)}";

    public static string ForeignToolsLog(IEnumerable<string> tools) =>
        "Claude Code server: the CLI offers tools that are not the app's: " + string.Join(", ", tools.Where(t => !t.StartsWith(ClaudeArguments.McpToolPrefix, StringComparison.Ordinal)));

    public static string UnmatchedCallLog(string name) => $"Claude Code server: an MCP call to {name} matched no call of the stream";

    public static string ToolNameTooLongLog(string name) =>
        $"Claude Code server: {name} is left off the MCP list: with {ClaudeArguments.McpToolPrefix} its name passes {ClaudeMcpServer.MaxToolNameLength.ToString(CultureInfo.InvariantCulture)} characters";

    public const string RelayRefusedLog = "Claude Code server: a connection to the MCP listener sent no valid key; closed";

    public const string RelayConnectedLog = "Claude Code server: the MCP relay connected";

    public static string McpServerFailedLog(string why) => "Claude Code server: the MCP server failed: " + why;

    public static string OneShotStartedLog(int pid, string model) =>
        $"Claude Code server: one-shot request, pid {pid.ToString(CultureInfo.InvariantCulture)}, model {model}";

    // ── the plan's limits (2026-12-11, the user's ask) ───────────────────────

    /// <summary>The <c>/usage</c> Context tab's section, the Web UI's tile and the plain lines' heading. Pinned.</summary>
    public const string PlanLimitsHeading = "Plan limits";

    /// <summary>The row of a status that is not <c>allowed</c>, shown as the CLI words it. Pinned.</summary>
    public const string PlanStatusLabel = "Status";

    /// <summary>A window's name: <c>5-hour</c>, <c>7-day</c>, <c>7-day Opus</c>; one this app has never seen as its key, spaced. Pinned.</summary>
    public static string PlanWindowName(string key) => key switch
    {
        "five_hour" => "5-hour",
        "seven_day" => "7-day",
        "seven_day_opus" => "7-day Opus",
        "seven_day_sonnet" => "7-day Sonnet",
        _ => key.Replace('_', ' '),
    };

    /// <summary>
    /// When a window resets, in <paramref name="zone"/>'s time: <c>3:00 PM</c> today, <c>Fri 9:00 AM</c> within the week, <c>Dec 18 9:00 AM</c>
    /// further. Pinned.
    /// </summary>
    public static string PlanWhen(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = TimeZoneInfo.ConvertTime(at, zone);
        var today = TimeZoneInfo.ConvertTime(now, zone);
        string time = local.ToString("h:mm tt", CultureInfo.InvariantCulture);
        return local.Date == today.Date ? time
            : local.Date > today.Date && local.Date < today.Date.AddDays(7) ? local.ToString("ddd ", CultureInfo.InvariantCulture) + time
            : local.ToString("MMM d ", CultureInfo.InvariantCulture) + time;
    }

    /// <summary>A window's share used, a whole percent: <c>14%</c>.</summary>
    public static string PlanPercent(double utilization) =>
        ((int)Math.Round(utilization * 100, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + "%";

    /// <summary>A window's row: <c>14% · resets 3:00 PM</c>. Pinned.</summary>
    public static string PlanWindowValue(ClaudePlanWindow window, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(window);
        return PlanPercent(window.Utilization) + (window.ResetsAt is { } at ? " · resets " + PlanWhen(at, now, zone) : "");
    }

    /// <summary>
    /// The section's rows: one a window (<c>5-hour  14% · resets 3:00 PM</c>), then the status when it isn't <c>allowed</c>; a line that listed no
    /// window has its own type's row with its reset. Pure.
    /// </summary>
    public static IReadOnlyList<(string Label, string Value)> PlanRows(ClaudePlanLimit limit, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(limit);
        var rows = limit.Windows.Select(w => (PlanWindowName(w.Key), PlanWindowValue(w, now, zone))).ToList();
        if (rows.Count == 0 && limit.Type is { } type)
        {
            rows.Add((PlanWindowName(type), limit.ResetsAt is { } at ? "resets " + PlanWhen(at, now, zone) : "—"));
        }

        if (limit.Warns)
        {
            rows.Add((PlanStatusLabel, limit.Status));
        }

        return rows;
    }

    /// <summary>
    /// The warning said once a window, reset and status (under 🖥️; headless a <c>[notice]</c> line): <c>Claude Code plan: the 5-hour limit
    /// is near (86% used, resets 3:00 PM).</c>, <c>… the 5-hour limit is reached; it resets 3:00 PM.</c>, or a status this app has never seen
    /// as the CLI words it. Pinned.
    /// </summary>
    public static string PlanWarning(ClaudePlanLimit limit, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(limit);
        string name = limit.Type is { } type ? "the " + PlanWindowName(type) + " limit" : "a limit";
        string? when = (limit.ResetsAt ?? limit.Current?.ResetsAt) is { } at ? PlanWhen(at, now, zone) : null;
        if (limit.Rejected)
        {
            return "Claude Code plan: " + name + " is reached" + (when is null ? "." : "; it resets " + when + ".");
        }

        var parts = new List<string>(2);
        if (limit.Current is { } current)
        {
            parts.Add(PlanPercent(current.Utilization) + " used");
        }

        if (when is not null)
        {
            parts.Add("resets " + when);
        }

        string tail = parts.Count > 0 ? " (" + string.Join(", ", parts) + ")" : "";
        return limit.Status.Contains("warning", StringComparison.OrdinalIgnoreCase)
            ? "Claude Code plan: " + name + " is near" + tail + "."
            : "Claude Code plan: " + name + " says " + limit.Status + tail + ".";
    }
}

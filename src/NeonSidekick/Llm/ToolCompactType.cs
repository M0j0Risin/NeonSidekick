using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm;

/// <summary>
/// What the tool loop does when a request's usage reaches the <c>Model › Auto compact (%)</c> share of
/// the window mid-turn (<see cref="Assistant.ContextGuard"/>) — the automatic compact checks only
/// at the top of a message, and one message can walk the context to the ceiling by itself.
/// </summary>
public enum ToolCompactMode
{
    /// <summary>
    /// <see cref="Prune"/> first; when the next request is still estimated at or over the share, a summary
    /// (2026-09-28, the user's report: a long turn climbed past the share toward the ceiling with nothing
    /// left to prune) — the turns before this one, then, if that is not enough, this turn's earlier iterations.
    /// Since 2026-11-09 a second summary past the ceiling (<see cref="Assistant.TurnContextGuard.CeilingTokens"/>), the newest results cut
    /// to fit there, and a request the server refuses as too long shrunk and sent again. Since 2026-11-10 (D2) the older turns are pruned
    /// past the ceiling, after the summaries, before any cut.
    /// </summary>
    Compact,

    /// <summary>
    /// This turn's older tool results and long call arguments (every iteration's but the last; the arguments since 2026-10-17) become stubs
    /// and the loop carries on. Since 2026-11-09, past the ceiling, the last iteration's results are cut to fit, and a request the server
    /// refuses as too long is shrunk (the older turns pruned too) and sent again. Since 2026-11-10 (D2) the older turns are pruned past
    /// the ceiling too, before any cut.
    /// </summary>
    Prune,

    /// <summary>The turn ends with an error notice; the results so far stay in the history.</summary>
    Stop,

    /// <summary>No check: the server's own limit answers.</summary>
    Nothing,
}

/// <summary>
/// The tool-compact-type setting: the four words the operator picks from (<c>compact</c>, <c>prune</c>, <c>stop</c>,
/// <c>off</c>) and their mapping to <see cref="ToolCompactMode"/>, the <see cref="CompactType"/>
/// shape. <see cref="Resolve"/> is the one place the saved string becomes the enum: a hand-edited
/// value that is none of them falls back to <see cref="Default"/> with a warning.
/// </summary>
public static class ToolCompactType
{
    /// <summary>
    /// Prune, then summarise if that was not enough. The compiled default since 2026-09-28 (it was <c>prune</c>:
    /// a prune alone cannot touch the turns before this one, the model's own call arguments or the last
    /// iteration, and a long turn walked past the share toward the ceiling), pinned by <c>AppSettingsTests</c>.
    /// Since 2026-11-09, past the ceiling, a prune does cut the last iteration's results, but only to fit, so a summary is still what keeps
    /// a long turn under the share.
    /// </summary>
    public const string Default = "compact";

    /// <summary>The types in menu order.</summary>
    public static readonly string[] Names = { "compact", "prune", "stop", "off" };

    /// <summary>The words retired on 2026-10-13 (the settings verbiage pass, the user's call), still read: old → new (<see cref="RetiredWords"/>).</summary>
    internal static readonly IReadOnlyDictionary<string, string> Retired = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["nothing"] = "off",
    };

    private const string Category = "Llm";

    /// <summary>Trims and ignores case; false for anything that is not one of <see cref="Names"/>.</summary>
    public static bool TryParse(string? text, out ToolCompactMode mode)
    {
        switch (RetiredWords.Current(text, Retired))
        {
            case "compact": mode = ToolCompactMode.Compact; return true;
            case "prune": mode = ToolCompactMode.Prune; return true;
            case "stop": mode = ToolCompactMode.Stop; return true;
            case "off": mode = ToolCompactMode.Nothing; return true;
            default: mode = ToolCompactMode.Compact; return false;
        }
    }

    /// <summary>The saved word for <paramref name="mode"/>.</summary>
    public static string Name(ToolCompactMode mode) => mode switch
    {
        ToolCompactMode.Prune => "prune",
        ToolCompactMode.Stop => "stop",
        ToolCompactMode.Nothing => "off",
        _ => "compact",
    };

    /// <summary>The menu hint next to a type. Pinned.</summary>
    public static string Describe(string name) => name switch
    {
        "compact" => "prune, summarize, then cut the newest results to fit",
        "prune" => "stub older results and long arguments, cut the newest to fit",
        "stop" => "end the turn with a notice; /compact or /clear first",
        "off" => "no check; the server's own limit answers",
        _ => "",
    };

    /// <summary>The mode in force for <paramref name="effective"/>; an unknown saved value warns and uses <see cref="Default"/>.</summary>
    public static ToolCompactMode Resolve(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (TryParse(effective.LlmToolCompactType, out var mode))
        {
            return mode;
        }

        DiagnosticLog.Warn(Category,
            $"{nameof(AppSettingsData.LlmToolCompactType)}='{effective.LlmToolCompactType}' is not one of {string.Join(", ", Names)}. Using {Default}.");
        TryParse(Default, out mode);
        return mode;
    }
}

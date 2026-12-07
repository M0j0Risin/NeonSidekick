using Microsoft.Extensions.AI;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm;

/// <summary>
/// Which sampling set a request takes (2026-12-07, the user's asks and picks: model cards give a thinking line and a non-thinking
/// line, Qwen's differing in temperature and top_p): <see cref="Thinking"/> while <c>/reasoning</c> is low to xhigh,
/// <see cref="NoThinking"/> under <c>none</c>. <see cref="Both"/> is no mode in force but the set both share, the entry's own fields
/// (<see cref="LlmSamplingEntry"/>), so a <c>profile.json</c> from before the split reads the same in either mode.
/// </summary>
public enum SamplingMode
{
    Both,
    Thinking,
    NoThinking,
}

/// <summary>The mode in force for a profile (<see cref="SamplingMode"/>).</summary>
public static class SamplingModes
{
    /// <summary><see cref="SamplingMode.NoThinking"/> when <c>/reasoning</c> resolves to none, else <see cref="SamplingMode.Thinking"/>; never <see cref="SamplingMode.Both"/>.</summary>
    public static SamplingMode For(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return ReasoningLevel.Resolve(effective) == ReasoningEffort.None ? SamplingMode.NoThinking : SamplingMode.Thinking;
    }

    /// <summary>The mode's words in the log line and the notices: <c>thinking</c>, <c>no thinking</c>, or empty for Both. Pinned.</summary>
    public static string Words(SamplingMode mode) => mode switch
    {
        SamplingMode.Thinking => "thinking",
        SamplingMode.NoThinking => "no thinking",
        _ => "",
    };
}

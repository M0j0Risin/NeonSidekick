using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.Skills;

/// <summary>
/// The <c>Reflection › Reasoning</c> setting: the reasoning level of the skill-learning reflection
/// (<see cref="SkillLearner"/>) — <c>profile</c>, the profile's own <c>Model › Reasoning</c> level
/// (<c>profile-default</c> until later on 2026-09-19, no old spelling kept), or one of the five
/// levels outright; <c>none</c> the default from 2026-09-19 to 2026-11-30 (the profile's level before), and <c>profile</c> again since
/// 2026-11-30 (the user's ask: a reflection thinks at the profile's own level unless told otherwise; a fresh profile's level is
/// <c>none</c> anyway). The <c>CompactType</c> shape: <see cref="Resolve"/> is the one place the saved word is read, a hand-edited
/// stranger warns and uses the default.
/// </summary>
public static class ReflectionReasoning
{
    public const string Profile = "profile";

    /// <summary>The profile's level (2026-11-30, the user's ask; <c>none</c> from 2026-09-19). The compiled default, pinned by <c>AppSettingsTests</c>.</summary>
    public const string Default = Profile;

    /// <summary>The words in menu order: the profile's level first, then the five levels.</summary>
    public static readonly string[] Names = [Profile, .. ReasoningLevel.Levels];

    /// <summary>Trims and ignores case; <paramref name="effort"/> is null for <see cref="Profile"/>. False for anything not in <see cref="Names"/>.</summary>
    public static bool TryParse(string? text, out ReasoningEffort? effort)
    {
        string word = text?.Trim().ToLowerInvariant() ?? "";
        if (word == Profile)
        {
            effort = null;
            return true;
        }

        if (ReasoningLevel.TryParse(word, out var level))
        {
            effort = level;
            return true;
        }

        effort = null;
        return false;
    }

    /// <summary>The menu hint next to a word. Pinned.</summary>
    public static string Describe(string name) => name switch
    {
        Profile => "the profile's LLM reasoning level, or Profile's when one is set",
        _ => ReasoningLevel.Describe(name),
    };

    /// <summary>
    /// The effort the reflection runs at for <paramref name="effective"/>: the profile's level under <see cref="Profile"/> — since 2026-12-11 the
    /// <c>Reflection › Profile</c>'s (<paramref name="reflectionProfile"/>, its saved settings) when one is set; an unknown saved value warns and
    /// uses <see cref="Default"/>, the profile's level since 2026-11-30 (thinking off until then).
    /// </summary>
    public static ReasoningEffort Resolve(AppSettingsData effective, AppSettingsData? reflectionProfile = null)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var own = reflectionProfile ?? effective;
        if (TryParse(effective.ReflectionReasoning, out var effort))
        {
            return effort ?? ReasoningLevel.Resolve(own);
        }

        DiagnosticLog.Warn(SkillCatalog.Category,
            $"{nameof(AppSettingsData.ReflectionReasoning)}='{effective.ReflectionReasoning}' is not one of {string.Join(", ", Names)}. Using {Default}.");
        return ReasoningLevel.Resolve(own);
    }
}

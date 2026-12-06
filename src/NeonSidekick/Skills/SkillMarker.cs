namespace NeonSidekick.Skills;

/// <summary>
/// The sidecar the retired <c>/skills add</c> wrote last into an installed skill's folder (2026-09-26 to 2026-12-06, when it was retired, the
/// user's call). Such a skill is a plain skill now and the file is never read; it is only kept out of reach: <see cref="SkillCatalog"/> leaves it
/// out of the files <c>load_skill</c> lists, <see cref="SkillEditor"/> protects it and drops it from a copy.
/// </summary>
public static class SkillMarker
{
    /// <summary>The sidecar's name.</summary>
    public const string FileName = ".neon-source.json";
}

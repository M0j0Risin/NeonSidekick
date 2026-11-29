using System.Security.Cryptography;

namespace NeonSidekick.Skills;

/// <summary>
/// What a reflection's <c>skill_editor</c> may write (2026-10-02, the reflection audit; one guard per reflection, never the main chat's):
/// <list type="bullet">
/// <item>a rewrite of a skill's instructions, or a supporting file written or edited, only for a skill its <c>load_skill</c> served in this
/// reflection (<see cref="Loaded"/>) — the instruction had always asked for that, nothing held a model to it, and a body rewritten blind
/// loses what the model never read;</item>
/// <item>and only while the SKILL.md is what that load served: a turn (or the user) that changed the skill while the reflection ran
/// would otherwise lose its change to the reflection's stale copy;</item>
/// <item>nothing at all in a skill installed with <c>/skills add</c> under <see cref="ReflectionInstalledPolicy.ReadOnly"/>;</item>
/// <item>nothing at all in a disabled or locked skill (2026-10-09, <see cref="SkillDisable"/>, <see cref="SkillLock"/>), refused before
/// the load check with the editor's own sentence, the disable's first when both.</item>
/// </list>
/// A description-only update passes the first two (the catalog shows the description). Each refusal is an <c>Error:</c> sentence the
/// model reads and may act on within <c>Reflection max requests</c>; the load counts by the SKILL.md's SHA-256.
/// </summary>
public sealed class ReflectionWriteGuard
{
    private readonly Func<SkillRoots> _roots;
    private readonly bool _external;
    private readonly ReflectionInstalledPolicy _installed;
    private readonly bool _create;
    private readonly Dictionary<string, string> _loaded = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="roots">The roots the reflection writes under (fixed at its decision).</param>
    /// <param name="external">Whether the external root is read, as the editor reads it.</param>
    /// <param name="installed">What the reflection may do to an installed skill (<c>Reflection edit installed skills</c>).</param>
    /// <param name="create">
    /// Whether the reflection may create (<c>Reflection writes</c>, 2026-10-16): false under <c>update-only</c>, where the locked and installed
    /// refusals never point to a companion skill (a create the editor would refuse) and say to leave the skill as it is instead.
    /// </param>
    public ReflectionWriteGuard(Func<SkillRoots> roots, bool external, ReflectionInstalledPolicy installed, bool create = true)
    {
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
        _external = external;
        _installed = installed;
        _create = create;
    }

    /// <summary>
    /// Whether a reflection could update <paramref name="skill"/> at all (2026-10-16, <c>Reflection writes</c> <c>update-only</c>: with none, no
    /// reflection is started): not an external skill (the app never writes one), not locked when the catalog scanned (the guard checks the
    /// disk again at the write), and not an installed skill under <see cref="ReflectionInstalledPolicy.ReadOnly"/>. Callers pass the catalog's
    /// offered skills (<see cref="SkillCatalog.Skills"/>): a disabled or shadowed one is not among them, nor a global one while the profile has
    /// <c>Global skills</c> off.
    /// </summary>
    public static bool Updatable(Skill skill, ReflectionInstalledPolicy installed)
    {
        ArgumentNullException.ThrowIfNull(skill);
        return !SkillScopes.IsReadOnly(skill.Scope)
            && !skill.Locked
            && !(installed == ReflectionInstalledPolicy.ReadOnly && SkillProvenance.Read(skill.Directory) is not null);
    }

    /// <summary>The policy in force for installed skills.</summary>
    public ReflectionInstalledPolicy Installed => _installed;

    /// <summary><c>load_skill</c> served <paramref name="skill"/>'s instructions: what its SKILL.md held then is what a rewrite may replace.</summary>
    public void Loaded(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        if (Hash(skill.FilePath) is { } hash)
        {
            _loaded[skill.FolderName] = hash;
        }
    }

    /// <summary>
    /// Null when the write may go ahead; else the refusal's sentence. <paramref name="rewrite"/> is true for new instructions and the file
    /// actions, false for a description alone. A name that is no skill in a writable root passes: the editor answers it.
    /// </summary>
    public string? Refusal(string name, bool rewrite)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        var roots = _roots();
        if (SkillEditor.Find(roots, name, _external) is not { } scope || SkillScopes.IsReadOnly(scope))
        {
            return null;
        }

        string directory = Path.Combine(roots.Of(scope), name);
        if (SkillDisable.IsDisabled(directory))
        {
            // Disabled (2026-10-09): said first, not "load it first" — load_skill never serves a disabled skill.
            return SkillText.Disabled(name);
        }

        if (SkillLock.IsLocked(directory))
        {
            // Locked (later on 2026-10-09, the user's call): said first too, so a reflection spends no call on a load the editor would
            // refuse anyway; the sentence is the editor's own, pointing to a companion skill.
            return _create ? SkillText.Locked(name) : SkillText.LockedUpdateOnly(name);
        }

        if (_installed == ReflectionInstalledPolicy.ReadOnly && SkillProvenance.Read(directory) is { } origin)
        {
            return _create ? SkillText.InstalledReadOnly(name, origin.Repo) : SkillText.InstalledReadOnlyUpdateOnly(name, origin.Repo);
        }

        if (!rewrite)
        {
            return null;
        }

        if (!_loaded.TryGetValue(name, out string? seen))
        {
            return SkillText.LoadBeforeRewrite(name);
        }

        return Hash(Path.Combine(directory, SkillCatalog.FileName)) is { } now && !string.Equals(now, seen, StringComparison.Ordinal)
            ? SkillText.ChangedSinceLoad(name)
            : null;
    }

    /// <summary>The file's SHA-256 as hex, or null when it cannot be read.</summary>
    private static string? Hash(string file)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

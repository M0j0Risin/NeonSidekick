using NeonSidekick.Skills;

namespace NeonSidekick.CustomCommands;

/// <summary>
/// What a skill gives the command made of it (2026-11-28, Item #14 of the /usage cleanup): its description, its <c>SKILL.md</c> body (folded and
/// cleaned), the frontmatter's other keys that have no place in a command, and whether a <c>\$</c> in the body may read differently once it
/// runs. Since 2026-11-29 (the review of 48472034's #60, the user's call) the body is written unescaped, so <see cref="LivePlaceholders"/>
/// are filled with what is typed after the command.
/// </summary>
public sealed record SkillAsCommand(string Description, string Body, IReadOnlyList<string> DroppedKeys, bool MayReadDifferently, IReadOnlyList<string> LivePlaceholders);

/// <summary>
/// What a command gives the skill made of it (2026-11-28, Item #14): its description (the frontmatter's, else the body's first line, flattened and
/// cut to <see cref="SkillFrontmatter.MaxDescriptionLength"/>), its body as the instructions (an escaped placeholder made plain text), the
/// placeholders that will show as written, and Claude Code's restricting keys that aren't carried over. <see cref="FrontmatterWarning"/>
/// (2026-11-29, #51): the file's frontmatter didn't read, so a convert is refused and a clone says what it carries.
/// </summary>
public sealed record CommandAsSkill(string Description, string Instructions, IReadOnlyList<string> LivePlaceholders, IReadOnlyList<string> DroppedKeys,
    string? FrontmatterWarning = null);

/// <summary>
/// The reads behind <c>/skills</c>' and <c>/commands</c>' convert and clone (2026-11-28, Item #14 of the /usage cleanup, the user's idea): each side's
/// file read whole and afresh, never from a list's display record, so nothing is cut or cleaned for the screen. The writes are each side's own
/// editor (<see cref="CustomCommandEditor.Save"/>, <see cref="SkillEditor.Create"/>), the deletes their bin-aware ones.
/// </summary>
public static class SkillCommandConversion
{
    /// <summary>Where a skill's command goes: a global skill's to the global commands, every other (profile, project, external) to the profile's.</summary>
    public static CustomCommandScope CommandScopeOf(SkillScope scope) => scope == SkillScope.Global ? CustomCommandScope.Global : CustomCommandScope.Profile;

    /// <summary>Where a command's skill goes: the same scope.</summary>
    public static SkillScope SkillScopeOf(CustomCommandScope scope) => scope == CustomCommandScope.Global ? SkillScope.Global : SkillScope.Profile;

    /// <summary>
    /// <paramref name="skill"/>'s <c>SKILL.md</c> read whole (<see cref="SkillCatalog.ReadWhole"/>, 2026-11-29, the review of 48472034's #18: the
    /// catalog's decode, a project skill's cap, Claude's rules for a Claude-style skill; not <see cref="SkillCatalog.ReadBody"/>, which cuts).
    /// Null with <paramref name="failed"/> when it can't be read or parsed. The body is kept as written (#60), so a <c>\$</c> of its own reads
    /// differently once the command runs: <see cref="SkillAsCommand.MayReadDifferently"/>.
    /// </summary>
    public static SkillAsCommand? FromSkill(Skill skill, out SkillCatalog.ReadResult failed)
    {
        ArgumentNullException.ThrowIfNull(skill);
        failed = SkillCatalog.ReadWhole(skill, out var frontmatter);
        if (failed.Outcome != SkillCatalog.ReadOutcome.Ok || frontmatter is null)
        {
            if (failed.Outcome == SkillCatalog.ReadOutcome.Ok)
            {
                failed = new SkillCatalog.ReadResult(SkillCatalog.ReadOutcome.Unparseable, "", false, CustomCommandText.UnreadSkillFrontmatter);
            }

            return null;
        }

        string folded = CustomCommandFile.CleanBody(failed.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'));
        bool mayReadDifferently = !string.Equals(CustomCommandTemplate.Unescape(folded), folded, StringComparison.Ordinal);
        return new SkillAsCommand(frontmatter.Description, folded, SkillFrontmatter.KeysOf(frontmatter.OtherLines), mayReadDifferently,
            CustomCommandTemplate.LivePlaceholders(folded, []));
    }

    /// <summary>
    /// <paramref name="commandFile"/> read afresh: its length checked first (<see cref="CustomCommandFile.MaxBytes"/>, as the scan does), then
    /// <see cref="CustomCommandFile.Read"/>. Null with <paramref name="refusal"/> <see cref="CustomCommandEditOutcome.Missing"/> (gone),
    /// <see cref="CustomCommandEditOutcome.TooLarge"/> or <see cref="CustomCommandEditOutcome.Failed"/> (<paramref name="detail"/> says why).
    /// </summary>
    public static CommandAsSkill? FromCommand(string commandFile, out CustomCommandEditOutcome refusal, out string detail)
    {
        ArgumentNullException.ThrowIfNull(commandFile);
        refusal = CustomCommandEditOutcome.Failed;
        detail = "";
        string text;
        try
        {
            var info = new FileInfo(commandFile);
            if (!info.Exists)
            {
                refusal = CustomCommandEditOutcome.Missing;
                return null;
            }

            if (info.Length > CustomCommandFile.MaxBytes)
            {
                refusal = CustomCommandEditOutcome.TooLarge;
                return null;
            }

            text = File.ReadAllText(commandFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            detail = ex.Message;
            return null;
        }

        // Unescaped once, with the declared names (2026-11-29, #19 and #27): the instructions and the fallback description both read as sent.
        var read = CustomCommandFile.Read(text);
        string unescaped = CustomCommandTemplate.Unescape(read.Body, read.Arguments);
        string description = SkillFrontmatter.Flatten(read.Description ?? CustomCommandFile.FallbackDescription(unescaped) ?? "");
        if (description.Length > SkillFrontmatter.MaxDescriptionLength)
        {
            description = Files.TextCut.Safe(description, SkillFrontmatter.MaxDescriptionLength).TrimEnd();
        }

        return new CommandAsSkill(description, unescaped, CustomCommandTemplate.LivePlaceholders(read.Body, read.Arguments),
            read.IgnoredKeys ?? [], read.FrontmatterWarning);
    }
}

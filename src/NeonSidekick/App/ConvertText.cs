using System.Globalization;
using NeonSidekick.CustomCommands;
using NeonSidekick.Files;
using NeonSidekick.Skills;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The words of <c>/skills</c>' and <c>/commands</c>' convert and clone (2026-11-28, Item #14 of the /usage cleanup, the user's idea and words): a
/// skill made a command or a command made a skill, the original kept (clone) or sent to the bin (convert, always asked). One home for both panes,
/// so the action reads the same both ways. Every bin mention is <see cref="FileText.RecycleBinName"/>, so a Mac reads "Trash". Pinned.
/// </summary>
public static class ConvertText
{
    /// <summary>The skill page's words: nine cells or fewer, so the row's description keeps the page's column (the user's pick).</summary>
    public const string ConvertWord = "convert";

    public const string CloneWord = "clone";

    /// <summary>The <c>/commands</c> page's words, in full (that page lists bare words).</summary>
    public const string ConvertToSkillWord = "convert to skill";

    public const string CloneAsSkillWord = "clone as skill";

    /// <summary>The command page's clone-as-prompt row (2026-11-30, the user's ask): its text alone becomes a prompt. Pinned.</summary>
    public const string CloneAsPromptWord = "clone as prompt";

    /// <summary>The clone-as-prompt question (2026-11-30, the user's pick: asked first, as the skill clone asks). Pinned.</summary>
    public static string CloneAsPromptQuestion(string word) => $"📣 Clone {word} as a prompt?";

    /// <summary>The clone-as-prompt done line, the prompt's number in <c>/prompts</c>. Pinned.</summary>
    public static string CommandClonedAsPromptNotice(string word, int number) => $"📣 {word} cloned as prompt {number.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>A command whose text is a prompt already: no error, nothing added. Pinned.</summary>
    public static string AlreadyAPromptNotice(string word, int number) => $"📣 {word}'s text is prompt {number.ToString(CultureInfo.InvariantCulture)} already";

    /// <summary>The clone-as-prompt caption's placeholder note (2026-11-30, the user confirmed: a prompt is sent as typed, so nothing fills them). Pinned.</summary>
    public static string PromptPlaceholdersNote(IReadOnlyList<string> placeholders) =>
        placeholders.Count == 1
            ? $"Its {placeholders[0]} placeholder stays as written in the prompt."
            : $"Its {string.Join(", ", placeholders)} placeholders stay as written in the prompt.";

    /// <summary>A command with no text to clone as a prompt. Pinned.</summary>
    public static string BlankPromptError(string word) => $"{word} has no text to make a prompt of";

    /// <summary>The skill page's convert row: the word padded to nine, what it does dim; <paramref name="bin"/> false while deletes go for good.</summary>
    public static string SkillConvertRow(bool bin) => Markup.Escape(ConvertWord.PadRight(9))
        + Theme.DimMarkup(bin ? "make it a /command; the skill goes to the " + FileText.RecycleBinName : "make it a /command; the skill is deleted");

    /// <summary>
    /// The command page's convert, clone and clone-as-prompt lines, dim after the word (2026-12-08, the user's ask: descriptions on <c>/commands</c>'
    /// pages, as the skill page has them); <paramref name="bin"/> false while deletes go for good. Pinned.
    /// </summary>
    public static string CommandConvertDoes(bool bin) => bin ? "make it a skill; the command goes to the " + FileText.RecycleBinName : "make it a skill; the command is deleted";

    public const string CommandCloneDoes = "clone it as a skill; the command stays";

    public const string CommandCloneAsPromptDoes = "add its text to /prompts; the command stays";

    /// <summary>The skill page's clone row (the user's wording: the row's word, not "copy", which the row above uses for another profile).</summary>
    public static string SkillCloneRow => Markup.Escape(CloneWord.PadRight(9)) + Theme.DimMarkup("clone it as a /command; the skill stays");

    /// <summary>The project page's clone row, padded to its sixteen.</summary>
    public static string ProjectCloneRow => Markup.Escape(CloneWord.PadRight(16)) + Theme.DimMarkup("clone it as a /command in the profile's commands");

    public static string CloneSkillQuestion(string skill, string word) => $"Clone skill '{skill}' as {word}?";

    public static string ConvertSkillQuestion(string skill, string word) => $"Convert skill '{skill}' to {word}?";

    public static string CloneCommandQuestion(string word, string skill) => $"Clone {word} as skill '{skill}'?";

    public static string ConvertCommandQuestion(string word, string skill) => $"Convert {word} to skill '{skill}'?";

    /// <summary>The count as the caption says it: <c>3</c>, or <c>50 or more</c> when the list was cut.</summary>
    private static string Count(int count, bool more) => count.ToString(CultureInfo.InvariantCulture) + (more ? " or more" : "");

    private static string Files(int count, bool more) => Count(count, more) + (count == 1 && !more ? " supporting file" : " supporting files");

    /// <summary>A convert refused before any question: the supporting files would be lost (the user's pick; reworded 2026-11-29, #22).</summary>
    public static string ConvertLosesFilesError(string skill, int count, bool more) => $"Convert would lose the {Files(count, more)} of skill '{skill}'; clone it instead.";

    /// <summary>A convert refused because the skill's folder couldn't be listed (2026-11-29, the review of 48472034's #11): what it holds is unknown.</summary>
    public static string UnlistedFilesError(string skill, string detail) => $"Could not list the files of skill '{skill}' ({detail}); clone it instead.";

    /// <summary>A command whose frontmatter didn't read (#51): a convert would lose it, so only clone.</summary>
    public static string FrontmatterConvertError(string word) => $"{word}'s frontmatter didn't read, so a convert would lose it; clone it instead.";

    /// <summary>The clone question's caption for such a command (#51): its own warning, which says what the clone carries.</summary>
    public static string FrontmatterWarningNote(string warning) => $"Its {warning}.";

    /// <summary>The clone question's caption note: what stays behind.</summary>
    public static string SupportingFilesNote(int count, bool more) => $"Clone copies SKILL.md alone; its {Files(count, more)} stay with the skill.";

    /// <summary>A skill's frontmatter keys a command has no place for.</summary>
    public static string FrontmatterKeysNote(IReadOnlyList<string> keys) => $"Its frontmatter's {string.Join(", ", keys)} {(keys.Count == 1 ? "isn't" : "aren't")} carried over.";

    /// <summary>A command's Claude Code keys a skill would start to act on (<see cref="CustomCommandFile.RestrictingKeys"/>).</summary>
    public static string CommandKeysNote(IReadOnlyList<string> keys) => $"Its {string.Join(", ", keys)} {(keys.Count == 1 ? "isn't" : "aren't")} carried over.";

    /// <summary>A command's live placeholders: a skill takes no arguments, so they show as written.</summary>
    public static string PlaceholdersNote(IReadOnlyList<string> placeholders) =>
        $"Its {string.Join(", ", placeholders)} {(placeholders.Count == 1 ? "placeholder" : "placeholders")} will show as written in the skill.";

    /// <summary>A skill's placeholders made a command's (2026-11-29, #60, the user's call: kept live): filled with what is typed after the command.</summary>
    public static string FilledPlaceholdersNote(IReadOnlyList<string> placeholders, string word) =>
        $"Its {string.Join(", ", placeholders)} {(placeholders.Count == 1 ? "placeholder" : "placeholders")} will be filled with what you type after {word}.";

    /// <summary>
    /// The convert question's caption when the original goes for good: <paramref name="why"/> when the bin can't take it (2026-11-29, #34 and
    /// #36: the probe's reason), else <c>File › Delete to Recycle bin</c> off.
    /// </summary>
    private static string ForGoodNote(string noun, string? why) =>
        $"The {noun} is deleted for good ({why ?? SettingsMenu.QualifiedName(SettingsField.FileDeletesToRecycleBin) + " is off"}).";

    public static string SkillForGoodNote(string? why = null) => ForGoodNote("skill", why);

    public static string CommandForGoodNote(string? why = null) => ForGoodNote("command", why);

    /// <summary>The convert question's caption for a skill folder that is a link (2026-11-29, #63): only the link goes, never what it points at.</summary>
    public const string LinkOnlyNote = "The skill's folder is a link: only the link is removed, never what it points at.";

    /// <summary>How the original went: the bin, or for good.</summary>
    private static string Gone(DeleteWay way) => way switch
    {
        DeleteWay.Recycled => "to the " + FileText.RecycleBinName,
        DeleteWay.DeletedNoBin => "deleted (" + FileText.RecycleNoBinHere + ")",   // 2026-11-29, #21: never "bin" on a Mac
        _ => "deleted for good",
    };

    public static string SkillClonedNotice(string skill, string word) => $"({NoticeGlyphs.Skill}cloned: {skill} → {word})";

    /// <summary>A convert's notice: how the skill went, or for a linked folder (#63) that only the link was removed.</summary>
    public static string SkillConvertedNotice(string skill, string word, DeleteWay way, bool link = false) =>
        $"({NoticeGlyphs.Skill}converted: {skill} → {word}, {(link ? "only the skill's link removed" : "the skill " + Gone(way))})";

    public static string CommandClonedNotice(string word, string skill, SkillScope scope) => $"{CustomCommandText.Glyph} {word} cloned as skill '{skill}' ({SkillScopes.Name(scope)})";

    public static string CommandConvertedNotice(string word, string skill, SkillScope scope, DeleteWay way) =>
        $"{CustomCommandText.Glyph} {word} converted to skill '{skill}' ({SkillScopes.Name(scope)}), the file {Gone(way)}";

    /// <summary>The new item written, the original's delete refused after it: both are kept, nothing rolled back.</summary>
    public static string OriginalKeptError(string written, string reason) => $"{written} written; the original couldn't be deleted: {reason}.";

    /// <summary>A convert refused before its question, since the skill couldn't be deleted after it (2026-11-29, #20): nothing written.</summary>
    public static string ConvertRefusedError(string skill, string reason) => $"Could not convert skill '{skill}': {reason}; clone it instead.";

    /// <summary>The new item written, and a No to the for-good question a late no-bin asked (#36): both are kept.</summary>
    public static string OriginalKeptNotice(string written) => $"{written} written; the original is kept.";

    /// <summary>The skill a command made, as the lines name it (2026-11-29, #24).</summary>
    public static string SkillWritten(string name) => $"Skill '{name}'";

    /// <summary>Why a converted skill's delete was refused, in plain words for <see cref="OriginalKeptError"/> (#24).</summary>
    public static string SkillKeptReason(SkillEditResult gone)
    {
        ArgumentNullException.ThrowIfNull(gone);
        return gone.Outcome switch
        {
            SkillEditOutcome.Locked => "it is locked",
            SkillEditOutcome.Missing => "its folder is gone",
            SkillEditOutcome.GlobalOff => "global skills are off for this profile",
            SkillEditOutcome.ExternalReadOnly => "it is read only here",
            _ => gone.Detail,
        };
    }

    /// <summary>Why a converted command's delete was refused, in plain words for <see cref="OriginalKeptError"/> (#24).</summary>
    public static string CommandKeptReason(CustomCommandEditResult gone)
    {
        ArgumentNullException.ThrowIfNull(gone);
        return gone.Outcome switch
        {
            CustomCommandEditOutcome.Missing => "its file is gone",
            CustomCommandEditOutcome.Linked => "its file or a folder on the way is a link",
            _ => gone.Detail,
        };
    }

    /// <summary>A project skill's clone refused because it changed since it was trusted (2026-11-29, #17): only what you trusted is cloned.</summary>
    public static string ProjectCloneChangedError(string name) =>
        $"Could not clone skill '{name}': it changed since you trusted it; review it in /skills › project first";

    /// <summary>A skill written while <c>Agent skills</c> is off (the user's call: still offered on <c>/commands</c>).</summary>
    public static string SkillsOffNote => $"{SettingsMenu.FieldName(SettingsField.AgentSkills)} is off, so the model isn't offered it until you turn it on.";

    public static string UnreadableSkillError(string skill, string problem) => $"Could not read skill '{skill}': {problem}";

    public static string BlankCommandError(string word) => $"{word} has no text to make a skill of";

    public static string TooLongCommandError(string word) =>
        string.Create(CultureInfo.InvariantCulture, $"{word} is over {SkillEditor.MaxInstructionChars:N0} characters, more than a skill holds");

    public static string NoDescriptionError(string word) => $"{word} has no description or first line to describe the skill";

    /// <summary>
    /// Command → skill's where page (2026-11-30, the user's ask: choose profile or global instead of a refusal): the command page's title, then
    /// <c>› where</c>. Pinned.
    /// </summary>
    public static string SkillWhereTitle(string word) => CustomCommandText.PageTitle(word) + " › where";

    /// <summary>Skill → command's where page (2026-11-30, the same rule the other way): the skill page's title, then <c>› where</c>. Pinned.</summary>
    public static string CommandWhereTitle(string skill) => SkillsMenu.ScopeTitle(skill) + " › where";

    /// <summary>Global skills switched off between the where page and the write (2026-11-30): nothing written. Pinned.</summary>
    public const string GlobalSkillsOffNowError = "Global skills went off for this profile; pick the profile instead";

    /// <summary>
    /// A convert that narrows (2026-11-30): a global source made a profile one goes from every profile, while what's made reaches this profile
    /// alone; on the question's caption. <paramref name="made"/> is <c>skill</c> or <c>command</c>. Pinned.
    /// </summary>
    public static string NarrowerNote(string made) =>
        $"The global {(made == "skill" ? "command" : "skill")} goes for every profile; the {made} is this profile's only.";

    /// <summary>The proposed skill name is taken: the in-row prompt asks for another.</summary>
    public static string SkillNameTakenError(string skill, SkillScope scope) => $"A skill named '{skill}' is already in the {SkillScopes.Name(scope)} skills; type another name";

    public const string SkillBadNameError = "A skill name is letters, digits and hyphens; type another name";

    public static string SkillWriteFailedError(string detail) => $"Could not write the skill: {detail}";
}

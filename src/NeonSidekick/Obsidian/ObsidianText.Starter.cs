namespace NeonSidekick.Obsidian;

/// <summary><c>/vault init</c>'s words (2026-12-18, the user's design).</summary>
public static partial class ObsidianText
{
    /// <summary>The word after <c>/vault</c>; a folder so named is <c>/vault ./init</c>. Pinned.</summary>
    public const string InitSubWord = "init";

    public const string InitWord = "/vault " + InitSubWord;

    /// <summary>The argument list's note beside <see cref="InitSubWord"/>.</summary>
    public const string InitNote = "add the starter README, templates and folders the vault lacks";

    public const string InitNotHeadlessError = InitWord + " is part of the interactive screen: it asks before it writes.";
    public const string InitNoPaneError = InitWord + " asks before it writes, and there is no pane to ask on here.";

    public const string StarterTitle = InitWord + " › starter files";
    public const string StarterKeys = "w / v / c = pick · Enter = choose · Esc = cancel";
    public const string StarterWriteRow = "Write";
    public const string StarterViewRow = "View";
    public const string StarterCancelRow = "Cancel";
    public const string StarterEmptyFolder = "(an empty folder)";

    /// <summary>The pane's caption and the page card's lines: the vault, what is made, what stays, the notes.</summary>
    public static IReadOnlyList<string> StarterCaption(StarterPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var lines = new List<string> { "Vault: " + plan.Root, "Creates: " + Names(plan.Missing.Select(i => i.Label)) };
        if (plan.Kept.Count > 0)
        {
            lines.Add("Keeps as they are: " + Names(plan.Kept.Select(i => i.Label)));
        }

        lines.AddRange(plan.Notes);
        return lines;
    }

    public const string StarterReadmeKept = "The vault's own README.md is kept; it may not describe what is added.";

    /// <summary>The daily notes go elsewhere: <c>Daily Notes/</c> isn't made; a new README would still name it.</summary>
    public static string StarterOtherDailyFolder(string source, string folder, bool newReadme) =>
        $"Daily Notes/ isn't made: Obsidian's {source} settings use {(folder.Length == 0 ? "the vault's top folder" : folder + "/")}."
        + (newReadme ? " The new README.md says Daily Notes, so change one of the two." : "");

    /// <summary>The daily notes are at the vault's top and no settings say otherwise (2026-12-19): the file that would move the next one isn't made.</summary>
    public static string StarterDailyAtTop(bool newReadme) =>
        $"Daily Notes/ and {StarterVault.DailyConfig} aren't made: the vault's daily notes are in its top folder."
        + (newReadme ? " The new README.md says Daily Notes, so change one of the two." : "");

    public static string StarterOtherFormat(string source, string format) =>
        $"Obsidian's {source} settings name daily notes {format}; the new README.md says {DailyNotes.DefaultFormat}, so change one of the two.";

    public static string StarterOtherTemplate(string source, string template) =>
        $"Obsidian's {source} settings use the template {template}: the new {StarterVault.DailyTemplate} isn't used until they point to it.";

    public static string StarterTemplateUnused(string source) =>
        $"Obsidian's {source} settings name no template: the new {StarterVault.DailyTemplate} isn't used until they point to it.";

    public static string StarterOutside(string label) => $"{label} isn't made: its folder leads out of the vault through a link.";

    public static string StarterNothingMissing(string root) => $"(💎 nothing to add: {root} has every starter file and folder it can use)";

    public static string StarterWrote(StarterWrite wrote)
    {
        ArgumentNullException.ThrowIfNull(wrote);
        string kept = wrote.Kept.Count > 0 ? "; kept " + Names(wrote.Kept) + ", there since the question" : "";
        return wrote.Created.Count > 0 ? "(💎 created " + Names(wrote.Created) + kept + ")" : "(💎 nothing created" + kept + ")";
    }

    public const string StarterCanceled = "(💎 " + InitWord + " canceled; nothing written)";

    /// <summary>A failed write, what it made taken back; <paramref name="left"/> names what would not go.</summary>
    public static string StarterFailed(string label, string reason, IReadOnlyList<string> left)
    {
        ArgumentNullException.ThrowIfNull(left);
        return $"{InitWord} could not write {label} ({reason.TrimEnd('.')}); "
            + (left.Count == 0 ? "what it had created is removed again." : "it could not remove " + Names(left) + " again.");
    }

    private static string Names(IEnumerable<string> labels) => string.Join(", ", labels);
}

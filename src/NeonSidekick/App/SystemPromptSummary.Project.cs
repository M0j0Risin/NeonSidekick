using System.Globalization;
using NeonSidekick.Llm;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

/// <summary>
/// What the Project tab reads (2026-11-28, Item #18 of the /usage cleanup): the prompt's facts (the notes, the two switches), the working folder,
/// the path of the file in play and, from the same read (review 11, pass 4), how long it was before <see cref="ProjectFile.MaxLength"/> cut it
/// (<see cref="PromptFile.TruncatedFrom"/>, null when it wasn't), and the later names of <see cref="ProjectFile.FileNames"/> also in the folder,
/// which aren't read.
/// </summary>
public sealed record ProjectTabFacts(SystemPromptFacts Prompt, string Folder, string Path, int? CutFrom, IReadOnlyList<string> Others);

// ── The Project tab (2026-11-28, Item #18 of the /usage cleanup, the user's ask: the project notes get a tab of their own, as Skills and Memory did) ──

public static partial class SystemPromptSummary
{
    /// <summary>The tab's title. Pinned.</summary>
    public const string ProjectTabTitle = "Project";

    /// <summary>With skills and the project file on and no notes file in the folder. Pinned.</summary>
    public static string NoProjectNotesLine(string folder) =>
        "No " + ProjectFile.PrimaryFileName + ", " + ProjectFile.SecondaryFileName + " or " + ProjectFile.TertiaryFileName + " in " + folder + ". /project-init drafts one.";

    /// <summary>The notes were cut at <see cref="ProjectFile.MaxLength"/>. Pinned.</summary>
    public static string ProjectCutLine(int length) =>
        string.Create(CultureInfo.InvariantCulture, $"Cut at {ProjectFile.MaxLength:N0} characters; the file has {length:N0}.");

    /// <summary>The folder's other notes files, which aren't read: <c>CLAUDE.md is here too; only NEON.md is read.</c> Pinned.</summary>
    public static string ProjectOthersLine(IReadOnlyList<string> others, string read) =>
        (others.Count == 1 ? others[0] + " is" : string.Join(", ", others.Take(others.Count - 1)) + " and " + others[^1] + " are") + " here too; only " + read + " is read.";

    /// <summary>The prompt's Project notes section: its status and body, as the Prompt tab showed it until this tab.</summary>
    private static SystemPromptSection ProjectSection(ProjectTabFacts facts) => PromptSections(facts.Prompt).First(s => s.Label == ProjectNotesLabel);

    /// <summary>The heading's note: the section's status, and its tokens while it sends notes.</summary>
    internal static string ProjectHeadingNote(ProjectTabFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var section = ProjectSection(facts);
        return section.Body.Length > 0 ? section.Status + " · " + Tokens(section.Body.Length / ConversationCompactor.CharsPerToken) + " tokens" : section.Status;
    }

    /// <summary>The dim lines under the heading, only those that apply: the path, the cut, the other files; or the none line; nothing while off.</summary>
    private static List<string> ProjectDimLines(ProjectTabFacts facts)
    {
        var lines = new List<string>();
        if (!facts.Prompt.SkillsEnabled || !facts.Prompt.ProjectFile)
        {
            return lines;
        }

        if (facts.Prompt.Project is not { } project)
        {
            lines.Add(NoProjectNotesLine(facts.Folder));
            return lines;
        }

        lines.Add(facts.Path);
        if (facts.CutFrom is { } length)
        {
            lines.Add(ProjectCutLine(length));
        }

        if (facts.Others.Count > 0)
        {
            lines.Add(ProjectOthersLine(facts.Others, project.FileName));
        }

        return lines;
    }

    /// <summary>The Project tab: the heading (<see cref="ProjectHeadingNote"/>), the dim lines, then the section's text as the prompt carries it. Read-only.</summary>
    public static IRenderable ProjectTab(ProjectTabFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var rows = new List<IRenderable> { new SectionRule(SectionRule.Markup(ProjectNotesLabel, note: ProjectHeadingNote(facts))) };
        foreach (string line in ProjectDimLines(facts))
        {
            rows.Add(new Indented(new Text(line, Theme.DimText), BodyIndent));
        }

        string body = ProjectSection(facts).Body;
        if (body.Length > 0)
        {
            rows.Add(new Text(" "));
            rows.Add(new Indented(new Text(body, Theme.Body), BodyIndent));
        }

        return new Rows(rows);
    }

    /// <summary>The Project tab as plain lines, for a console without the pane: the heading, the dim lines, then the body indented.</summary>
    public static IEnumerable<string> ProjectLines(ProjectTabFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        yield return new SystemPromptSection(ProjectNotesLabel, ProjectHeadingNote(facts), "").Heading;
        foreach (string line in ProjectDimLines(facts))
        {
            yield return "  " + line;
        }

        foreach (string line in ProjectSection(facts).Body.Split('\n').Where(_ => ProjectSection(facts).Body.Length > 0))
        {
            yield return "  " + line;
        }
    }
}

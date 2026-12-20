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
/// which aren't read. <see cref="Present"/> (2026-11-29, the review of 48472034's #25): the file at <see cref="Path"/> exists, so no notes read
/// means a blank or unreadable file, not a missing one.
/// </summary>
public sealed record ProjectTabFacts(SystemPromptFacts Prompt, string Folder, string Path, int? CutFrom, IReadOnlyList<string> Others, bool Present = false);

// ── The Project tab (2026-11-28, Item #18 of the /usage cleanup, the user's ask: the project notes get a tab of their own, as Skills and Memory did) ──

public static partial class SystemPromptSummary
{
    /// <summary>The tab's title. Pinned.</summary>
    public const string ProjectTabTitle = "Project";

    /// <summary>With skills and the project file on and no notes file in the folder. Pinned.</summary>
    public static string NoProjectNotesLine(string folder) =>
        "No " + ProjectFile.PrimaryFileName + ", " + ProjectFile.SecondaryFileName + " or " + ProjectFile.TertiaryFileName + " in " + folder + ". /code init drafts one.";

    /// <summary>The notes were cut at <see cref="ProjectFile.MaxLength"/>. Pinned.</summary>
    public static string ProjectCutLine(int length) =>
        string.Create(CultureInfo.InvariantCulture, $"Cut at {ProjectFile.MaxLength:N0} characters; the file has {length:N0}.");

    /// <summary>The notes file is there but nothing was read from it (#25): <c>NEON.md is blank or can't be read; nothing is sent.</c> Pinned.</summary>
    public static string ProjectBlankLine(string fileName) => fileName + " is blank or can't be read; nothing is sent.";

    /// <summary>The heading's note for <see cref="ProjectBlankLine"/>'s case, in place of the section's "not in the working directory". Pinned.</summary>
    public static string ProjectBlankNote(string fileName) => "none (" + fileName + " is blank or can't be read)";

    /// <summary>The folder's other notes files, which aren't read: <c>CLAUDE.md is here too; only NEON.md is read.</c> Pinned.</summary>
    public static string ProjectOthersLine(IReadOnlyList<string> others, string read) =>
        (others.Count == 1 ? others[0] + " is" : string.Join(", ", others.Take(others.Count - 1)) + " and " + others[^1] + " are") + " here too; only " + read + " is read.";

    /// <summary>The prompt's Project notes section: its status and body, as the Prompt tab showed it until this tab.</summary>
    private static SystemPromptSection ProjectSection(ProjectTabFacts facts) => PromptSections(facts.Prompt).First(s => s.Label == ProjectNotesLabel);

    /// <summary>On with no file here: the line under the heading says so and names the folder, so the tab's rule doesn't (2026-12-20).</summary>
    private static bool NoProjectFile(ProjectTabFacts facts) => facts.Prompt.ProjectFile && facts.Prompt.Project is null && !facts.Present;

    /// <summary>Whether the file is there and on, yet nothing was read from it (#25): blank, or unreadable.</summary>
    private static bool ProjectBlank(ProjectTabFacts facts) =>
        facts.Present && facts.Prompt.ProjectFile && facts.Prompt.Project is null;

    /// <summary>
    /// The heading's note: the section's status, and its tokens while it sends notes; a blank file's own note (#25). The section is read once
    /// by the caller (2026-11-29, the review of 48472034's #14: each read builds every section).
    /// </summary>
    internal static string ProjectHeadingNote(ProjectTabFacts facts, SystemPromptSection section)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(section);
        if (ProjectBlank(facts))
        {
            return ProjectBlankNote(System.IO.Path.GetFileName(facts.Path));
        }

        return section.Body.Length > 0 ? section.Status + " · " + Tokens(section.Body.Length / ConversationCompactor.CharsPerToken) + " tokens" : section.Status;
    }

    /// <summary>The dim lines under the heading, only those that apply: the path, the cut, the other files; or the none line; nothing while off.</summary>
    private static List<string> ProjectDimLines(ProjectTabFacts facts)
    {
        var lines = new List<string>();
        if (!facts.Prompt.ProjectFile)
        {
            return lines;
        }

        string read;
        if (facts.Prompt.Project is { } project)
        {
            read = project.FileName;
            lines.Add(facts.Path);
            if (facts.CutFrom is { } length)
            {
                lines.Add(ProjectCutLine(length));
            }
        }
        else if (facts.Present)
        {
            read = System.IO.Path.GetFileName(facts.Path);
            lines.Add(facts.Path);
            lines.Add(ProjectBlankLine(read));
        }
        else
        {
            lines.Add(NoProjectNotesLine(facts.Folder));
            return lines;
        }

        if (facts.Others.Count > 0)
        {
            lines.Add(ProjectOthersLine(facts.Others, read));
        }

        return lines;
    }

    /// <summary>
    /// The Project tab: the heading (<see cref="ProjectHeadingNote"/>), the dim lines, then the section's text as the prompt carries it,
    /// rendered as Markdown since 2026-11-29 (<see cref="Body"/>). Read-only.
    /// </summary>
    public static IRenderable ProjectTab(ProjectTabFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var section = ProjectSection(facts);
        var rows = new List<IRenderable> { new SectionRule(SectionRule.Markup(ProjectNotesLabel, note: NoProjectFile(facts) ? null : ProjectHeadingNote(facts, section))) };
        foreach (string line in ProjectDimLines(facts))
        {
            rows.Add(new Indented(new Text(line, Theme.DimText), BodyIndent));
        }

        string body = section.Body;
        if (body.Length > 0)
        {
            rows.Add(new Text(" "));
            rows.Add(new Indented(Body(body), BodyIndent));
        }

        return new Rows(rows);
    }

    /// <summary>The Project tab as plain lines, for a console without the pane: the heading, the dim lines, then the body indented.</summary>
    public static IEnumerable<string> ProjectLines(ProjectTabFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var section = ProjectSection(facts);
        yield return new SystemPromptSection(ProjectNotesLabel, ProjectHeadingNote(facts, section), "").Heading;
        foreach (string line in ProjectDimLines(facts))
        {
            yield return "  " + line;
        }

        if (section.Body.Length == 0)
        {
            yield break;
        }

        foreach (string line in section.Body.Split('\n'))
        {
            yield return "  " + line;
        }
    }
}

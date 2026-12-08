using NeonSidekick.Files;
using NeonSidekick.Skills;
using NeonSidekick.UI;
using NeonSidekick.UI.Markdown;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

/// <summary>
/// A skill's view (2026-12-08, the user's ask and picks): the first act on a skill's page, read-only in the info pane through the view seam. Its
/// tabs: Rendered (the <c>SKILL.md</c> drawn by <see cref="SkillView"/>), Source (its exact text) and Files (the bundled files: a list, then the
/// first <see cref="SkillsText.MaxViewedFiles"/> text files each on a sub-tab). Everything is read in one <see cref="Task.Run"/> before the pane
/// shows, as the trust question reads, so no tab reads a file on the screen thread; a repo's skill lists and reads only its listed files, never
/// one reached through a link (<see cref="SkillCatalog.ProjectResources"/>).
/// </summary>
internal sealed partial class SkillsMenu
{
    // The view, the page shown again after it by the caller. Nothing without the seam.
    private async Task ViewSkillAsync(Skill skill, CancellationToken cancellationToken)
    {
        if (_view is not { } view)
        {
            return;
        }

        var tabs = await Task.Run(() => ViewTabs(skill), cancellationToken).ConfigureAwait(false);
        await view(SkillsText.ViewLabel(skill.Name), tabs, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <paramref name="skill"/>'s view tabs, read now: Rendered and Source, or Source alone when the front matter can't be read (as the trust View),
    /// or one plain tab saying the <c>SKILL.md</c> couldn't be read; then Files when the skill bundles any. Reads files; never throws on a file failure.
    /// </summary>
    public static IReadOnlyList<InfoTab> ViewTabs(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        var tabs = new List<InfoTab>();
        if (SkillCatalog.ReadSource(skill) is not { } text)
        {
            tabs.Add(new InfoTab(SkillsText.ViewLabel(skill.Name), () => new Text(SkillsText.ViewUnreadableText)));
        }
        else
        {
            var source = new Text(text);
            if (SkillView.Of(text, skill.ClaudeRules, skill.FolderName) is { } rendered)
            {
                tabs.Add(new InfoTab(SkillsText.RenderedTab, () => rendered));
            }

            tabs.Add(new InfoTab(SkillsText.SourceTab, () => source));
        }

        if (FilesTab(skill) is { } files)
        {
            tabs.Add(files);
        }

        return tabs;
    }

    /// <summary>
    /// The Files tab, or null when the skill bundles nothing: a list sub-tab (each path, its size, why it has no sub-tab of its own), then a sub-tab
    /// per text file <see cref="SkillCatalog.ReadResource"/> reads, up to <see cref="SkillsText.MaxViewedFiles"/>, titled by the file's name. A
    /// <c>.md</c> one is drawn as markdown (links as <c>text (url)</c>, HTML off) unless it holds link-definition lines, which a rendering would hide
    /// and it has no Source tab to show: then its exact text. A cut file says so over its text.
    /// </summary>
    private static InfoTab? FilesTab(Skill skill)
    {
        var files = SkillCatalog.Resources(skill, out bool more);
        if (files.Count == 0)
        {
            return null;
        }

        var listed = new List<IRenderable>(files.Count + 1);
        var subs = new List<InfoTab>();
        foreach (string relative in files)
        {
            string? note = null;
            if (subs.Count >= SkillsText.MaxViewedFiles)
            {
                note = SkillsText.ViewFilePastNote;
            }
            else
            {
                var read = SkillCatalog.ReadResource(skill, relative);
                switch (read.Outcome)
                {
                    case SkillCatalog.ReadOutcome.Ok:
                        subs.Add(FileTab(relative, read));
                        break;
                    case SkillCatalog.ReadOutcome.NotText:
                        note = SkillsText.ViewFileBinaryNote;
                        break;
                    case SkillCatalog.ReadOutcome.TooBig:
                        note = SkillsText.ViewFileTooBigNote;
                        break;
                    default:
                        note = SkillsText.ViewFileUnreadNote;
                        break;
                }
            }

            listed.Add(new Markup(SkillsText.ViewFileRow(relative, SizeOf(skill, relative), note)));
        }

        if (more)
        {
            listed.Add(new Markup(Theme.DimMarkup(SkillsText.ViewFilesMore)));
        }

        var list = new Rows(listed);
        subs.Insert(0, new InfoTab(SkillsText.FileListTab, () => list));
        return InfoTab.Group(SkillsText.FilesTab, subs);
    }

    // One bundled file's sub-tab: a .md drawn unless it hides lines; any other file as its text; a cut one says so first.
    private static InfoTab FileTab(string relative, SkillCatalog.ReadResult read)
    {
        string text = read.Text;
        IRenderable body = relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && MarkdigParser.LinkDefinitionCount(text) == 0
            ? MarkdownView.Of(text)
            : new Text(text);
        IRenderable content = read.Truncated
            ? new Rows(new Markup(Theme.DimMarkup(SkillsText.ViewFileCutNote(SkillCatalog.MaxResourceChars))), new Text(""), body)
            : body;
        return new InfoTab(Path.GetFileName(relative), () => content);
    }

    // A listed file's size ("1.2 KB"), or null when it can't be read; the list never follows a repo's link, so this reaches no file outside.
    private static string? SizeOf(Skill skill, string relative)
    {
        try
        {
            return FileText.Size(new FileInfo(Path.Combine(skill.Directory, relative)).Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Skills;
using NeonSidekick.UI;
using NeonSidekick.UI.Markdown;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// A skill's view (2026-12-08, the user's ask and picks): the first act after the rule on every skill's page, read-only in the info pane with
/// Rendered, Source and Files, the page again after it with the cursor on view.
/// </summary>
public partial class SkillsMenuTests
{
    private static string Draw(IRenderable renderable)
    {
        var console = new TestConsole();
        console.Profile.Width = 120;
        console.Write(renderable);
        return console.Output.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private string SkillFolder(SkillScope scope, string name) => Path.Combine(_roots.Of(scope), name);

    private Skill Scanned(string name)
    {
        _catalog.Scan(_external);
        return _catalog.All.Single(s => s.Name == name);
    }

    [Fact]
    public async Task View_IsTheFirstActAfterTheRule_ShowsRenderedSourceAndFiles_ThenThePageAgainOnView()
    {
        Put(SkillScope.Profile, "haiku", "Writes haiku.");
        string folder = SkillFolder(SkillScope.Profile, "haiku");
        File.WriteAllText(Path.Combine(folder, "notes.md"), "# Notes\n\nSee [the docs](https://example.com/docs).\n");
        File.WriteAllText(Path.Combine(folder, "refs.md"), "Read this.\n\n[hidden]: https://example.com/x\n");
        File.WriteAllText(Path.Combine(folder, "run.py"), "print('hi')\n");
        File.WriteAllBytes(Path.Combine(folder, "logo.bin"), [0, 1, 2, 0, 0, 3]);
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter,               // the page, on profile
            Keys.Down, Keys.Down,      // past global and the rule: view
            Keys.Enter,                // view
            Keys.Enter,                // the page again, still on view: view again
            Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(2, _viewedTabs.Count);
        Assert.Equal(SkillsText.ViewLabel("haiku"), _viewed[0]);
        var tabs = _viewedTabs[0];
        Assert.Equal([SkillsText.RenderedTab, SkillsText.SourceTab, SkillsText.FilesTab], tabs.Select(t => t.Title));
        Assert.Contains("Writes haiku.", Draw(tabs[0].Content()));
        Assert.Contains("name: haiku\ndescription: Writes haiku.", Draw(tabs[1].Content()));   // the exact text, front matter and all

        var files = tabs[2].SubTabs!;
        Assert.Equal([SkillsText.FileListTab, "notes.md", "refs.md", "run.py"], files.Select(t => t.Title));   // the binary has no sub-tab
        string list = Draw(files[0].Content());
        Assert.Contains("logo.bin  " + FileText.Size(6) + " · " + SkillsText.ViewFileBinaryNote, list);
        Assert.Contains("notes.md  " + FileText.Size(new FileInfo(Path.Combine(folder, "notes.md")).Length), list);
        Assert.IsType<MarkdownView>(files[1].Content());                       // a .md drawn
        Assert.Contains("the docs (https://example.com/docs)", Draw(files[1].Content()));
        Assert.Contains("[hidden]: https://example.com/x", Draw(files[2].Content()));   // a .md with a link definition: its exact text, nothing hidden
        Assert.Contains("print('hi')", Draw(files[3].Content()));

        Assert.Contains("▸ view     read its SKILL.md and its files", Output);
        Assert.Equal("view     [#9A8BB8]read its SKILL.md and its files[/]", SkillsMenu.ViewRow);
        pane.Dispose();
    }

    [Fact]
    public void View_ASkillWithNoFiles_HasNoFilesTab_AndAnUnreadableSkillMd_ShowsTheNote()
    {
        Put(SkillScope.Profile, "haiku", "Writes haiku.");
        var skill = Scanned("haiku");
        Assert.Equal([SkillsText.RenderedTab, SkillsText.SourceTab], SkillsMenu.ViewTabs(skill).Select(t => t.Title));

        File.Delete(skill.FilePath);
        var tab = Assert.Single(SkillsMenu.ViewTabs(skill));
        Assert.Equal(SkillsText.ViewLabel("haiku"), tab.Title);
        Assert.Contains(SkillsText.ViewUnreadableText, Draw(tab.Content()));
    }

    [Fact]
    public void View_AFrontMatterItCantRead_ShowsSourceAlone()
    {
        Put(SkillScope.Profile, "haiku", "Writes haiku.");
        var skill = Scanned("haiku");
        File.WriteAllText(skill.FilePath, "---\nname: haiku\nnot a pair\n---\nBody.\n");

        Assert.Equal([SkillsText.SourceTab], SkillsMenu.ViewTabs(skill).Select(t => t.Title));
    }

    [Fact]
    public void View_PastTheFirstTenTextFiles_TheRestAreListedOnly_AndACutFileSaysSo()
    {
        Put(SkillScope.Profile, "haiku", "Writes haiku.");
        string folder = SkillFolder(SkillScope.Profile, "haiku");
        for (int i = 0; i < 12; i++)
        {
            File.WriteAllText(Path.Combine(folder, $"f{i:D2}.txt"), "text " + i);
        }

        File.WriteAllText(Path.Combine(folder, "a-long.txt"), new string('x', SkillCatalog.MaxResourceChars + 10));
        var files = SkillsMenu.ViewTabs(Scanned("haiku"))[^1].SubTabs!;

        Assert.Equal(1 + SkillsText.MaxViewedFiles, files.Count);
        Assert.Contains(SkillsText.ViewFileCutNote(SkillCatalog.MaxResourceChars), Draw(files[1].Content()));   // a-long.txt sorts first
        Assert.Equal("(only its first 64,000 characters are shown)", SkillsText.ViewFileCutNote(SkillCatalog.MaxResourceChars));
        string list = Draw(files[0].Content());
        Assert.Contains("f11.txt", list);
        Assert.Contains(SkillsText.ViewFilePastNote, list);
    }

    [Fact]
    public async Task View_ALockedSkill_CanBeViewed()
    {
        Put(SkillScope.Profile, "haiku", "Writes haiku.");
        SkillLock.Set(SkillFolder(SkillScope.Profile, "haiku"), true, DateTimeOffset.UnixEpoch);
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Enter, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Single(_viewed);
        Assert.DoesNotContain(SkillRecordText.LockedNotice("haiku"), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task View_AnExternalSkillsPage_ViewFirst_ThenClone()
    {
        UseCommands();
        Put(SkillScope.External, "pdf", "Extracts PDF text.");
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter, Keys.Enter, Keys.Escape, Keys.Escape);   // its page, view, the page again, the list

        await menu.ShowAsync(CancellationToken.None);

        Assert.Single(_viewed);
        Assert.Contains("▸ view     read its SKILL.md and its files\n  clone    ", Output);
        Assert.DoesNotContain(SkillsMenu.ExternalReadOnlyNotice, Output);
        pane.Dispose();
    }

    /// <summary>
    /// <c>improve</c> (2027-01-01, the user's ask): on a skill the model may rewrite, just above edit; not on a locked, disabled, external or repo's one,
    /// nor while no turn would offer the tools.
    /// </summary>
    [Theory]
    [InlineData("profile", true)]
    [InlineData("global", true)]
    [InlineData("no tools", false)]
    [InlineData("locked", false)]
    [InlineData("disabled", false)]
    [InlineData("external", false)]
    [InlineData("project", false)]
    public async Task Improve_ShowsOnASkillTheModelMayRewrite(string which, bool shown)
    {
        _modelWrites = which != "no tools";
        if (which == "project")
        {
            string repo = UseRepo();
            PutProject(repo, "haiku", "Writes haiku.");
            TrustRepo(repo);
        }
        else
        {
            var scope = which switch { "global" => SkillScope.Global, "external" => SkillScope.External, _ => SkillScope.Profile };
            Put(scope, "haiku", "Writes haiku.");
            if (which == "locked")
            {
                SkillLock.Set(SkillFolder(scope, "haiku"), true, DateTimeOffset.UnixEpoch);
            }
            else if (which == "disabled")
            {
                SkillDisable.Set(SkillFolder(scope, "haiku"), true, DateTimeOffset.UnixEpoch);
            }
        }

        var (menu, pane) = PaneMenu();
        if (which == "project")
        {
            Push(Keys.Right, Keys.Right, Keys.Right, Keys.Down);   // its tab, under untrust
        }

        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Null(await menu.ShowAsync(CancellationToken.None));

        Assert.Contains("read its SKILL.md and its files", Output);   // its page opened
        Assert.Equal(shown, Output.Contains("improve  " + SkillText.ImproveNote + "\n  edit     ", StringComparison.Ordinal));
        pane.Dispose();
    }

    [Fact]
    public async Task View_ARepoSkillsPage_ViewFirst_AndNoFileReachedThroughALink()
    {
        string repo = UseRepo();
        string deploy = PutProject(repo, "deploy", "Ships it.");
        File.WriteAllText(Path.Combine(deploy, "notes.md"), "Notes.\n");
        string outside = Path.Combine(_dir, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "a secret");
        string link = Path.Combine(deploy, "linked");
        if (OperatingSystem.IsWindows())
        {
            Junction.Make(link, outside);
        }
        else
        {
            Directory.CreateSymbolicLink(link, outside);
        }

        TrustRepo(repo);
        var (menu, pane) = PaneMenu();
        Push(Keys.Right, Keys.Right, Keys.Right, Keys.Down, Keys.Enter,   // deploy's page, under untrust: its cursor on view
            Keys.Enter, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        var files = Assert.Single(_viewedTabs)[^1].SubTabs!;
        string list = Draw(files[0].Content());
        Assert.Contains("notes.md", list);
        Assert.DoesNotContain("secret", list);
        Assert.Equal([SkillsText.FileListTab, "notes.md"], files.Select(t => t.Title));
        Assert.Contains("▸ " + Markup.Remove(SkillsText.ProjectViewRow) + "\n  " + Markup.Remove(SkillsText.ProjectEditRow), Output);
        pane.Dispose();
    }
}

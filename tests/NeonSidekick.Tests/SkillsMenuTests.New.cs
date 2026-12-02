using NeonSidekick.App;
using NeonSidekick.Skills;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The Offered tab's <c>new skill…</c> row (2026-11-30, Item #27, the user's ask): the form (name, then description), the where page on all,
/// the choice of an empty draft or the model's, the file written, the notice, the editor, and the cursor on the new skill.
/// </summary>
public partial class SkillsMenuTests
{
    private Func<bool>? _draftReady;
    private Func<string, string, CancellationToken, Task<SkillDraft>>? _draft;

    private string NewFile(SkillScope scope, string name) => Path.Combine(_roots.Of(scope), name, SkillCatalog.FileName);

    // The text typed into the pane's slot, then Enter.
    private void Type(string text)
    {
        _console.Input.PushText(text);
        Push(Keys.Enter);
    }

    [Fact]
    public void OfferedRows_StartWithNewSkill_OnAllProfileAndGlobal_NotOnExternal_NorWithSkillsOff()
    {
        Put(SkillScope.Profile, "haiku", "Writes haiku.");
        Put(SkillScope.External, "pdf", "Extracts PDF text.");
        var facts = Facts();
        var scopes = SkillsText.ScopeTabs(facts);
        var lists = SkillsMenu.OfferedRows(facts, "");
        for (int i = 0; i < scopes.Count; i++)
        {
            bool expected = scopes[i] is null or SkillScope.Profile or SkillScope.Global;
            Assert.Equal(expected, lists[i][0].Markup == Spectre.Console.Markup.Escape(SkillsText.NewSkillRow));
            Assert.Equal(expected, SkillsMenu.NewRowOn(facts, i));
        }

        var all = lists[0];
        Assert.Equal("", all[1].Markup);                                // the gap, then the heading
        Assert.True(all[2].Heading);
        Assert.Equal(3, SkillsMenu.FirstSkillRow(all));
        Assert.Equal(SkillsText.HeadingRows(all), new HashSet<int> { 2 });

        _enabled = false;
        var off = SkillsMenu.OfferedRows(Facts(), "");
        Assert.DoesNotContain(off[0], r => r.Markup == Spectre.Console.Markup.Escape(SkillsText.NewSkillRow));
        Assert.False(SkillsMenu.NewRowOn(Facts(), 0));
    }

    [Fact]
    public void OfferedRows_WithNoSkills_IsTheNewRow_OverThePanesNoneLine()
    {
        var rows = Assert.Single(SkillsMenu.OfferedRows(Facts(), ""));
        Assert.Equal(2, rows.Count);
        Assert.Equal(Spectre.Console.Markup.Escape(SkillsText.NewSkillRow), rows[0].Markup);
        Assert.Equal(Theme.DimMarkup(SkillsText.NoneNewLine), rows[1].Markup);
        Assert.False(SkillsText.IsPlaceholder(rows));
        Assert.Equal(0, SkillsMenu.FirstSkillRow(rows));
        Assert.Contains(SkillsText.NoneLine, SkillsText.LoadedLines(Facts()));   // the no-pane output keeps its own words
    }

    [Fact]
    public async Task NewSkill_OnAll_AsksWhere_SavesAnEmptyDraft_OpensTheEditor_AndTheCursorIsOnIt()
    {
        Put(SkillScope.Profile, "haiku", "Writes haiku.");
        var (menu, pane) = PaneMenu();
        Push(Keys.Up, Keys.Enter);              // new skill…, from the first skill where the pane opens
        Type("Code Review");                    // kebab-cased
        Type("Reviews code.");
        Push(Keys.Enter);                       // where: profile, the first row
        Push(Keys.Enter);                       // save empty draft
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        string file = NewFile(SkillScope.Profile, "code-review");
        Assert.True(File.Exists(file));
        string text = File.ReadAllText(file);
        Assert.Contains("name: code-review", text, StringComparison.Ordinal);
        Assert.Contains("description: Reviews code.", text, StringComparison.Ordinal);
        Assert.Equal("", text[(text.LastIndexOf("---", StringComparison.Ordinal) + 3)..].Trim());   // no body
        Assert.Equal([file], _opened);
        Assert.Contains(SkillsText.NewFormTitle, Output);
        Assert.Contains(SkillsText.NewWhereTitle("code-review"), Output);
        Assert.Contains(SkillsText.NewChoiceTitle("code-review"), Output);
        Assert.Contains(SkillsText.CreatedNotice("code-review", SkillScope.Profile, file)[..40], Output);   // the status line is cut at the pane's width
        Assert.StartsWith("(🎓 created skill code-review in the profile skills: ", SkillsText.CreatedNotice("code-review", SkillScope.Profile, file), StringComparison.Ordinal);
        Assert.Contains("▸ code-review", Output);
        Assert.Contains(SkillsText.NewFormCaption, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task NewSkill_OnTheProfileSubTab_AsksNoWhere()
    {
        Put(SkillScope.Profile, "haiku", "Writes haiku.");
        var (menu, pane) = PaneMenu();
        Push(Keys.Right, Keys.Up, Keys.Enter);   // the profile sub-tab opens on haiku (its start row); ↑ to new skill…
        Type("notes");
        Type("Takes notes.");
        Push(Keys.Enter);                             // save empty draft
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.True(File.Exists(NewFile(SkillScope.Profile, "notes")));
        Assert.DoesNotContain(SkillsText.NewWhereTitle("notes"), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task NewSkill_ATakenName_IsRefused_AndTheSlotComesBack_EscWritesNothing()
    {
        Put(SkillScope.Global, "haiku", "Writes haiku.");
        var (menu, pane) = PaneMenu();
        Push(Keys.Up, Keys.Enter);
        Type("haiku");                                // a global skill's name
        Push(Keys.Escape);                            // the slot again: Esc ends it
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(ConvertText.SkillNameTakenError("haiku", SkillScope.Global), Output);
        Assert.False(Exists(SkillScope.Profile, "haiku"));
        Assert.Empty(_opened);
        pane.Dispose();
    }

    [Fact]
    public async Task NewSkill_ATooLongDescription_IsRefused_EscGoesBackToTheName()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter);                             // no skills: the pane opens on new skill…
        Type("notes");
        Type(new string('a', 1025));
        Push(Keys.Escape, Keys.Escape, Keys.Escape);  // the description slot, back to the name, out

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SkillsText.DescriptionTooLongError(1025), Output);
        Assert.False(Directory.Exists(Path.Combine(_roots.Profile, "notes")));
        pane.Dispose();
    }

    [Fact]
    public async Task NewSkill_DraftWithTheModel_WritesTheDraft_FromTheNameAndDescriptionAlone()
    {
        (string Name, string Description)? asked = null;
        _draftReady = () => true;
        _draft = (name, description, _) =>
        {
            asked = (name, description);
            return Task.FromResult(new SkillDraft("Step 1. Read the diff.", null));
        };
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter);
        Type("code-review");
        Type("Reviews code.");
        Push(Keys.Enter);                             // where: profile
        Push(Keys.Down, Keys.Enter);                  // draft with the model
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(("code-review", "Reviews code."), asked);
        Assert.Contains("Step 1. Read the diff.", File.ReadAllText(NewFile(SkillScope.Profile, "code-review")), StringComparison.Ordinal);
        pane.Dispose();
    }

    [Fact]
    public async Task NewSkill_AFailedDraft_ComesBackToTheChoice_WithTheReason_NothingWritten()
    {
        _draftReady = () => true;
        _draft = (_, _, _) => Task.FromResult(new SkillDraft(null, SkillDraftText.NoDraft));
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter);
        Type("code-review");
        Type("Reviews code.");
        Push(Keys.Enter);                             // where: profile
        Push(Keys.Down, Keys.Enter);                  // draft with the model: none
        Push(Keys.Escape, Keys.Escape, Keys.Escape);  // the choice, the description, the name

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SkillDraftText.NoDraft, Output);
        Assert.False(Directory.Exists(Path.Combine(_roots.Profile, "code-review")));
        pane.Dispose();
    }

    [Fact]
    public async Task NewSkill_NoServer_TheDraftRowIsDim_AndSaysSo()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Enter);
        Type("code-review");
        Type("Reviews code.");
        Push(Keys.Enter);                             // where: profile
        Push(Keys.Down, Keys.Enter);                  // draft with the model: no server
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SkillsText.NotConnectedNote, Output);
        Assert.Contains(SkillsText.DraftNotConnectedError, Output);
        Assert.False(Directory.Exists(Path.Combine(_roots.Profile, "code-review")));
        pane.Dispose();
    }

    [Fact]
    public async Task NewSkill_UnderAReply_IsRefused()
    {
        Put(SkillScope.Profile, "haiku", "Writes haiku.");
        var (menu, pane) = PaneMenu();
        Push(Keys.Up, Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None, midTurn: true);

        Assert.Contains(SettingsMenu.NotWhileReplyRunsNotice, Output);
        Assert.DoesNotContain(SkillsText.NewFormTitle, Output);
        pane.Dispose();
    }

    [Fact]
    public void NewSkill_Strings_ArePinned()
    {
        Assert.Equal("+ New skill…", SkillsText.NewSkillRow);   // "new skill…" until 2026-12-02 (the user's ask: as + Add a profile…)
        Assert.Equal(SkillsText.Label + " › new skill", SkillsText.NewFormTitle);
        Assert.Equal(SkillsText.Label + " › new skill › api-docs › where", SkillsText.NewWhereTitle("api-docs"));
        Assert.Equal("→ C:\\s\\SKILL.md · Writes docs.", SkillsText.NewChoiceCaption("Writes docs.", "C:\\s\\SKILL.md"));
        Assert.Equal("The description is 1,025 characters; a skill's is at most 1,024", SkillsText.DescriptionTooLongError(1025));
        Assert.Equal("'Code-Review' isn't a skill name: " + SkillFrontmatter.NameRule, SkillsText.NewBadNameError("Code-Review"));
        Assert.Equal("🎓 Drafting skill api-docs (Esc stops)", SkillDraftText.Drafting("api-docs", stoppable: true));
        Assert.Equal("🎓 Drafting skill api-docs", SkillDraftText.Drafting("api-docs", stoppable: false));
        Assert.Equal("save empty draft", SkillsText.SaveEmptyDraftRow);
        Assert.True(ScreenPane.Fit(SkillsText.NewFormKeys, 200).Length <= 119);
    }

    [Fact]
    public void Create_BlankBody_WritesTheFrontmatterAlone_ElseAnEmptyBodyIsRefused()
    {
        var refused = SkillEditor.Create(Roots, SkillScope.Profile, "notes", "Takes notes.", "", external: false);
        Assert.Equal(SkillEditOutcome.EmptyInstructions, refused.Outcome);

        var made = SkillEditor.Create(Roots, SkillScope.Profile, "notes", "Takes notes.", "ignored", external: false, blankBody: true);
        Assert.Equal(SkillEditOutcome.Created, made.Outcome);
        string text = File.ReadAllText(NewFile(SkillScope.Profile, "notes"));
        Assert.DoesNotContain("ignored", text, StringComparison.Ordinal);
        var listed = Assert.Single(Facts().Skills);
        Assert.Equal(("notes", "Takes notes."), (listed.Name, listed.Description));
    }

    [Fact]
    public void NameRefusal_TheRulesTheConvertShares()
    {
        Put(SkillScope.Global, "haiku");
        Directory.CreateDirectory(Path.Combine(_roots.Profile, "bare"));
        Assert.Equal(ConvertText.SkillBadNameError, SkillsMenu.NameRefusal("Bad Name", Roots, null, external: false));
        Assert.Equal(ConvertText.SkillNameTakenError("haiku", SkillScope.Global), SkillsMenu.NameRefusal("haiku", Roots, null, external: false));
        Assert.Null(SkillsMenu.NameRefusal("bare", Roots, null, external: false));   // the root isn't known yet: Find alone
        Assert.Equal(ConvertText.SkillNameTakenError("bare", SkillScope.Profile), SkillsMenu.NameRefusal("bare", Roots, SkillScope.Profile, external: false));
        Assert.Null(SkillsMenu.NameRefusal("fresh", Roots, SkillScope.Profile, external: false));
    }
}

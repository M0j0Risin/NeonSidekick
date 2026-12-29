using Microsoft.Extensions.AI;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Skills;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The skills on the screen that are not a <c>/skills</c> word's (2026-12-06, moved from the <c>/skills add</c> tests when it was retired, the
/// user's call): Global skills off in a turn, a disabled trusted project skill's name refused, and the pane helper the update tests share.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>The pane on and the input scripted (PlanFixture's first lines).</summary>
    private void PaneOn()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        Scripted();
    }

    /// <summary>Global skills off (2026-10-13): the turn lists the profile's skills alone, the editor sentence names no global scope, and skill_editor offers the profile alone.</summary>
    [Fact]
    public async Task Turn_GlobalSkillsOff_ListsTheProfilesSkillsAlone_AndOffersNoGlobalScope()
    {
        _settings.Update(d => { d.TtsOutput = false; d.GlobalSkills = false; });
        string directory = PutSkill(ProfileSkills, "haiku");
        PutSkill(GlobalSkills, "haiku", "The global twin.");
        PutSkill(GlobalSkills, "deploy", "Not read: Global skills is off.");
        _chat.EnqueueText("Hi.");
        PushLine("hi");
        PushLine("/exit");

        await RunAsync();

        var haiku = new Skill("haiku", "Writes haiku. Use when asked for one.", SkillScope.Profile, directory);
        Assert.Equal(Assistant.SystemPrompt(false, [], web: true, skills: [haiku], sessions: true, git: true, shell: true, native: true, help: true, globalSkills: false, memoryHere: true, mentions: PromptMentions(skills: true)), _chat.Requests[0][0].Text);
        Assert.DoesNotContain("deploy", _chat.Requests[0][0].Text);
        Assert.Contains(SkillsPrompt.EditorSentenceProfileOnly, _chat.Requests[0][0].Text);
        var editor = _chat.Options[0]!.Tools!.Cast<AIFunction>().Single(t => t.Name == SkillEditorTool.ToolName);
        Assert.Equal(["profile"], editor.JsonSchema.GetProperty("properties").GetProperty("scope").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>skill_editor refuses a disabled trusted project skill's name too (2026-11-23, review #8): the names come from every project skill, not the offered ones.</summary>
    [Fact]
    public async Task SkillEditor_ADisabledTrustedProjectSkillsName_IsRefused()
    {
        _settings.Update(d => d.TtsOutput = false);
        string outer = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
        string repo = Path.Combine(outer, "repo");
        try
        {
            Directory.CreateDirectory(Path.Combine(repo, ".git"));
            string skill = Path.Combine(repo, ".agents", "skills", "deploy");
            Directory.CreateDirectory(skill);
            File.WriteAllText(Path.Combine(skill, SkillCatalog.FileName), "---\nname: deploy\ndescription: Ships it.\n---\n\nSteps.\n");
            var trust = new ProjectSkillTrust(() => NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory), _time);
            var catalog = new SkillCatalog(() => new SkillRoots(ProfileSkills, GlobalSkills, Path.Combine(outer, "external")));
            var state = catalog.ReadProjectFolder(repo, repo);
            Assert.Equal(ProjectTrustSave.Saved, trust.Trust(repo, state.Fingerprint, () => catalog.ReadProjectFolder(repo, repo)));
            trust.SetDisabled(repo, "deploy", true);
            _settings.Update(d => d.WorkingDirectory = repo);
            _chat.Enqueue(FakeChatClient.Call("c1", SkillEditorTool.ToolName, CreateSkillArgs("deploy")));
            _chat.EnqueueText("Done.");
            PushLine("make a deploy skill");
            PushLine("/exit");

            await RunAsync();

            Assert.Contains(SkillText.ProjectNameTaken("deploy"), ResultOf(_chat.Requests[1], "c1").Result?.ToString());
            Assert.False(Directory.Exists(Path.Combine(ProfileSkills, "deploy")));
        }
        finally
        {
            try { Directory.Delete(outer, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

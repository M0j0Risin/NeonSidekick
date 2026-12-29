using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Memory;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Settings;
using NeonSidekick.Skills;
using NeonSidekick.Timers;
using NeonSidekick.UI;
using NeonSidekick.Web;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public class SystemPromptSummaryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static SystemPromptFacts Facts(
        string? persona = null,
        bool memoryEnabled = true,
        IReadOnlyList<string>? memories = null,
        bool speechOutput = false,
        bool speechReady = false,
        string? operatingRules = null,
        string? voiceDirective = null,
        bool tools = true,
        bool files = true,
        bool skills = true,
        IReadOnlyList<Skill>? catalog = null,
        ProjectNotes? project = null,
        bool markdown = false,
        bool pane = true,
        IReadOnlyList<string>? disabled = null,
        bool projectFile = true,
        int gitTools = 0,
        int shellTools = 0,
        bool shellPolice = true) =>
        new(persona, operatingRules, voiceDirective, memoryEnabled, memories ?? [], speechOutput, speechReady, tools, files, skills, catalog, project, markdown, pane, disabled is null ? null : ToolsText.DisabledSet(disabled), projectFile, GitTools: gitTools, ShellTools: shellTools, ShellPolice: shellPolice);

    /// <summary>The section heading for a working directory with neither notes file. Pinned.</summary>
    private const string NoNotesHeading = "Project notes — none (NEON.md / AGENTS.md / CLAUDE.md not in the working directory)";

    /// <summary>The section heading with Agent skills on and nothing installed. Pinned.</summary>
    private const string NoSkillsHeading = "Skills — on, none installed";

    private static string[] Headings(SystemPromptFacts facts) => SystemPromptSummary.PromptSections(facts).Select(s => s.Heading).ToArray();

    [Fact]
    public void DefaultProfile_TheFiveSections_InOrder_AndNothingElse()
    {
        var sections = SystemPromptSummary.PromptSections(Facts());

        // The system message's own sections and nothing else (2026-09-26, the user's call): no Reply format, no per-tool-group heading,
        // no opening call, no Request row, and no voice heading on a silent turn.
        Assert.Equal(
            [
                "Persona — default",
                SystemPromptSummary.OperataLabel + " — default",
                NoNotesHeading,
                "Memory — read-write, directive (the list rides the opening recall_memory call)",
                NoSkillsHeading,
            ],
            sections.Select(s => s.Heading));
        Assert.Equal(Assistant.DefaultPersona, sections[0].Body);
        Assert.Equal(Assistant.OperatingRules, sections[1].Body);
        Assert.Equal("", sections[2].Body);
        Assert.Equal(MemoryPrompt.Directive, sections[3].Body);
        Assert.Equal(SkillsPrompt.DirectiveWithoutSkills, sections[4].Body);
        Assert.Equal([true, true, false, true, true], sections.Select(s => s.InPrompt));

        // A spoken turn with TTS ready adds vocalia.md's directive, last (there is no default one since 2026-10-03); every tool group, on or off, adds nothing.
        var speaking = Headings(Facts(speechOutput: true, speechReady: true, gitTools: 11, shellTools: 1, voiceDirective: "Speak like a pirate.") with { McpTools = 3, ObsidianEnabled = true, ObsidianTools = 8, SqlEnabled = true, SqlTools = 6 });
        Assert.Equal(6, speaking.Length);
        Assert.Equal("Voice directive — vocalia.md (20 chars), included (speech output on, TTS ready), always last", speaking[5]);
        Assert.Equal(5, Headings(Facts(speechOutput: true, speechReady: true, gitTools: 11, shellTools: 1)).Length);
        Assert.Equal(5, Headings(Facts(tools: false) with { GitEnabled = false, ShellEnabled = false, McpEnabled = false }).Length);
    }

    [Fact]
    public void ProjectNotes_AndSkills_HaveTheirOwnSections_AndSayWhyWhenLeftOut()
    {
        var haiku = new Skill("haiku", "Writes haiku. Use when asked for one.", SkillScope.Profile, @"D:\home\profiles\default\skills\haiku");
        var shared = new Skill("deploy", "Deploys the site.", SkillScope.External, @"C:\Users\x\.agents\skills\deploy");
        var notes = new ProjectNotes("NEON.md", "This folder is a .NET solution.");
        var sections = SystemPromptSummary.PromptSections(Facts(catalog: [haiku, shared], project: notes));

        Assert.Equal("Project notes — NEON.md (31 chars)", sections[2].Heading);
        Assert.Equal(Assistant.ProjectNotesSection(notes), sections[2].Body);
        Assert.Equal("Skills — on, 2 skills (1 external)", sections[4].Heading);
        Assert.Equal(SkillsPrompt.Section([haiku, shared]), sections[4].Body);
        Assert.Equal("Skills — on, 1 skill", Headings(Facts(catalog: [haiku]))[4]);
        Assert.Equal(Assistant.SystemPrompt(false, [], project: notes, skills: [haiku, shared]), SystemPromptSummary.SystemPrompt(Facts(catalog: [haiku, shared], project: notes)));

        // Agent skills off: only the skills go (the notes follow Project file alone since 2026-11-30); the tools off keeps the notes (plain context) and drops the skills.
        var off = SystemPromptSummary.PromptSections(Facts(skills: false, catalog: [haiku], project: notes));
        Assert.Equal("Project notes — NEON.md (31 chars)", off[2].Heading);
        Assert.Equal(Assistant.ProjectNotesSection(notes), off[2].Body);
        Assert.Equal("Skills — off (agent skills is off)", off[4].Heading);
        Assert.Equal("", off[4].Body);
        Assert.Equal(Assistant.SystemPrompt(false, [], project: notes), SystemPromptSummary.SystemPrompt(Facts(skills: false, catalog: [haiku], project: notes)));
        // The Project file toggle off (later on 2026-09-19): the row says why, the skills stand.
        var fileOff = SystemPromptSummary.PromptSections(Facts(catalog: [haiku], projectFile: false));
        Assert.Equal("Project notes — off (Project file is off on the Options tab of /skills)", fileOff[2].Heading);
        Assert.Equal("", fileOff[2].Body);
        Assert.Equal("Skills — on, 1 skill", fileOff[4].Heading);
        Assert.Equal("Project notes — off (" + SystemPromptSummary.ProjectFileOffSuffix + ")", Headings(Facts(skills: false, projectFile: false))[2]);   // Project file's own reason (the skills switch's until 2026-11-30)
        var noTools = SystemPromptSummary.PromptSections(Facts(tools: false, catalog: [haiku], project: notes));
        Assert.Equal("Project notes — NEON.md (31 chars)", noTools[2].Heading);
        Assert.Equal("Skills — not included (Model › Offer tools is off)", noTools[4].Heading);
        Assert.Equal("", noTools[4].Body);
        Assert.Equal(Assistant.SystemPrompt(false, [], tools: false, project: notes), SystemPromptSummary.SystemPrompt(Facts(tools: false, catalog: [haiku], project: notes)));
    }

    [Fact]
    public void Persona_MemoryList_VoiceDirective_AndTheOtherBranches()
    {
        var facts = Facts(persona: "  You are Rex.\n", memories: ["Their name is Chris.", "They like tea."], speechOutput: true, speechReady: true);
        var sections = SystemPromptSummary.PromptSections(facts);

        Assert.Equal("Persona — persona.md (12 chars)", sections[0].Heading);
        Assert.Equal("You are Rex.", sections[0].Body);
        // The list rides the opening memory call (2026-09-17): the prompt section is the directive alone.
        Assert.Equal("Memory — read-write, directive (the list rides the opening recall_memory call)", sections[3].Heading);
        Assert.Equal(MemoryPrompt.Directive, sections[3].Body);
        Assert.DoesNotContain("Their name is Chris.", sections[3].Body);
        // No vocalia.md, no voice section, spoken or not (2026-10-03: there is no default directive).
        Assert.Equal(5, sections.Count);
        Assert.DoesNotContain(sections, s => s.Heading.StartsWith("Voice directive", StringComparison.Ordinal));

        Assert.Equal("Memory — off, not included", Headings(Facts(memoryEnabled: false))[3]);
        Assert.Equal("", SystemPromptSummary.PromptSections(Facts(memoryEnabled: false))[3].Body);
        // The voice directive only while it is included (2026-09-26): no heading on a silent turn, nor while TTS is not ready.
        Assert.DoesNotContain(Headings(Facts(speechOutput: true, speechReady: false)), h => h.StartsWith("Voice directive", StringComparison.Ordinal));
        Assert.DoesNotContain(Headings(Facts(speechOutput: false, speechReady: true)), h => h.StartsWith("Voice directive", StringComparison.Ordinal));
    }

    [Fact]
    public void VocaliaFile_IsTheVoiceSection_WhenSpeaking_TrimmedAndCounted()
    {
        var speaking = SystemPromptSummary.PromptSections(Facts(speechOutput: true, speechReady: true, voiceDirective: "  Speak like a [pirate].\n"));
        Assert.Equal("Voice directive — vocalia.md (22 chars), included (speech output on, TTS ready), always last", speaking[5].Heading);
        Assert.Equal("Speak like a [pirate].", speaking[5].Body);
        // A blank file is no directive (2026-10-03): no section.
        Assert.Equal(5, Headings(Facts(speechOutput: true, speechReady: true, voiceDirective: " \n")).Length);

        // The file changes what is appended, never whether: a silent turn has no voice section at all (2026-09-26).
        Assert.Equal(5, Headings(Facts(speechOutput: false, voiceDirective: "Speak like a pirate.")).Length);
        Assert.Equal(5, Headings(Facts(speechOutput: true, speechReady: false, voiceDirective: "Speak like a pirate.")).Length);
    }

    [Fact]
    public void OperataFile_IsTheRulesSection_TrimmedAndCounted()
    {
        var sections = SystemPromptSummary.PromptSections(Facts(operatingRules: "  Answer in [haiku].\n"));

        Assert.Equal("Persona — default", sections[0].Heading);
        Assert.Equal(SystemPromptSummary.OperataLabel + " — operata.md (18 chars)", sections[1].Heading);
        Assert.Equal("Answer in [haiku].", sections[1].Body);
        Assert.Equal(SystemPromptSummary.OperataLabel + " — default", Headings(Facts(operatingRules: "  \n "))[1]);
        Assert.Equal(Assistant.OperatingRules, SystemPromptSummary.PromptSections(Facts(operatingRules: ""))[1].Body);
    }

    /// <summary>The Prompt tab's sections are the system message: joined, they are what <see cref="Assistant.SystemPrompt(bool, IReadOnlyList{string}, string, string)"/> builds.</summary>
    [Theory]
    [InlineData(null, null, true, false)]
    [InlineData(null, null, false, true)]
    [InlineData("You are Rex.", null, true, true)]
    [InlineData("You are Rex.", null, false, false)]
    [InlineData(null, "Answer in haiku.", true, false)]
    [InlineData("You are Rex.", "Answer in haiku.", true, true)]
    [InlineData(null, null, true, true, "Speak like a pirate.")]
    [InlineData("You are Rex.", "Answer in haiku.", false, true, "Speak like a pirate.")]
    [InlineData(null, null, true, false, "Speak like a pirate.")]
    [InlineData(null, null, true, true, null, false)]
    [InlineData(null, null, false, false, null, false)]
    [InlineData("You are Rex.", "Answer in haiku.", true, true, "Speak like a pirate.", false)]
    [InlineData(null, "Answer in haiku.", true, true, null, false)]
    public void TheIncludedSections_AreTheSystemPrompt(string? persona, string? rules, bool memoryEnabled, bool speaking, string? voice = null, bool tools = true)
    {
        var facts = Facts(persona, memoryEnabled, ["Their name is Chris."], speechOutput: speaking, speechReady: speaking, operatingRules: rules, voiceDirective: voice, tools: tools);
        var included = SystemPromptSummary.PromptSections(facts).Where(s => s.InPrompt).Select(s => s.Body).ToList();

        // Every section its own block, the default persona and rules too since 2026-10-03 (one paragraph before).
        string joined = string.Join("\n\n", included);
        string expected = Assistant.SystemPrompt(speaking, memoryEnabled ? facts.Memories : null, persona, rules, voice, tools, skills: []);
        Assert.Equal(expected, joined);
        Assert.Equal(expected, SystemPromptSummary.SystemPrompt(facts));
    }

    /// <summary>
    /// With admin groups on (2026-11-29, the review of 48472034's #69): the Operata section carries their sentences, as the prompt the
    /// turn sends does, so the tab's figure and the sent prompt agree.
    /// </summary>
    [Fact]
    public void TheIncludedSections_AreTheSystemPrompt_WithAdminRules()
    {
        var plain = Facts(null, true, ["Their name is Chris."], speechOutput: false, speechReady: false);
        var facts = plain with { Admin = AdminRules.Network | AdminRules.Services };
        string Joined(SystemPromptFacts f) => string.Join("\n\n", SystemPromptSummary.PromptSections(f).Where(s => s.InPrompt).Select(s => s.Body));

        Assert.Equal(SystemPromptSummary.SystemPrompt(facts), Joined(facts));
        Assert.True(Joined(facts).Length > Joined(plain).Length, "the admin sentences are in the Operata section");
        Assert.NotEqual(SystemPromptSummary.SystemPrompt(plain), SystemPromptSummary.SystemPrompt(facts));

        // The tab's figure (each section's tokens summed) is the frame's within the separators' and each section's rounding (#49).
        foreach (var f in new[] { plain, facts })
        {
            var included = SystemPromptSummary.PromptSections(f).Where(s => s.InPrompt).ToList();
            long summed = included.Sum(s => (long)(s.Body.Length / ConversationCompactor.CharsPerToken));
            long frame = ConversationCompactor.FrameTokens(SystemPromptSummary.SystemPrompt(f), []);
            Assert.InRange(frame - summed, 0, included.Count);
        }
    }

    [Fact]
    public void FileToolsOff_TheRulesLoseTheFileSentences()
    {
        var sections = SystemPromptSummary.PromptSections(Facts(memories: ["Their name is Chris."], files: false));

        Assert.Equal(SystemPromptSummary.OperataLabel + " — default (file tools is off)", sections[1].Heading);
        Assert.Equal(Assistant.OperatingRulesWithoutFiles, sections[1].Body);
        Assert.Equal(Assistant.SystemPrompt(false, ["Their name is Chris."], files: false, skills: []), SystemPromptSummary.SystemPrompt(Facts(memories: ["Their name is Chris."], files: false)));

        // Model › Offer tools off says so first, whatever File tools reads.
        var none = SystemPromptSummary.PromptSections(Facts(tools: false, files: false));
        Assert.Equal(SystemPromptSummary.OperataLabel + " — default (Model › Offer tools is off)", none[1].Heading);
    }

    [Fact]
    public void RecallMemoryOff_PutsTheListInThePrompt()
    {
        // recall_memory switched off on /tools (2026-09-19) while memory is on: nothing carries the list, so the section holds it as under Model › Offer tools off.
        var facts = Facts(memories: ["Their name is Chris."], disabled: ["recall_memory"]);
        var sections = SystemPromptSummary.PromptSections(facts);

        Assert.Equal("Memory — read-write, 1 fact remembered (in the prompt: recall_memory is off in /tools)", sections[3].Heading);
        Assert.Equal(MemoryPrompt.Section(["Their name is Chris."], tools: false), sections[3].Body);
        Assert.Equal(Assistant.SystemPrompt(false, ["Their name is Chris."], skills: [], recall: false), SystemPromptSummary.SystemPrompt(facts));
        Assert.False(facts.Recall);
        Assert.True(Facts(memories: ["x"]).Recall);
        Assert.False(Facts(memoryEnabled: false).Recall);
        Assert.Equal("recall_memory is off in /tools", SystemPromptSummary.ToolOff(RecallMemoryTool.ToolName));
    }

    [Fact]
    public void DeleteOff_TheRulesLoseTheDeleteClause_ThePromptAgrees()
    {
        // delete is off in a fresh profile (2026-09-20): the Prompt tab's rules and the composed prompt both carry FileRuleWithoutDelete, the heading unchanged.
        var sections = SystemPromptSummary.PromptSections(Facts(disabled: ["delete"]));
        Assert.Equal(SystemPromptSummary.OperataLabel + " — default", sections[1].Heading);
        Assert.Equal(Assistant.DefaultRules(false, tools: true, delete: false), sections[1].Body);
        Assert.Contains(Assistant.FileRuleWithoutDelete, sections[1].Body, StringComparison.Ordinal);
        Assert.DoesNotContain("delete only moves", sections[1].Body, StringComparison.Ordinal);
        Assert.Contains(Assistant.FileRuleWithoutDelete, SystemPromptSummary.SystemPrompt(Facts(disabled: ["delete"])), StringComparison.Ordinal);
        Assert.Equal(Assistant.OperatingRules, SystemPromptSummary.PromptSections(Facts())[1].Body);
        Assert.Equal(Assistant.OperatingRulesWithoutFiles, SystemPromptSummary.PromptSections(Facts(files: false, disabled: ["delete"]))[1].Body);
    }

    [Fact]
    public void WebAskAndSessions_RideTheRules_AsATurnComposesThem_ThePromptAgrees()
    {
        // 2026-10-04: /sys had left the web, download, ask_user and session sentences out of its rules.
        var limits = new AskLimits(2, 5);
        var on = Facts() with { WebEnabled = true, WebTools = 4, Download = true, Ask = limits, SessionsEnabled = true, SessionTools = 1 };
        string rules = SystemPromptSummary.PromptSections(on)[1].Body;
        Assert.Equal(Assistant.DefaultRules(false, tools: true, web: true, ask: limits, sessions: true), rules);
        Assert.Contains(Assistant.WebRule, rules, StringComparison.Ordinal);
        Assert.Contains(Assistant.DownloadRule, rules, StringComparison.Ordinal);
        Assert.Contains(Assistant.AskRule(limits), rules, StringComparison.Ordinal);
        Assert.Contains(Assistant.SessionRule, rules, StringComparison.Ordinal);
        Assert.Contains("\n\n" + rules + "\n\n", SystemPromptSummary.SystemPrompt(on), StringComparison.Ordinal);

        // A switch on with nothing offered, download_file off, or tools off: each sentence goes with its tools.
        Assert.Equal(Assistant.OperatingRules, SystemPromptSummary.PromptSections(Facts() with { WebEnabled = true, SessionsEnabled = true })[1].Body);
        Assert.DoesNotContain(Assistant.DownloadRule, SystemPromptSummary.PromptSections(on with { Download = false })[1].Body, StringComparison.Ordinal);
        Assert.Equal(Assistant.PlainTextRule, SystemPromptSummary.PromptSections(on with { ToolsEnabled = false })[1].Body);
    }

    [Fact]
    public void TimersEmptied_TheRulesLoseTheTimerSentence_OneOffKeepsIt()
    {
        // The three timer tools off on /tools (2026-09-20): the Prompt tab's rules and the composed prompt both carry ToolRulesWithoutTimers; one off is the tolerated case.
        string[] three = [StartTimerTool.ToolName, StopTimerTool.ToolName, ListTimersTool.ToolName];
        var sections = SystemPromptSummary.PromptSections(Facts(disabled: three));
        Assert.Equal(SystemPromptSummary.OperataLabel + " — default", sections[1].Heading);
        Assert.Equal(Assistant.DefaultRules(false, tools: true, timers: false), sections[1].Body);
        Assert.DoesNotContain(Assistant.TimerRule, sections[1].Body, StringComparison.Ordinal);
        Assert.Contains(Assistant.ToolRulesWithoutTimers + " " + Assistant.FileRule, sections[1].Body, StringComparison.Ordinal);
        Assert.DoesNotContain(Assistant.TimerRule, SystemPromptSummary.SystemPrompt(Facts(disabled: three)), StringComparison.Ordinal);
        Assert.False(Facts(disabled: three).Timers);
        Assert.True(Facts(disabled: [StartTimerTool.ToolName]).Timers);
        Assert.Equal(Assistant.OperatingRules, SystemPromptSummary.PromptSections(Facts(disabled: [StartTimerTool.ToolName]))[1].Body);
        Assert.Equal(Assistant.PlainTextRule, SystemPromptSummary.PromptSections(Facts(tools: false, disabled: three))[1].Body);
    }

    [Fact]
    public void DeleteOn_TheRulesSayDeleteRemovesForGood()
    {
        // delete offered: the Prompt tab and the composed prompt carry FileRule, whose clause says delete removes for good (since 2026-10-01 the
        // only form, File safe edits gone); delete off still wins its own rule.
        var sections = SystemPromptSummary.PromptSections(Facts());
        Assert.Equal(SystemPromptSummary.OperataLabel + " — default", sections[1].Heading);
        Assert.Equal(Assistant.DefaultRules(false, tools: true), sections[1].Body);
        Assert.Contains(Assistant.FileRule, sections[1].Body, StringComparison.Ordinal);
        Assert.Contains("delete removes a file or a folder, with everything in it; its description says whether it goes for good", sections[1].Body, StringComparison.Ordinal);
        Assert.DoesNotContain("trash", sections[1].Body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Assistant.FileRule, SystemPromptSummary.SystemPrompt(Facts()), StringComparison.Ordinal);
        Assert.Contains(Assistant.FileRuleWithoutDelete, SystemPromptSummary.PromptSections(Facts(disabled: ["delete"]))[1].Body, StringComparison.Ordinal);
        Assert.Equal(Assistant.OperatingRulesWithoutFiles, SystemPromptSummary.PromptSections(Facts(files: false))[1].Body);
    }

    [Fact]
    public void ToolGroups_WithDisabledTools_CountTheOffered_AndNoteEachRow()
    {
        var (clock, timers, files, memory) = Tools();
        var disabled = ToolsText.DisabledSet(["read_file", "zip", "recall_memory", "shift_date"]);

        var groups = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, disabled: disabled);

        Assert.Equal(["Clock (2 of 3)", "Files (15 of 17)", "Memory (1 of 2)", "Timers (3)"], groups.Select(g => g.Title));   // alphabetical since 2026-10-04
        Assert.All(groups, g => Assert.True(g.Offered));
        Assert.Equal("not offered: switched off in /tools", groups[1].ToolNotes[ReadFileTool.ToolName]);
        Assert.Equal("not offered: switched off in /tools", groups[1].ToolNotes[ZipTool.ToolName]);
        Assert.Equal(2, groups[1].ToolNotes.Count);
        Assert.False(groups[1].Offers(ReadFileTool.ToolName));
        Assert.True(groups[1].Offers(WriteFileTool.ToolName));
        Assert.Equal(SettingsField.FileTools, groups[1].Switch);
        Assert.Equal(SettingsField.MemoryMode, groups[2].Switch);
        Assert.Equal(SettingsField.ClockTools, groups[0].Switch);   // the clock's own switch since 2026-10-18
        Assert.Empty(groups[3].ToolNotes);
        // The plain lines and the tab carry the note after the description.
        var lines = SystemPromptSummary.ToolLines(groups).ToList();
        Assert.Contains("  read_file             " + files.Single(t => t.Name == ReadFileTool.ToolName).Description + " — not offered: switched off in /tools", lines);
        Assert.Contains("  write_file            " + files.Single(t => t.Name == WriteFileTool.ToolName).Description, lines);
        var console = new TestConsole();
        console.Profile.Width = 400;
        console.Write(SystemPromptSummary.ToolsTab(groups));
        Assert.Contains("read_file", console.Output);
        Assert.Contains("  not offered: switched off in /tools", console.Output);   // after the description (which wraps in a narrow console)
        // A group off by its switch keeps its own reason; a disabled tool inside it is still noted.
        var off = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, filesEnabled: false, disabled: disabled);
        Assert.Equal("Files (15 of 17) — not offered: file tools is off", off[1].Title);
        Assert.False(off[1].Offered);
        Assert.False(off[1].Offers(WriteFileTool.ToolName));
        // Nothing disabled: every string as before (the same instances of the note dictionary are not required, the counts are).
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Timers (3)"], SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, disabled: ToolsText.DisabledSet([])).Select(g => g.Title));
    }

    /// <summary>The Unix twin of <see cref="ToolGroups_WithDisabledTools_CountTheOffered_AndNoteEachRow"/> (2026-10-06, the macOS build): no picture codecs, so thirteen file tools; only where there are none since a Mac has ImageIO (2026-10-07).</summary>
    [NoPictureCodecsFact]
    public void ToolGroups_WithDisabledTools_CountTheOffered_AndNoteEachRow_Unix()
    {
        var (clock, timers, files, memory) = Tools();
        var disabled = ToolsText.DisabledSet(["read_file", "zip", "recall_memory", "shift_date"]);

        var groups = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, disabled: disabled);

        Assert.Equal(["Clock (2 of 3)", "Files (15 of 17)", "Memory (1 of 2)", "Timers (3)"], groups.Select(g => g.Title));   // alphabetical since 2026-10-04
        Assert.All(groups, g => Assert.True(g.Offered));
        Assert.Equal("not offered: switched off in /tools", groups[1].ToolNotes[ReadFileTool.ToolName]);
        Assert.Equal("not offered: switched off in /tools", groups[1].ToolNotes[ZipTool.ToolName]);
        Assert.Equal(2, groups[1].ToolNotes.Count);
        Assert.False(groups[1].Offers(ReadFileTool.ToolName));
        Assert.True(groups[1].Offers(WriteFileTool.ToolName));
        Assert.Equal(SettingsField.FileTools, groups[1].Switch);
        Assert.Equal(SettingsField.MemoryMode, groups[2].Switch);
        Assert.Equal(SettingsField.ClockTools, groups[0].Switch);   // the clock's own switch since 2026-10-18
        Assert.Empty(groups[3].ToolNotes);
        // The plain lines and the tab carry the note after the description.
        var lines = SystemPromptSummary.ToolLines(groups).ToList();
        Assert.Contains("  read_file             " + files.Single(t => t.Name == ReadFileTool.ToolName).Description + " — not offered: switched off in /tools", lines);
        Assert.Contains("  write_file            " + files.Single(t => t.Name == WriteFileTool.ToolName).Description, lines);
        var console = new TestConsole();
        console.Profile.Width = 400;
        console.Write(SystemPromptSummary.ToolsTab(groups));
        Assert.Contains("read_file", console.Output);
        Assert.Contains("  not offered: switched off in /tools", console.Output);   // after the description (which wraps in a narrow console)
        // A group off by its switch keeps its own reason; a disabled tool inside it is still noted.
        var off = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, filesEnabled: false, disabled: disabled);
        Assert.Equal("Files (15 of 17) — not offered: file tools is off", off[1].Title);
        Assert.False(off[1].Offered);
        Assert.False(off[1].Offers(WriteFileTool.ToolName));
        // Nothing disabled: every string as before (the same instances of the note dictionary are not required, the counts are).
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Timers (3)"], SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, disabled: ToolsText.DisabledSet([])).Select(g => g.Title));
    }

    [Fact]
    public void OfferedOnly_LeavesOutEveryToolAndGroupTheTurnDoesNotSend()
    {
        // /sys' Tools tab (2026-09-26): only what the next turn sends — a disabled tool, a noted one, a group off by its switch, a group emptied by /tools.
        var (clock, timers, files, memory) = Tools();
        var disabled = ToolsText.DisabledSet(["read_file", "zip", "get_current_time", "shift_date", "date_difference"]);

        var groups = SystemPromptSummary.OfferedOnly(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false, disabled: disabled));

        Assert.Equal(["Files (15)", "Timers (3)"], groups.Select(g => g.Title));   // Clock emptied, Memory off; read_file and zip gone
        Assert.DoesNotContain(groups[0].Tools, t => t.Name is ReadFileTool.ToolName or ZipTool.ToolName);
        Assert.All(groups, g => { Assert.True(g.Offered); Assert.Empty(g.ToolNotes); Assert.Equal("", g.Note); });
        Assert.Equal(SettingsField.FileTools, groups[0].Switch);
        Assert.Equal("Files", groups[0].Label);
        Assert.DoesNotContain(SystemPromptSummary.ToolLines(groups), l => l.Contains("not offered", StringComparison.Ordinal));
        // Nothing offered: the tab and the lines say so, with the reason while Model › Offer tools is off.
        var none = SystemPromptSummary.OfferedOnly(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false));
        Assert.Empty(none);
        Assert.Equal(["No tools offered (Model › Offer tools is off)"], SystemPromptSummary.ToolLines(none, toolsEnabled: false));
        Assert.Equal(["No tools offered"], SystemPromptSummary.ToolLines(none));
        var console = new TestConsole();
        console.Write(SystemPromptSummary.ToolsTab(none, toolsEnabled: false));
        Assert.Contains("No tools offered (Model › Offer tools is off)", console.Output);
    }

    /// <summary>The Unix twin of <see cref="OfferedOnly_LeavesOutEveryToolAndGroupTheTurnDoesNotSend"/> (2026-10-06, the macOS build): no picture codecs, so thirteen file tools; only where there are none since a Mac has ImageIO (2026-10-07).</summary>
    [NoPictureCodecsFact]
    public void OfferedOnly_LeavesOutEveryToolAndGroupTheTurnDoesNotSend_Unix()
    {
        // /sys' Tools tab (2026-09-26): only what the next turn sends — a disabled tool, a noted one, a group off by its switch, a group emptied by /tools.
        var (clock, timers, files, memory) = Tools();
        var disabled = ToolsText.DisabledSet(["read_file", "zip", "get_current_time", "shift_date", "date_difference"]);

        var groups = SystemPromptSummary.OfferedOnly(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false, disabled: disabled));

        Assert.Equal(["Files (15)", "Timers (3)"], groups.Select(g => g.Title));   // Clock emptied, Memory off; read_file and zip gone
        Assert.DoesNotContain(groups[0].Tools, t => t.Name is ReadFileTool.ToolName or ZipTool.ToolName);
        Assert.All(groups, g => { Assert.True(g.Offered); Assert.Empty(g.ToolNotes); Assert.Equal("", g.Note); });
        Assert.Equal(SettingsField.FileTools, groups[0].Switch);
        Assert.Equal("Files", groups[0].Label);
        Assert.DoesNotContain(SystemPromptSummary.ToolLines(groups), l => l.Contains("not offered", StringComparison.Ordinal));
        // Nothing offered: the tab and the lines say so, with the reason while Model › Offer tools is off.
        var none = SystemPromptSummary.OfferedOnly(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false));
        Assert.Empty(none);
        Assert.Equal(["No tools offered (Model › Offer tools is off)"], SystemPromptSummary.ToolLines(none, toolsEnabled: false));
        Assert.Equal(["No tools offered"], SystemPromptSummary.ToolLines(none));
        var console = new TestConsole();
        console.Write(SystemPromptSummary.ToolsTab(none, toolsEnabled: false));
        Assert.Contains("No tools offered (Model › Offer tools is off)", console.Output);
    }

    [Fact]
    public void ToolGroups_NoSkillInstalled_NotesLoadSkill_OnlyWhenAsked()
    {
        var (clock, timers, files, memory) = Tools();
        var catalog = new SkillCatalog(() => new SkillRoots(Path.Combine(_dir, "p"), Path.Combine(_dir, "g"), Path.Combine(_dir, "x")));
        var skills = ChatScreen.SkillTools(catalog, () => catalog.Roots, () => false);

        var noted = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, skills: skills, skillInstalled: false);
        var plain = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, skills: skills);

        Assert.Equal("Skills (2)", noted[3].Title);   // the count is the /tools list's alone
        Assert.Equal("not offered: no skill installed", noted[3].ToolNotes[LoadSkillTool.ToolName]);
        Assert.False(noted[3].Offers(LoadSkillTool.ToolName));
        Assert.True(noted[3].Offers(SkillEditorTool.ToolName));
        Assert.Empty(plain[3].ToolNotes);
        // download_file under File tools off, over the whole web list (the /tools list; /sys passes the list already cut).
        var web = ChatScreen.WebTools(new WebAccess(new HttpClient(new StubHttpMessageHandler()), new FakeHeadlessBrowser(), _time), new Files.WorkingDirectory(() => Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "unused"), _time), () => new AppSettingsData());
        var filesOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, web: web, filesEnabled: false);
        Assert.Equal("Web (4)", filesOff[4].Title);
        Assert.Equal("not offered: file tools is off", filesOff[4].ToolNotes[DownloadFileTool.ToolName]);
        Assert.True(filesOff[4].Offers(WebSearchTool.ToolName));
        // The file list carries no note of its own (restore's under File safe edits off went with them, 2026-10-01).
        Assert.Equal("Files (17)", plain[1].Title);
        Assert.Empty(plain[1].ToolNotes);
        Assert.True(plain[1].Offers(DeleteTool.ToolName));
    }

    /// <summary>The Unix twin of <see cref="ToolGroups_NoSkillInstalled_NotesLoadSkill_OnlyWhenAsked"/> (2026-10-06, the macOS build): no picture codecs, so thirteen file tools; only where there are none since a Mac has ImageIO (2026-10-07).</summary>
    [NoPictureCodecsFact]
    public void ToolGroups_NoSkillInstalled_NotesLoadSkill_OnlyWhenAsked_Unix()
    {
        var (clock, timers, files, memory) = Tools();
        var catalog = new SkillCatalog(() => new SkillRoots(Path.Combine(_dir, "p"), Path.Combine(_dir, "g"), Path.Combine(_dir, "x")));
        var skills = ChatScreen.SkillTools(catalog, () => catalog.Roots, () => false);

        var noted = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, skills: skills, skillInstalled: false);
        var plain = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, skills: skills);

        Assert.Equal("Skills (2)", noted[3].Title);   // the count is the /tools list's alone
        Assert.Equal("not offered: no skill installed", noted[3].ToolNotes[LoadSkillTool.ToolName]);
        Assert.False(noted[3].Offers(LoadSkillTool.ToolName));
        Assert.True(noted[3].Offers(SkillEditorTool.ToolName));
        Assert.Empty(plain[3].ToolNotes);
        // download_file under File tools off, over the whole web list (the /tools list; /sys passes the list already cut).
        var web = ChatScreen.WebTools(new WebAccess(new HttpClient(new StubHttpMessageHandler()), new FakeHeadlessBrowser(), _time), new Files.WorkingDirectory(() => Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "unused"), _time), () => new AppSettingsData());
        var filesOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, web: web, filesEnabled: false);
        Assert.Equal("Web (4)", filesOff[4].Title);
        Assert.Equal("not offered: file tools is off", filesOff[4].ToolNotes[DownloadFileTool.ToolName]);
        Assert.True(filesOff[4].Offers(WebSearchTool.ToolName));
        // The file list carries no note of its own (restore's under File safe edits off went with them, 2026-10-01).
        Assert.Equal("Files (17)", plain[1].Title);
        Assert.Empty(plain[1].ToolNotes);
        Assert.True(plain[1].Offers(DeleteTool.ToolName));
    }

    [Fact]
    public void LlmToolsOff_TheDefaultsAreTheToolFreeOnes()
    {
        var sections = SystemPromptSummary.PromptSections(Facts(memories: ["Their name is Chris."], speechOutput: true, speechReady: true, tools: false));

        Assert.Equal(
            [
                "Persona — default",
                SystemPromptSummary.OperataLabel + " — default (Model › Offer tools is off)",
                NoNotesHeading,
                "Memory — read-write, 1 fact remembered",
                "Skills — not included (Model › Offer tools is off)",
            ],
            sections.Select(s => s.Heading));
        Assert.Equal(Assistant.PlainTextRule, sections[1].Body);
        // No pair can carry the list, so the prompt does (the one case it still holds the facts, 2026-09-17).
        Assert.Equal(MemoryPrompt.Section(["Their name is Chris."], tools: false), sections[3].Body);
        Assert.Contains("- Their name is Chris.", sections[3].Body);
        Assert.Equal("", sections[4].Body);

        // A custom file keeps its own heading and text.
        var custom = Headings(Facts(operatingRules: "Answer in haiku.", voiceDirective: "Speak like a pirate.", speechOutput: true, speechReady: true, tools: false));
        Assert.Equal(SystemPromptSummary.OperataLabel + " — operata.md (16 chars)", custom[1]);
        Assert.Equal("Voice directive — vocalia.md (20 chars), included (speech output on, TTS ready), always last", custom[5]);
    }

    [Fact]
    public void Markdown_TheRulesFollow_NoHeadingOfItsOwn()
    {
        // On, the pane on, not spoken: the Markdown sentence opens the default rules; the Reply format heading went on 2026-09-26, the rules say it.
        var on = SystemPromptSummary.PromptSections(Facts(markdown: true));
        Assert.Equal(Assistant.DefaultRules(markdown: true, tools: true), on[1].Body);
        Assert.StartsWith(Assistant.MarkdownRule + " ", on[1].Body);
        Assert.DoesNotContain(on, s => s.Heading.StartsWith("Reply format", StringComparison.Ordinal));
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], markdown: true), SystemPromptSummary.SystemPrompt(Facts(markdown: true)));
        Assert.Equal(Assistant.OperatingRules, SystemPromptSummary.PromptSections(Facts(markdown: true, pane: false))[1].Body);

        // A custom operata.md stands whatever the switch says.
        Assert.Equal("Answer in haiku.", SystemPromptSummary.PromptSections(Facts(markdown: true, operatingRules: "Answer in haiku."))[1].Body);

        // Tools off: the Markdown sentence alone, like the plain-text one.
        Assert.Equal(Assistant.MarkdownRule, SystemPromptSummary.PromptSections(Facts(markdown: true, tools: false))[1].Body);
    }

    [Fact]
    public void PromptLines_HeadingsThenIndentedText()
    {
        string[] lines = SystemPromptSummary.PromptLines(Facts(memories: ["Their name is Chris."])).ToArray();

        Assert.Equal(
            [
                "Persona — default",
                .. Assistant.DefaultPersona.Split('\n').Select(line => "  " + line),   // lines since 2026-10-03
                SystemPromptSummary.OperataLabel + " — default",
                "  " + Assistant.OperatingRules,
            ],
            lines);   // no tool-group headings, no Also sent part (2026-09-26); the skills on their own tab since 2026-11-07, the memory and the project notes on theirs since 2026-11-28 (Items #9 and #18)

        // Both sections stay in the prompt itself, so the Context tab's totals hold (2026-11-07, 2026-11-28).
        Assert.Contains(SystemPromptSummary.PromptSections(Facts(memories: ["Their name is Chris."])), s => s.Heading == NoSkillsHeading);
        Assert.Contains(SystemPromptSummary.PromptSections(Facts(memories: ["Their name is Chris."])), s => s.Label == SystemPromptSummary.MemoryLabel);
        Assert.Contains(SystemPromptSummary.PromptSections(Facts(memories: ["Their name is Chris."])), s => s.Heading == NoNotesHeading);
    }

    [Fact]
    public void PromptTab_RendersTheHeadingsAndTheText()
    {
        using var console = new TestConsole();
        console.Profile.Width = 2000;
        console.Write(SystemPromptSummary.PromptTab(Facts(persona: "You are [Rex].")));

        // Each heading a rule to the edge, its status between two runs of it, the text two cells in (2026-10-03); rendered since 2026-11-29, a plain line as written.
        string[] lines = console.Output.Split('\n');
        Assert.Equal(RuleLine("── Persona ── persona.md (14 chars)", 2000), lines[0]);
        Assert.Equal("  You are [Rex].", lines[1]);   // a bracket with no link stays as written
        Assert.Equal(" ", lines[2]);
        Assert.Equal(RuleLine("── " + SystemPromptSummary.OperataLabel + " ── default", 2000), lines[3]);
        Assert.Equal("  " + Assistant.OperatingRules, lines[4]);
        Assert.DoesNotContain(lines, l => l.StartsWith("── Skills", StringComparison.Ordinal));   // on the Skills tab since 2026-11-07
        Assert.DoesNotContain(lines, l => l.StartsWith("Request", StringComparison.Ordinal) || l.StartsWith("Opening", StringComparison.Ordinal) || l.StartsWith("Also sent", StringComparison.Ordinal));
    }

    // ── The Skills tab (2026-11-07, the user's ask) ─────────────────────────

    /// <summary>A skill under a temp folder, so its <c>SKILL.md</c> path is the system's own spelling (the Mac's too).</summary>
    private Skill TestSkill(string name, string description, SkillScope scope, string? warning = null) =>
        new(name, description, scope, Path.Combine(_dir, scope.ToString(), name), warning);

    [Fact]
    public void SkillsTab_Pins()
    {
        Assert.Equal("Skills", SystemPromptSummary.SkillsTabTitle);
        Assert.Equal("No skill installed: /skills or /learn makes one.", SystemPromptSummary.NoSkillsLine);   // "/skills adds one" until 2026-12-06
        Assert.Equal("🔒 locked", SystemPromptSummary.SkillLockedNote);
    }

    /// <summary>The block's directive under the heading (2026-11-08, the review: the Prompt tab no longer shows it), then the line.</summary>
    [Fact]
    public void SkillsLines_NoneInstalled_TheHeadingTheDirectiveAndTheLine()
    {
        Assert.Equal([NoSkillsHeading, "  " + SkillsPrompt.DirectiveWithoutSkills, "  " + SystemPromptSummary.NoSkillsLine], SystemPromptSummary.SkillsLines(Facts()));
    }

    [Fact]
    public void SkillsLines_SkillsOff_OrToolsOff_TheHeadingAlone_WithItsReason()
    {
        var haiku = TestSkill("haiku", "Writes haiku.", SkillScope.Profile);
        Assert.Equal(["Skills — off (agent skills is off)"], SystemPromptSummary.SkillsLines(Facts(skills: false, catalog: [haiku])));
        Assert.Equal(["Skills — not included (Model › Offer tools is off)"], SystemPromptSummary.SkillsLines(Facts(tools: false, catalog: [haiku])));
    }

    /// <summary>The profile-only directive while Global skills is off (2026-11-08, the review), word for word as the block sends it.</summary>
    [Fact]
    public void SkillsLines_EachSkill_ItsScopeAndState_ThenDescriptionPathAndWarning()
    {
        var haiku = TestSkill("haiku", "Writes haiku.", SkillScope.Profile);
        var notes = TestSkill("notes", "Keeps notes.", SkillScope.Global) with { Locked = true };
        var deploy = TestSkill("deploy", "Deploys the site.", SkillScope.External, warning: "  name differs from its folder  ");

        string[] lines = SystemPromptSummary.SkillsLines(Facts(catalog: [haiku, notes, deploy]) with { GlobalSkills = false }).ToArray();

        Assert.Equal(
            [
                "Skills — on, 3 skills (1 external, global off)",
                "  " + SkillsPrompt.DirectiveProfileOnly,
                "haiku — profile",
                "  Writes haiku.",
                "  " + haiku.FilePath,
                "notes — global, " + SystemPromptSummary.SkillLockedNote,
                "  Keeps notes.",
                "  " + notes.FilePath,
                "deploy — external",
                "  Deploys the site.",
                "  " + deploy.FilePath,
                "  name differs from its folder",
            ],
            lines);
        Assert.EndsWith(Path.Combine("haiku", SkillCatalog.FileName), haiku.FilePath, StringComparison.Ordinal);
    }

    [Fact]
    public void SkillsTab_RendersTheHeadingRule_ThenARulePerSkill()
    {
        var haiku = TestSkill("haiku", "Writes haiku.", SkillScope.Profile);
        using var console = new TestConsole();
        console.Profile.Width = 2000;
        console.Write(SystemPromptSummary.SkillsTab(Facts(catalog: [haiku])));

        string[] lines = console.Output.Split('\n');
        Assert.Equal(RuleLine("── Skills ── on, 1 skill", 2000), lines[0]);
        Assert.Equal("  " + SkillsPrompt.Directive, lines[1]);   // 2026-11-08, the review
        Assert.Equal(" ", lines[2]);
        Assert.Equal(RuleLine("── haiku ── profile", 2000), lines[3]);
        Assert.Equal("  Writes haiku.", lines[4]);
        Assert.Equal("  " + haiku.FilePath, lines[5]);
    }

    [Fact]
    public void SkillsTab_NoneInstalled_SaysHowToAddOne_AndOff_TheRuleAlone()
    {
        using var console = new TestConsole();
        console.Profile.Width = 2000;
        console.Write(SystemPromptSummary.SkillsTab(Facts()));
        Assert.Equal([RuleLine("── Skills ── on, none installed", 2000), "  " + SkillsPrompt.DirectiveWithoutSkills, "  " + SystemPromptSummary.NoSkillsLine], console.Output.TrimEnd('\n').Split('\n'));

        using var off = new TestConsole();
        off.Profile.Width = 2000;
        off.Write(SystemPromptSummary.SkillsTab(Facts(skills: false)));
        Assert.Equal([RuleLine("── Skills ── off (agent skills is off)", 2000)], off.Output.TrimEnd('\n').Split('\n'));
    }

    /// <summary>A heading rule as a console <paramref name="width"/> cells wide prints it (2026-10-03): <paramref name="text"/>, a space, the rule to the edge.</summary>
    private static string RuleLine(string text, int width) => text + " " + new string(ScreenPane.RuleGlyph, width - TextCells.Width(text) - 1);

    private (IReadOnlyList<AIFunction> Clock, IReadOnlyList<AIFunction> Timers, IReadOnlyList<AIFunction> Files, IReadOnlyList<AIFunction> Memory) Tools()
    {
        Directory.CreateDirectory(_dir);
        var files = new NeonSidekick.Files.WorkingDirectory(() => _dir, _time);
        return (
            ChatScreen.ClockTools(_time),
            ChatScreen.TimerTools(new TimerBoard(_time, () => { })),
            ChatScreen.FileTools(files, () => true, _ => { }, () => new AppSettingsData()),
            ChatScreen.MemoryTools(new MemoryStore(_dir, _time)));
    }

    /// <summary>A group by its bare label: the groups are alphabetical since 2026-10-04, so a test names the one it means.</summary>
    private static ToolGroup G(IReadOnlyList<ToolGroup> groups, string label) => groups.Single(g => g.Label == label);

    /// <summary>2026-10-04 (the user's ask): the groups come out alphabetical by their bare label, any case, whatever the turn's order.</summary>
    [Fact]
    public void ToolGroups_AreAlphabetical_ByTheirLabel()
    {
        var (clock, timers, files, memory) = Tools();
        var web = ChatScreen.WebTools(new WebAccess(new HttpClient(new StubHttpMessageHandler()), new FakeHeadlessBrowser(), _time), new Files.WorkingDirectory(() => Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "unused"), _time), () => new AppSettingsData());
        var questions = ChatScreen.AskTools((_, _) => Task.FromResult<AskReply?>(null), () => new AppSettingsData());
        var catalog = new SkillCatalog(() => new SkillRoots(Path.Combine(_dir, "p"), Path.Combine(_dir, "g"), Path.Combine(_dir, "x")));
        var skills = ChatScreen.SkillTools(catalog, () => catalog.Roots, () => false);

        var commands = new AIFunction[] { new CommandEditorTool(() => NeonSidekick.CustomCommands.CustomCommandRoots.None, () => NeonSidekick.CustomCommands.CustomCommandScan.Empty, (_, _) => Task.FromResult(false)) };

        var groups = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, web: web, questions: questions, skills: skills, help: ChatScreen.HelpTools(), commands: commands);

        Assert.Equal(["Clock", SystemPromptSummary.CommandsGroup, "Files", NeonSidekick.Help.HelpText.GroupTitle, "Memory", "Questions", "Skills", "Timers", "Web"], groups.Select(g => g.Label));   // Commands since 2026-12-13
        Assert.Equal(groups.Select(g => g.Label).Order(StringComparer.OrdinalIgnoreCase), groups.Select(g => g.Label));
    }

    [Fact]
    public void ToolGroups_AreTheTurnsTools_InOrder_MemoryMarkedWhenOff()
    {
        var (clock, timers, files, memory) = Tools();

        var on = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Timers (3)"], on.Select(g => g.Title));   // alphabetical since 2026-10-04 (the user's ask)
        Assert.All(on, g => Assert.True(g.Offered));
        // An offered group's title is its name alone: no note for the pane's description column.
        Assert.Equal(on.Select(g => g.Name), on.Select(g => g.Title));
        Assert.All(on, g => Assert.Equal("", g.Note));
        Assert.Equal(["get_current_time", "shift_date", "date_difference"], on[0].Tools.Select(t => t.Name));
        Assert.Equal(["start_timer", "stop_timer", "list_timers"], on[3].Tools.Select(t => t.Name));
        Assert.Equal(FileToolNames.WithoutPdf, on[1].Tools.Select(t => t.Name));
        Assert.Equal([SaveMemoryTool.ToolName, RecallMemoryTool.ToolName], on[2].Tools.Select(t => t.Name));

        var off = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false);
        Assert.Equal("Memory (2) — not offered: memory mode is off", off[2].Title);
        // The title is the name and the note joined: the pane draws the two apart (2026-09-16).
        Assert.Equal("Memory (2)", off[2].Name);
        Assert.Equal(SystemPromptSummary.NotOffered(SystemPromptSummary.MemoryOffSuffix), off[2].Note);
        Assert.False(off[2].Offered);
        Assert.Equal(on.Where(g => g.Label != "Memory").Select(g => g.Title), off.Where(g => g.Label != "Memory").Select(g => g.Title));

        // Model › Offer tools off: every group not offered; memory's own reason first when it is off too.
        var none = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false);
        Assert.Equal(
            ["Clock (3) — not offered: Model › Offer tools is off", "Files (17) — not offered: Model › Offer tools is off", "Memory (2) — not offered: Model › Offer tools is off", "Timers (3) — not offered: Model › Offer tools is off"],
            none.Select(g => g.Title));
        Assert.All(none, g => Assert.False(g.Offered));
        Assert.Equal(on.Select(g => g.Tools), none.Select(g => g.Tools));
        var neither = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false, toolsEnabled: false);
        Assert.Equal("Memory (2) — not offered: memory mode is off", neither[2].Title);
        Assert.Equal(none.Where(g => g.Label != "Memory").Select(g => g.Title), neither.Where(g => g.Label != "Memory").Select(g => g.Title));

        // The web group (2026-09-15): after the files, before memory, marked when the setting Web tools is off; nothing when no list is given.
        var web = ChatScreen.WebTools(new WebAccess(new HttpClient(new StubHttpMessageHandler()), new FakeHeadlessBrowser(), _time), new Files.WorkingDirectory(() => Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "unused"), _time), () => new AppSettingsData());
        var withWeb = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Timers (3)", "Web (4)"], withWeb.Select(g => g.Title));
        Assert.Equal(["web_search", "web_fetch", "open_url", "download_file"], withWeb[4].Tools.Select(t => t.Name));
        Assert.All(withWeb, g => Assert.True(g.Offered));
        var webOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: false);
        Assert.Equal("Web (4) — not offered: web is off", G(webOff, "Web").Title);
        Assert.False(G(webOff, "Web").Offered);
        Assert.True(G(webOff, "Memory").Offered);
        var webNone = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: false);
        Assert.Equal("Web (4) — not offered: web is off", G(webNone, "Web").Title);
        Assert.Equal("Web (4) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true), "Web").Title);

        // The files group (2026-09-15): marked when the setting File tools is off, its own reason first like memory's and the web's.
        var filesOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: false);
        Assert.Equal(["Clock (3)", "Files (17) — not offered: file tools is off", "Memory (2)", "Timers (3)", "Web (4)"], filesOff.Select(g => g.Title));
        Assert.False(G(filesOff, "Files").Offered);
        Assert.True(G(filesOff, "Clock").Offered && G(filesOff, "Web").Offered && G(filesOff, "Memory").Offered);
        Assert.Equal(FileToolNames.WithoutPdf, G(filesOff, "Files").Tools.Select(t => t.Name));
        Assert.Equal("Files (17) — not offered: file tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: false), "Files").Title);

        // The questions group (2026-09-15): last, after memory, marked when the setting Ask user is off, else when the bottom pane is (its own reasons first); nothing when no list is given.
        var questions = ChatScreen.AskTools((_, _) => Task.FromResult<AskReply?>(null), () => new AppSettingsData());
        var withQuestions = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Questions (1)", "Timers (3)", "Web (4)"], withQuestions.Select(g => g.Title));
        Assert.Equal([AskUserTool.ToolName], G(withQuestions, "Questions").Tools.Select(t => t.Name));
        Assert.All(withQuestions, g => Assert.True(g.Offered));
        var noPane = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: false);
        Assert.Equal("Questions (1) — not offered: no pane", G(noPane, "Questions").Title);
        Assert.False(G(noPane, "Questions").Offered);
        Assert.True(G(noPane, "Memory").Offered);
        var askOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: false, paneOn: true);
        Assert.Equal("Questions (1) — not offered: ask user is off", G(askOff, "Questions").Title);
        Assert.False(G(askOff, "Questions").Offered);
        Assert.True(G(askOff, "Memory").Offered);
        // The setting's reason first, then the pane's, then Model › Offer tools.
        Assert.Equal("Questions (1) — not offered: ask user is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: false, paneOn: false), "Questions").Title);
        Assert.Equal("Questions (1) — not offered: no pane", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: false), "Questions").Title);
        Assert.Equal("Questions (1) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true), "Questions").Title);
        Assert.Equal(5, SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true).Count);

        // The skills group (2026-09-16): after memory, before the questions, marked when the setting Agent skills is off (its own reason first); nothing when no list is given.
        var catalog = new SkillCatalog(() => new SkillRoots(Path.Combine(_dir, "p"), Path.Combine(_dir, "g"), Path.Combine(_dir, "x")));
        var skills = ChatScreen.SkillTools(catalog, () => catalog.Roots, () => false);
        var withSkills = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Questions (1)", "Skills (2)", "Timers (3)", "Web (4)"], withSkills.Select(g => g.Title));
        Assert.Equal([LoadSkillTool.ToolName, SkillEditorTool.ToolName], G(withSkills, "Skills").Tools.Select(t => t.Name));
        Assert.All(withSkills, g => Assert.True(g.Offered));
        // A private conversation's withheld tool (2026-11-26, the review's #48/#49): noted with the private note, never "switched off in /tools".
        var withheld = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true,
            withheld: new HashSet<string>(StringComparer.Ordinal) { SkillEditorTool.ToolName });
        Assert.False(G(withheld, "Skills").Offers(SkillEditorTool.ToolName));
        Assert.True(G(withheld, "Skills").Offers(LoadSkillTool.ToolName));
        Assert.Equal(PrivateText.ToolsNote, G(withheld, "Skills").ToolNotes[SkillEditorTool.ToolName]);
        // command_editor's own private note (2026-12-13): withheld whatever Private learning says, so that's not its reason.
        var commandTools = new AIFunction[] { new CommandEditorTool(() => NeonSidekick.CustomCommands.CustomCommandRoots.None, () => NeonSidekick.CustomCommands.CustomCommandScan.Empty, (_, _) => Task.FromResult(false)) };
        var commandsWithheld = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, commands: commandTools,
            withheld: new HashSet<string>(StringComparer.Ordinal) { CommandEditorTool.ToolName });
        Assert.Equal(PrivateText.CommandToolsNote, G(commandsWithheld, SystemPromptSummary.CommandsGroup).ToolNotes[CommandEditorTool.ToolName]);
        Assert.Equal(PrivateText.CommandToolsNote, PrivateText.WithheldNote(CommandEditorTool.ToolName));
        Assert.Equal(PrivateText.ToolsNote, PrivateText.WithheldNote(SkillEditorTool.ToolName));
        var commandsOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, commands: commandTools,
            disabled: new HashSet<string>(StringComparer.Ordinal) { CommandEditorTool.ToolName });
        Assert.Contains(SystemPromptSummary.CommandEditorOffSuffix, G(commandsOff, SystemPromptSummary.CommandsGroup).ToolNotes[CommandEditorTool.ToolName]);
        var skillsOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: false);
        Assert.Equal("Skills (2) — not offered: agent skills is off", G(skillsOff, "Skills").Title);
        Assert.False(G(skillsOff, "Skills").Offered);
        Assert.True(G(skillsOff, "Memory").Offered && G(skillsOff, "Questions").Offered);
        Assert.Equal("Skills (2) — not offered: agent skills is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: false), "Skills").Title);
        Assert.Equal("Skills (2) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true), "Skills").Title);

        // The sessions group (2026-09-18): after the skills, before the questions, marked when the setting Session tools is off (its own reason first); nothing when no list is given.
        using var store = new NeonSidekick.Sessions.SessionStore(Path.Combine(_dir, "sessions"));
        var sessions = ChatScreen.SessionTools(store, () => new AppSettingsData(), () => null, TimeProvider.System);
        var withSessions = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Questions (1)", "Sessions (1)", "Skills (2)", "Timers (3)", "Web (4)"], withSessions.Select(g => g.Title));
        Assert.Equal([SessionManagerTool.ToolName], G(withSessions, "Sessions").Tools.Select(t => t.Name));
        Assert.All(withSessions, g => Assert.True(g.Offered));
        var sessionsOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: false);
        Assert.Equal("Sessions (1) — not offered: Session tools is off", G(sessionsOff, "Sessions").Title);
        Assert.False(G(sessionsOff, "Sessions").Offered);
        Assert.True(G(sessionsOff, "Skills").Offered && G(sessionsOff, "Questions").Offered);
        Assert.Equal("Sessions (1) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true), "Sessions").Title);

        // The MCP groups (2026-09-20): one per connected server after the sessions and before the questions, the setting MCP servers their switch, a disabled row naming /mcp.
        var echo = new EchoTool();
        var mcp = new List<McpServerTools> { new("docker", [new McpEchoStandIn("docker__echo"), new McpEchoStandIn("docker__fail")]), new("chrome", [new McpEchoStandIn("chrome__navigate")]) };
        var withMcp = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true, disabled: ToolsText.DisabledSet(["docker__fail"]), mcp: mcp, mcpEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "MCP chrome (1)", "MCP docker (1 of 2)", "Memory (2)", "Questions (1)", "Sessions (1)", "Skills (2)", "Timers (3)", "Web (4)"], withMcp.Select(g => g.Title));
        Assert.Equal(SettingsField.McpServers, G(withMcp, "MCP docker").Switch);
        Assert.Equal("not offered: switched off in /mcp", G(withMcp, "MCP docker").ToolNotes["docker__fail"]);
        Assert.False(G(withMcp, "MCP docker").Offers("docker__fail"));
        Assert.True(G(withMcp, "MCP docker").Offers("docker__echo"));
        Assert.True(G(withMcp, "MCP docker").Offered && G(withMcp, "MCP chrome").Offered);
        var mcpOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true, mcp: mcp, mcpEnabled: false);
        Assert.Equal("MCP docker (2) — not offered: MCP servers is off", G(mcpOff, "MCP docker").Title);
        Assert.False(G(mcpOff, "MCP docker").Offered && G(mcpOff, "MCP chrome").Offered);
        Assert.True(G(mcpOff, "Sessions").Offered && G(mcpOff, "Questions").Offered);
        Assert.Equal("MCP chrome (1) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true, mcp: mcp, mcpEnabled: true), "MCP chrome").Title);
        Assert.Equal("MCP ", SystemPromptSummary.McpGroupPrefix);
        Assert.Equal(8, SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true, mcp: [], mcpEnabled: true).Count);   // no server connected: no group
        _ = echo;
    }

    /// <summary>The Unix twin of <see cref="ToolGroups_AreTheTurnsTools_InOrder_MemoryMarkedWhenOff"/> (2026-10-06, the macOS build): no picture codecs, so thirteen file tools; only where there are none since a Mac has ImageIO (2026-10-07).</summary>
    [NoPictureCodecsFact]
    public void ToolGroups_AreTheTurnsTools_InOrder_MemoryMarkedWhenOff_Unix()
    {
        var (clock, timers, files, memory) = Tools();

        var on = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Timers (3)"], on.Select(g => g.Title));   // alphabetical since 2026-10-04 (the user's ask)
        Assert.All(on, g => Assert.True(g.Offered));
        // An offered group's title is its name alone: no note for the pane's description column.
        Assert.Equal(on.Select(g => g.Name), on.Select(g => g.Title));
        Assert.All(on, g => Assert.Equal("", g.Note));
        Assert.Equal(["get_current_time", "shift_date", "date_difference"], on[0].Tools.Select(t => t.Name));
        Assert.Equal(["start_timer", "stop_timer", "list_timers"], on[3].Tools.Select(t => t.Name));
        Assert.Equal(FileToolNames.WithoutPdf, on[1].Tools.Select(t => t.Name));
        Assert.Equal([SaveMemoryTool.ToolName, RecallMemoryTool.ToolName], on[2].Tools.Select(t => t.Name));

        var off = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false);
        Assert.Equal("Memory (2) — not offered: memory mode is off", off[2].Title);
        // The title is the name and the note joined: the pane draws the two apart (2026-09-16).
        Assert.Equal("Memory (2)", off[2].Name);
        Assert.Equal(SystemPromptSummary.NotOffered(SystemPromptSummary.MemoryOffSuffix), off[2].Note);
        Assert.False(off[2].Offered);
        Assert.Equal(on.Where(g => g.Label != "Memory").Select(g => g.Title), off.Where(g => g.Label != "Memory").Select(g => g.Title));

        // Model › Offer tools off: every group not offered; memory's own reason first when it is off too.
        var none = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false);
        Assert.Equal(
            ["Clock (3) — not offered: Model › Offer tools is off", "Files (17) — not offered: Model › Offer tools is off", "Memory (2) — not offered: Model › Offer tools is off", "Timers (3) — not offered: Model › Offer tools is off"],
            none.Select(g => g.Title));
        Assert.All(none, g => Assert.False(g.Offered));
        Assert.Equal(on.Select(g => g.Tools), none.Select(g => g.Tools));
        var neither = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false, toolsEnabled: false);
        Assert.Equal("Memory (2) — not offered: memory mode is off", neither[2].Title);
        Assert.Equal(none.Where(g => g.Label != "Memory").Select(g => g.Title), neither.Where(g => g.Label != "Memory").Select(g => g.Title));

        // The web group (2026-09-15): after the files, before memory, marked when the setting Web tools is off; nothing when no list is given.
        var web = ChatScreen.WebTools(new WebAccess(new HttpClient(new StubHttpMessageHandler()), new FakeHeadlessBrowser(), _time), new Files.WorkingDirectory(() => Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "unused"), _time), () => new AppSettingsData());
        var withWeb = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Timers (3)", "Web (4)"], withWeb.Select(g => g.Title));
        Assert.Equal(["web_search", "web_fetch", "open_url", "download_file"], withWeb[4].Tools.Select(t => t.Name));
        Assert.All(withWeb, g => Assert.True(g.Offered));
        var webOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: false);
        Assert.Equal("Web (4) — not offered: web is off", G(webOff, "Web").Title);
        Assert.False(G(webOff, "Web").Offered);
        Assert.True(G(webOff, "Memory").Offered);
        var webNone = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: false);
        Assert.Equal("Web (4) — not offered: web is off", G(webNone, "Web").Title);
        Assert.Equal("Web (4) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true), "Web").Title);

        // The files group (2026-09-15): marked when the setting File tools is off, its own reason first like memory's and the web's.
        var filesOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: false);
        Assert.Equal(["Clock (3)", "Files (17) — not offered: file tools is off", "Memory (2)", "Timers (3)", "Web (4)"], filesOff.Select(g => g.Title));
        Assert.False(G(filesOff, "Files").Offered);
        Assert.True(G(filesOff, "Clock").Offered && G(filesOff, "Web").Offered && G(filesOff, "Memory").Offered);
        Assert.Equal(FileToolNames.WithoutPdf, G(filesOff, "Files").Tools.Select(t => t.Name));
        Assert.Equal("Files (17) — not offered: file tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: false), "Files").Title);

        // The questions group (2026-09-15): last, after memory, marked when the setting Ask user is off, else when the bottom pane is (its own reasons first); nothing when no list is given.
        var questions = ChatScreen.AskTools((_, _) => Task.FromResult<AskReply?>(null), () => new AppSettingsData());
        var withQuestions = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Questions (1)", "Timers (3)", "Web (4)"], withQuestions.Select(g => g.Title));
        Assert.Equal([AskUserTool.ToolName], G(withQuestions, "Questions").Tools.Select(t => t.Name));
        Assert.All(withQuestions, g => Assert.True(g.Offered));
        var noPane = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: false);
        Assert.Equal("Questions (1) — not offered: no pane", G(noPane, "Questions").Title);
        Assert.False(G(noPane, "Questions").Offered);
        Assert.True(G(noPane, "Memory").Offered);
        var askOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: false, paneOn: true);
        Assert.Equal("Questions (1) — not offered: ask user is off", G(askOff, "Questions").Title);
        Assert.False(G(askOff, "Questions").Offered);
        Assert.True(G(askOff, "Memory").Offered);
        // The setting's reason first, then the pane's, then Model › Offer tools.
        Assert.Equal("Questions (1) — not offered: ask user is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: false, paneOn: false), "Questions").Title);
        Assert.Equal("Questions (1) — not offered: no pane", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: false), "Questions").Title);
        Assert.Equal("Questions (1) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true), "Questions").Title);
        Assert.Equal(5, SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true).Count);

        // The skills group (2026-09-16): after memory, before the questions, marked when the setting Agent skills is off (its own reason first); nothing when no list is given.
        var catalog = new SkillCatalog(() => new SkillRoots(Path.Combine(_dir, "p"), Path.Combine(_dir, "g"), Path.Combine(_dir, "x")));
        var skills = ChatScreen.SkillTools(catalog, () => catalog.Roots, () => false);
        var withSkills = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Questions (1)", "Skills (2)", "Timers (3)", "Web (4)"], withSkills.Select(g => g.Title));
        Assert.Equal([LoadSkillTool.ToolName, SkillEditorTool.ToolName], G(withSkills, "Skills").Tools.Select(t => t.Name));
        Assert.All(withSkills, g => Assert.True(g.Offered));
        var skillsOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: false);
        Assert.Equal("Skills (2) — not offered: agent skills is off", G(skillsOff, "Skills").Title);
        Assert.False(G(skillsOff, "Skills").Offered);
        Assert.True(G(skillsOff, "Memory").Offered && G(skillsOff, "Questions").Offered);
        Assert.Equal("Skills (2) — not offered: agent skills is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: false), "Skills").Title);
        Assert.Equal("Skills (2) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true), "Skills").Title);

        // The sessions group (2026-09-18): after the skills, before the questions, marked when the setting Session tools is off (its own reason first); nothing when no list is given.
        using var store = new NeonSidekick.Sessions.SessionStore(Path.Combine(_dir, "sessions"));
        var sessions = ChatScreen.SessionTools(store, () => new AppSettingsData(), () => null, TimeProvider.System);
        var withSessions = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "Memory (2)", "Questions (1)", "Sessions (1)", "Skills (2)", "Timers (3)", "Web (4)"], withSessions.Select(g => g.Title));
        Assert.Equal([SessionManagerTool.ToolName], G(withSessions, "Sessions").Tools.Select(t => t.Name));
        Assert.All(withSessions, g => Assert.True(g.Offered));
        var sessionsOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: false);
        Assert.Equal("Sessions (1) — not offered: Session tools is off", G(sessionsOff, "Sessions").Title);
        Assert.False(G(sessionsOff, "Sessions").Offered);
        Assert.True(G(sessionsOff, "Skills").Offered && G(sessionsOff, "Questions").Offered);
        Assert.Equal("Sessions (1) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true), "Sessions").Title);

        // The MCP groups (2026-09-20): one per connected server after the sessions and before the questions, the setting MCP servers their switch, a disabled row naming /mcp.
        var echo = new EchoTool();
        var mcp = new List<McpServerTools> { new("docker", [new McpEchoStandIn("docker__echo"), new McpEchoStandIn("docker__fail")]), new("chrome", [new McpEchoStandIn("chrome__navigate")]) };
        var withMcp = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true, disabled: ToolsText.DisabledSet(["docker__fail"]), mcp: mcp, mcpEnabled: true);
        Assert.Equal(["Clock (3)", "Files (17)", "MCP chrome (1)", "MCP docker (1 of 2)", "Memory (2)", "Questions (1)", "Sessions (1)", "Skills (2)", "Timers (3)", "Web (4)"], withMcp.Select(g => g.Title));
        Assert.Equal(SettingsField.McpServers, G(withMcp, "MCP docker").Switch);
        Assert.Equal("not offered: switched off in /mcp", G(withMcp, "MCP docker").ToolNotes["docker__fail"]);
        Assert.False(G(withMcp, "MCP docker").Offers("docker__fail"));
        Assert.True(G(withMcp, "MCP docker").Offers("docker__echo"));
        Assert.True(G(withMcp, "MCP docker").Offered && G(withMcp, "MCP chrome").Offered);
        var mcpOff = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true, mcp: mcp, mcpEnabled: false);
        Assert.Equal("MCP docker (2) — not offered: MCP servers is off", G(mcpOff, "MCP docker").Title);
        Assert.False(G(mcpOff, "MCP docker").Offered && G(mcpOff, "MCP chrome").Offered);
        Assert.True(G(mcpOff, "Sessions").Offered && G(mcpOff, "Questions").Offered);
        Assert.Equal("MCP chrome (1) — not offered: Model › Offer tools is off", G(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: false, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true, mcp: mcp, mcpEnabled: true), "MCP chrome").Title);
        Assert.Equal("MCP ", SystemPromptSummary.McpGroupPrefix);
        Assert.Equal(8, SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, toolsEnabled: true, web, webEnabled: true, filesEnabled: true, questions, askEnabled: true, paneOn: true, skills, skillsEnabled: true, sessions, sessionsEnabled: true, mcp: [], mcpEnabled: true).Count);   // no server connected: no group
        _ = echo;
    }

    /// <summary>A stand-in for an MCP tool with a name the groups read (the real adapter needs a connected client).</summary>
    private sealed class McpEchoStandIn(string name) : AIFunction
    {
        public override string Name => name;
        public override string Description => "A stand-in.";
        protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) => new("ok");
    }

    /// <summary>The vault rule (2026-09-22) rides while any vault tool is offered; no heading of its own since 2026-09-26 — the rules say it.</summary>
    [Fact]
    public void PromptSections_TheObsidianRule_RidesWhileAnyToolIsOffered_NoHeading()
    {
        var on = Facts() with { ObsidianEnabled = true, ObsidianTools = 8 };
        Assert.DoesNotContain(Headings(on), h => h.StartsWith("Obsidian", StringComparison.Ordinal));
        Assert.Equal(Headings(Facts()).Length, Headings(on).Length);
        Assert.Contains(Assistant.ObsidianRule, SystemPromptSummary.PromptSections(on)[1].Body);
        Assert.DoesNotContain(Assistant.ObsidianRule, SystemPromptSummary.PromptSections(on with { ObsidianTools = 0 })[1].Body);
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], obsidian: true), SystemPromptSummary.SystemPrompt(on));

        // The vault's README.md (2026-12-18): its sentence as the real prompt has it, gone with vault_read switched off or no vault tool offered.
        var readme = on with { ObsidianReadme = true };
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], obsidian: true, obsidianReadme: true), SystemPromptSummary.SystemPrompt(readme));
        Assert.Contains(Assistant.ObsidianReadmeRule, SystemPromptSummary.PromptSections(readme)[1].Body);
        Assert.False((readme with { DisabledTools = new HashSet<string> { VaultReadTool.ToolName } }).VaultReadme);
        Assert.False((readme with { ObsidianTools = 0 }).VaultReadme);
    }

    /// <summary>The SQL rule (2026-09-23), the Obsidian shape: it rides while any SQL tool is offered; no heading of its own since 2026-09-26.</summary>
    [Fact]
    public void PromptSections_TheSqlRule_RidesWhileAnyToolIsOffered_NoHeading()
    {
        var on = Facts() with { SqlEnabled = true, SqlTools = 6 };
        Assert.DoesNotContain(Headings(on), h => h.StartsWith("SQL", StringComparison.Ordinal));
        Assert.Equal(Headings(Facts()).Length, Headings(on).Length);
        Assert.Contains(Assistant.SqlRule, SystemPromptSummary.PromptSections(on)[1].Body);
        Assert.DoesNotContain(Assistant.SqlRule, SystemPromptSummary.PromptSections(on with { SqlTools = 0 })[1].Body);
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], sql: true), SystemPromptSummary.SystemPrompt(on));
    }

    [Fact]
    public void PromptSections_TheGitRule_RidesWhileAnyToolIsOffered_NoHeading()
    {
        // No GitLib tools heading since 2026-09-26, on or off: the rule in the rules is what the model reads.
        Assert.DoesNotContain(Headings(Facts(gitTools: 11)), h => h.StartsWith("Git", StringComparison.Ordinal));
        Assert.DoesNotContain(Headings(Facts() with { GitEnabled = false }), h => h.StartsWith("Git", StringComparison.Ordinal));
        // The rule rides the defaults only while a git tool is offered; it never names the two opt-in tools, so no variant.
        Assert.Contains(Assistant.GitRule, SystemPromptSummary.PromptSections(Facts(gitTools: 11))[1].Body);
        Assert.DoesNotContain(Assistant.GitRule, SystemPromptSummary.PromptSections(Facts())[1].Body);
        Assert.DoesNotContain(Assistant.GitRule, SystemPromptSummary.PromptSections(Facts(gitTools: 11) with { GitEnabled = false })[1].Body);
        Assert.DoesNotContain(GitDiscardTool.ToolName, Assistant.GitRule);
        Assert.DoesNotContain(GitDeleteTool.ToolName, Assistant.GitRule);
        Assert.Equal(Assistant.DefaultRules(false, true, git: true), SystemPromptSummary.PromptSections(Facts(gitTools: 11))[1].Body);
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], git: true), SystemPromptSummary.SystemPrompt(Facts(gitTools: 11)));
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: []), SystemPromptSummary.SystemPrompt(Facts()));
    }

    [Fact]
    public void PromptSections_TheShellRule_RidesWhileTheToolIsOffered_NoHeading()
    {
        // No Shell tools heading since 2026-09-26, on or off.
        Assert.DoesNotContain(Headings(Facts(shellTools: 1)), h => h.StartsWith("Shell", StringComparison.Ordinal));
        Assert.DoesNotContain(Headings(Facts() with { ShellEnabled = false }), h => h.StartsWith("Shell", StringComparison.Ordinal));
        // The rule rides the defaults only while the tool is offered, after the git sentence.
        Assert.Contains(Assistant.ShellRuleFor(police: true), SystemPromptSummary.PromptSections(Facts(shellTools: 1))[1].Body);
        Assert.DoesNotContain(Assistant.ShellRuleFor(police: true), SystemPromptSummary.PromptSections(Facts())[1].Body);
        Assert.DoesNotContain(Assistant.ShellRuleFor(police: true), SystemPromptSummary.PromptSections(Facts(shellTools: 1) with { ShellEnabled = false })[1].Body);
        Assert.Equal(Assistant.DefaultRules(false, true, git: true, shell: true), SystemPromptSummary.PromptSections(Facts(gitTools: 11, shellTools: 1))[1].Body);
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], shell: true), SystemPromptSummary.SystemPrompt(Facts(shellTools: 1)));
        // The head follows the setting Shell police (2026-09-22): off, the unpoliced rule, which says nothing about where a command may reach.
        Assert.Contains(Assistant.ShellRuleFor(police: false), SystemPromptSummary.PromptSections(Facts(shellTools: 1, shellPolice: false))[1].Body);
        Assert.DoesNotContain("under it", SystemPromptSummary.PromptSections(Facts(shellTools: 1, shellPolice: false))[1].Body);
        Assert.Equal(Assistant.DefaultRules(false, true, git: true, shell: true, police: false), SystemPromptSummary.PromptSections(Facts(gitTools: 11, shellTools: 1, shellPolice: false))[1].Body);
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], shell: true, police: false), SystemPromptSummary.SystemPrompt(Facts(shellTools: 1, shellPolice: false)));

        // The database rules' shell clause follows the Databases check (2026-12-04): dropped with it off or the police off, kept with no shell.
        var sqlite = Facts(shellTools: 1) with { SqliteEnabled = true, SqliteTools = 2 };
        Assert.True(sqlite.DatabasesPoliced);
        Assert.Contains(Assistant.SqliteRule, SystemPromptSummary.SystemPrompt(sqlite));
        Assert.False((sqlite with { ShellPoliceDatabases = false }).DatabasesPoliced);
        Assert.Contains(Assistant.SqliteRuleUnpoliced, SystemPromptSummary.SystemPrompt(sqlite with { ShellPoliceDatabases = false }));
        Assert.DoesNotContain(Assistant.SqliteRule, SystemPromptSummary.SystemPrompt(sqlite with { ShellPoliceDatabases = false }));
        Assert.False((sqlite with { ShellPolice = false }).DatabasesPoliced);
        Assert.True((sqlite with { ShellTools = 0, ShellPoliceDatabases = false }).DatabasesPoliced);
        Assert.Contains(Assistant.SqliteRule, SystemPromptSummary.SystemPrompt(sqlite with { ShellTools = 0, ShellPoliceDatabases = false }));
        Assert.True(Facts(shellPolice: false).Police);   // the police rides the shell rule alone: no shell tool, the default holds
        Assert.False(Facts(shellTools: 1, shellPolice: false).Police);
        // Shell › Prefer native tools (2026-09-26): its sentence after the shell rule, as the turn sends it; nothing without a shell tool.
        Assert.Equal(Assistant.DefaultRules(false, true, git: true, shell: true, native: true), SystemPromptSummary.PromptSections(Facts(gitTools: 11, shellTools: 1) with { ShellNative = true })[1].Body);
        Assert.Contains(Assistant.ShellNativeRule(files: true, git: true, web: false, sql: false), SystemPromptSummary.PromptSections(Facts(gitTools: 11, shellTools: 1) with { ShellNative = true })[1].Body);
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], shell: true, native: true), SystemPromptSummary.SystemPrompt(Facts(shellTools: 1) with { ShellNative = true }));
        Assert.False((Facts() with { ShellNative = true }).Native);
    }

    [Fact]
    public void PromptSections_TheMcpRule_RidesWhileAnyToolIsOffered_NoHeading()
    {
        // No MCP servers heading since 2026-09-26, on or off.
        Assert.DoesNotContain(Headings(Facts() with { McpTools = 14 }), h => h.StartsWith("MCP", StringComparison.Ordinal));
        Assert.DoesNotContain(Headings(Facts() with { McpEnabled = false }), h => h.StartsWith("MCP", StringComparison.Ordinal));
        // The rule rides the defaults only while something is offered.
        Assert.Contains(Assistant.McpRule, SystemPromptSummary.PromptSections(Facts() with { McpTools = 1 })[1].Body);
        Assert.DoesNotContain(Assistant.McpRule, SystemPromptSummary.PromptSections(Facts() with { McpTools = 0 })[1].Body);
        Assert.DoesNotContain(Assistant.McpRule, SystemPromptSummary.PromptSections(Facts() with { McpEnabled = false, McpTools = 1 })[1].Body);
        Assert.Equal(SystemPromptSummary.PromptSections(Facts() with { McpTools = 1 })[1].Body, Assistant.DefaultRules(false, true, mcp: true));
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], mcp: true), SystemPromptSummary.SystemPrompt(Facts() with { McpTools = 1 }));
    }

    /// <summary>
    /// The servers' notes (2026-11-19, feature idea #59): their own block after the skills, ahead of the plan directive, each fenced; the
    /// Prompt tab's entry the same block, so the joined sections stay the prompt; none without MCP's gate (tools off, MCP off, no tool),
    /// in plan mode, or with no notes. A custom operata.md keeps them.
    /// </summary>
    [Fact]
    public void TheMcpNotes_AreTheirOwnSection_UnderTheMcpGate_AndStayTheSystemPrompt()
    {
        IReadOnlyList<Mcp.McpServerNote> notes = [new("github", "Use search before create."), new("notes", "Titles are unique.")];
        var facts = Facts() with { McpTools = 3, McpNotes = notes };

        var sections = SystemPromptSummary.PromptSections(facts);
        var entry = Assert.Single(sections, s => s.Label == SystemPromptSummary.McpNotesLabel);
        Assert.Equal(Mcp.McpText.NotesSection(notes), entry.Body);
        Assert.Equal(SystemPromptSummary.McpNotesStatus(2, "Use search before create.".Length + "Titles are unique.".Length), entry.Status);
        Assert.Equal(
            string.Join("\n\n", sections.Where(s => s.InPrompt).Select(s => s.Body)),
            SystemPromptSummary.SystemPrompt(facts));
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [], mcp: true, mcpNotes: notes), SystemPromptSummary.SystemPrompt(facts));
        Assert.EndsWith(Mcp.McpText.NotesSection(notes), Assistant.SystemPrompt(false, [], skills: [], mcp: true, mcpNotes: notes));
        Assert.Contains("\ngithub: ⟪Use search before create.⟫", entry.Body);

        Assert.DoesNotContain(SystemPromptSummary.PromptSections(facts with { ToolsEnabled = false }), s => s.Label == SystemPromptSummary.McpNotesLabel);
        Assert.DoesNotContain(SystemPromptSummary.PromptSections(facts with { McpEnabled = false }), s => s.Label == SystemPromptSummary.McpNotesLabel);
        Assert.DoesNotContain(SystemPromptSummary.PromptSections(facts with { McpTools = 0 }), s => s.Label == SystemPromptSummary.McpNotesLabel);
        Assert.DoesNotContain(SystemPromptSummary.PromptSections(facts with { McpNotes = [] }), s => s.Label == SystemPromptSummary.McpNotesLabel);
        Assert.DoesNotContain(Mcp.McpText.NotesHeading, SystemPromptSummary.SystemPrompt(facts with { ToolsEnabled = false }));
        Assert.DoesNotContain(Mcp.McpText.NotesHeading, Assistant.SystemPrompt(false, [], skills: [], mcp: false, mcpNotes: notes));
        Assert.DoesNotContain(Mcp.McpText.NotesHeading, Assistant.SystemPrompt(false, [], tools: false, skills: [], mcp: true, mcpNotes: notes));

        // A custom operata.md loses the MCP rule sentence, never the notes.
        string custom = Assistant.SystemPrompt(false, [], operatingRules: "Answer in haiku.", skills: [], mcp: true, mcpNotes: notes);
        Assert.DoesNotContain(Assistant.McpRule, custom);
        Assert.Contains(Mcp.McpText.NotesSection(notes), custom);
    }

    [Fact]
    public void ToolLines_AndToolsTab_NameEveryTool_WithItsDescription()
    {
        var (clock, timers, files, memory) = Tools();
        var groups = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true);

        string[] lines = SystemPromptSummary.ToolLines(groups).ToArray();
        Assert.Equal(4 + 25, lines.Length);   // the Office converters 2026-10-29; read_office 2026-10-28; 23 tools until restore went, 2026-10-01; two more with the image tools, 2026-10-04; three fewer since they left the file tools for Image, 2026-10-10
        Assert.Equal("Clock (3)", lines[0]);
        Assert.Equal("  " + "get_current_time".PadRight(22) + clock[0].Description, lines[1]);
        Assert.Equal("Memory (2)", lines[^7]);   // Timers last since the groups went alphabetical (2026-10-04)
        Assert.Equal("  " + "save_memory".PadRight(22) + memory[0].Description, lines[^6]);
        Assert.Equal("  " + "recall_memory".PadRight(22) + memory[1].Description, lines[^5]);
        Assert.Equal("Timers (3)", lines[^4]);

        using var console = new TestConsole();
        console.Profile.Width = 1200;   // wide enough that no description wraps (patch_file the longest; 900 until the write guard's clause, 2026-10-22)
        console.Write(SystemPromptSummary.ToolsTab(groups));
        string output = console.Output;
        foreach (var tool in clock.Concat(timers).Concat(files).Concat(memory))
        {
            Assert.Contains("\n  " + tool.Name + "  ", "\n" + output);
            Assert.Contains(tool.Description, output);
        }

        // A grid per group, every name column as wide as the longest tool name of all (2026-10-03; one grid for every
        // group since 2026-09-16): the description column starts at the same place under every heading — measured,
        // never a literal width — two cells in under the rule.
        int column = SystemPromptSummary.BodyIndent + groups.SelectMany(g => g.Tools).Max(t => t.Name.Length) + SlashCommands.HelpColumnGap;
        string[] rendered = output.TrimEnd('\n').Split('\n').Select(l => l.TrimEnd()).ToArray();
        Assert.Equal(RuleLine("── Clock · 3", 1200), rendered[0]);
        Assert.Equal(("  get_current_time").PadRight(column) + clock[0].Description, rendered[1]);
        Assert.Equal("", rendered[4]);   // a one-space row parts the groups
        Assert.Equal(RuleLine("── Files · 17", 1200), rendered[5]);
        Assert.Equal("  get_working_directory".PadRight(column) + files[0].Description, rendered[6]);
        Assert.Equal(RuleLine("── Memory · 2", 1200), rendered[24]);   // a row later with read_office, 2026-10-28; two rows later with the image tools, 2026-10-04; three sooner since they left for Image, 2026-10-10
        Assert.Equal("  save_memory".PadRight(column) + memory[0].Description, rendered[25]);
        Assert.Equal("  recall_memory".PadRight(column) + memory[1].Description, rendered[26]);
        Assert.Equal(RuleLine("── Timers · 3", 1200), rendered[^4]);
        foreach (var line in rendered.Where(l => l.Length > column && !l.StartsWith(SectionRule.Lead, StringComparison.Ordinal)))
        {
            Assert.Equal(' ', line[column - 1]);
            Assert.NotEqual(' ', line[column]);
        }

        // A group that is not offered: its reason dim on the rule after the count, never widening the name column.
        using var off = new TestConsole();
        off.Profile.Width = 400;
        off.Write(SystemPromptSummary.ToolsTab(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false)));
        Assert.Contains(RuleLine("── Memory · 2 ── " + SystemPromptSummary.NotOffered(SystemPromptSummary.MemoryOffSuffix), 400), off.Output.TrimEnd('\n').Split('\n').Select(l => l.TrimEnd()));

        // The heading keeps the section colour whether the group is offered or not (later on 2026-09-20,
        // the user's call, the /tools rule): the same escape sequence leads "Memory" on and off.
        using var ansi = new TestConsole();
        ansi.Profile.Width = 400;
        ansi.EmitAnsiSequences();
        ansi.Write(SystemPromptSummary.ToolsTab(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false)));
        string dimmed = ansi.Output;
        using var ansiOn = new TestConsole();
        ansiOn.Profile.Width = 400;
        ansiOn.EmitAnsiSequences();
        ansiOn.Write(SystemPromptSummary.ToolsTab(groups));
        static string Lead(string output, string heading) => output[(output.LastIndexOf('\n', output.IndexOf(heading, StringComparison.Ordinal)) + 1)..output.IndexOf(heading, StringComparison.Ordinal)];
        Assert.Equal(Lead(ansiOn.Output, "Memory"), Lead(dimmed, "Memory"));
        Assert.Equal(Lead(ansiOn.Output, "Clock"), Lead(dimmed, "Memory"));
        Assert.NotEqual(Lead(ansiOn.Output, "save_memory"), Lead(dimmed, "save_memory"));   // the rows under it still dim
    }

    /// <summary>The Unix twin of <see cref="ToolLines_AndToolsTab_NameEveryTool_WithItsDescription"/> (2026-10-06, the macOS build): no picture codecs, so thirteen file tools; only where there are none since a Mac has ImageIO (2026-10-07).</summary>
    [NoPictureCodecsFact]
    public void ToolLines_AndToolsTab_NameEveryTool_WithItsDescription_Unix()
    {
        var (clock, timers, files, memory) = Tools();
        var groups = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true);

        string[] lines = SystemPromptSummary.ToolLines(groups).ToArray();
        Assert.Equal(4 + 22, lines.Length);   // no picture tools off Windows
        Assert.Equal("Clock (3)", lines[0]);
        Assert.Equal("  " + "get_current_time".PadRight(22) + clock[0].Description, lines[1]);
        Assert.Equal("Memory (2)", lines[^7]);   // Timers last since the groups went alphabetical (2026-10-04)
        Assert.Equal("  " + "save_memory".PadRight(22) + memory[0].Description, lines[^6]);
        Assert.Equal("  " + "recall_memory".PadRight(22) + memory[1].Description, lines[^5]);
        Assert.Equal("Timers (3)", lines[^4]);

        using var console = new TestConsole();
        console.Profile.Width = 1200;   // wide enough that no description wraps (patch_file the longest; 900 until the write guard's clause, 2026-10-22)
        console.Write(SystemPromptSummary.ToolsTab(groups));
        string output = console.Output;
        foreach (var tool in clock.Concat(timers).Concat(files).Concat(memory))
        {
            Assert.Contains("\n  " + tool.Name + "  ", "\n" + output);
            Assert.Contains(tool.Description, output);
        }

        // A grid per group, every name column as wide as the longest tool name of all (2026-10-03; one grid for every
        // group since 2026-09-16): the description column starts at the same place under every heading — measured,
        // never a literal width — two cells in under the rule.
        int column = SystemPromptSummary.BodyIndent + groups.SelectMany(g => g.Tools).Max(t => t.Name.Length) + SlashCommands.HelpColumnGap;
        string[] rendered = output.TrimEnd('\n').Split('\n').Select(l => l.TrimEnd()).ToArray();
        Assert.Equal(RuleLine("── Clock · 3", 1200), rendered[0]);
        Assert.Equal(("  get_current_time").PadRight(column) + clock[0].Description, rendered[1]);
        Assert.Equal("", rendered[4]);   // a one-space row parts the groups
        Assert.Equal(RuleLine("── Files · 17", 1200), rendered[5]);
        Assert.Equal("  get_working_directory".PadRight(column) + files[0].Description, rendered[6]);
        Assert.Equal(RuleLine("── Memory · 2", 1200), rendered[24]);   // three rows sooner without the picture tools
        Assert.Equal("  save_memory".PadRight(column) + memory[0].Description, rendered[25]);
        Assert.Equal("  recall_memory".PadRight(column) + memory[1].Description, rendered[26]);
        Assert.Equal(RuleLine("── Timers · 3", 1200), rendered[^4]);
        foreach (var line in rendered.Where(l => l.Length > column && !l.StartsWith(SectionRule.Lead, StringComparison.Ordinal)))
        {
            Assert.Equal(' ', line[column - 1]);
            Assert.NotEqual(' ', line[column]);
        }

        // A group that is not offered: its reason dim on the rule after the count, never widening the name column.
        using var off = new TestConsole();
        off.Profile.Width = 400;
        off.Write(SystemPromptSummary.ToolsTab(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false)));
        Assert.Contains(RuleLine("── Memory · 2 ── " + SystemPromptSummary.NotOffered(SystemPromptSummary.MemoryOffSuffix), 400), off.Output.TrimEnd('\n').Split('\n').Select(l => l.TrimEnd()));

        // The heading keeps the section colour whether the group is offered or not (later on 2026-09-20,
        // the user's call, the /tools rule): the same escape sequence leads "Memory" on and off.
        using var ansi = new TestConsole();
        ansi.Profile.Width = 400;
        ansi.EmitAnsiSequences();
        ansi.Write(SystemPromptSummary.ToolsTab(SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: false)));
        string dimmed = ansi.Output;
        using var ansiOn = new TestConsole();
        ansiOn.Profile.Width = 400;
        ansiOn.EmitAnsiSequences();
        ansiOn.Write(SystemPromptSummary.ToolsTab(groups));
        static string Lead(string output, string heading) => output[(output.LastIndexOf('\n', output.IndexOf(heading, StringComparison.Ordinal)) + 1)..output.IndexOf(heading, StringComparison.Ordinal)];
        Assert.Equal(Lead(ansiOn.Output, "Memory"), Lead(dimmed, "Memory"));
        Assert.Equal(Lead(ansiOn.Output, "Clock"), Lead(dimmed, "Memory"));
        Assert.NotEqual(Lead(ansiOn.Output, "save_memory"), Lead(dimmed, "save_memory"));   // the rows under it still dim
    }

    /// <summary>Global skills off (2026-10-13): the Skills section's status says so beside the external count, and its body is the prompt's, the sentence naming no global scope.</summary>
    [Fact]
    public void Skills_GlobalOff_TheStatusSaysSo_AndTheBodyIsThePromptsOwn()
    {
        var haiku = new Skill("haiku", "Writes haiku. Use when asked for one.", SkillScope.Profile, @"D:\home\profiles\default\skills\haiku");
        var shared = new Skill("deploy", "Deploys the site.", SkillScope.External, @"C:\Users\x\.agents\skills\deploy");
        var facts = Facts(catalog: [haiku, shared]) with { GlobalSkills = false };

        var sections = SystemPromptSummary.PromptSections(facts);

        Assert.Equal("Skills — on, 2 skills (1 external, global off)", sections[4].Heading);
        Assert.Equal(SkillsPrompt.Section([haiku, shared], global: false), sections[4].Body);
        Assert.Equal("Skills — on, none installed (global off)", Headings(Facts(catalog: []) with { GlobalSkills = false })[4]);
        Assert.Equal(Assistant.SystemPrompt(false, [], skills: [haiku, shared], globalSkills: false), SystemPromptSummary.SystemPrompt(facts));
        Assert.Contains(SkillsPrompt.EditorSentenceProfileOnly, SystemPromptSummary.SystemPrompt(facts), StringComparison.Ordinal);
    }

    /// <summary><c>Timer tools</c> off (later on 2026-10-15): the Timers group not offered, its switch named; the facts drop the timer sentence.</summary>
    [Fact]
    public void ToolGroups_TimerToolsOff_TheGroupNamesItsSwitch_AndTheFactsDropTheTimerRule()
    {
        var (clock, timers, files, memory) = Tools();

        var off = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true, timersEnabled: false).Single(g => g.Title.StartsWith(ToolsText.TimersMenuTitle, StringComparison.Ordinal));
        var on = SystemPromptSummary.ToolGroups(clock, timers, files, memory, memoryEnabled: true).Single(g => g.Title.StartsWith(ToolsText.TimersMenuTitle, StringComparison.Ordinal));

        Assert.False(off.Offered);
        Assert.Equal("Timers (3) — not offered: " + SystemPromptSummary.TimersOffSuffix, off.Title);
        Assert.Equal(SettingsField.TimerTools, off.Switch);
        Assert.True(on.Offered);
        Assert.Equal("Timers (3)", on.Title);
        Assert.False(Facts() with { TimersEnabled = false } is { Timers: true });
        Assert.True(Facts().Timers);
    }

    /// <summary>
    /// Every group switch that drives a prompt sentence takes it out <see cref="SystemPromptFacts.Without"/> it (2026-11-02, the review's P2-8:
    /// the <c>/usage</c> Context tab's "off saves"), and a switch with no sentence of its own leaves the prompt as it was.
    /// </summary>
    [Fact]
    public void Without_EachGroupsSwitch_TakesItsSentencesOut()
    {
        var all = new SystemPromptFacts(null, null, null, Memory: true, Memories: ["Their name is Chris."], TtsOutput: false, SpeechReady: false,
            McpTools: 1, GitTools: 1, ShellTools: 1, ObsidianEnabled: true, ObsidianTools: 1, SqlEnabled: true, SqlTools: 1, HomeAssistantEnabled: true, HomeAssistantTools: 1,
            OracleEnabled: true, OracleTools: 1, MySqlEnabled: true, MySqlTools: 1, UncEnabled: true, UncTools: 1, DockerEnabled: true, DockerTools: 1, HelpTools: 1,
            SqliteEnabled: true, SqliteTools: 1, PostgresEnabled: true, PostgresTools: 1, WebEnabled: true, WebTools: 1, Download: true, Ask: new AskLimits(2, 5),
            SessionsEnabled: true, SessionTools: 1, ImagesEnabled: true, ImageTools: 1, AdvisorsEnabled: true, AdvisorTools: 1, ShoppingEnabled: true, ShoppingTools: 1,
            EventLogEnabled: true, EventLogTools: 1, Admin: AdminRules.Network | AdminRules.Services | AdminRules.Tasks | AdminRules.Directory | AdminRules.Monitors,
            DuckDbEnabled: true, DuckDbTools: 1);
        string prompt = SystemPromptSummary.SystemPrompt(all);
        SettingsField[] sentences =
        [
            SettingsField.FileTools, SettingsField.WebTools, SettingsField.AskUser, SettingsField.SessionTool, SettingsField.MemoryMode, SettingsField.McpServers,
            SettingsField.GitLibTools, SettingsField.ShellCommandPolicy, SettingsField.ObsidianTools, SettingsField.SqlTools, SettingsField.OracleTools,
            SettingsField.MySqlTools, SettingsField.SqliteTools, SettingsField.DuckDbTools, SettingsField.PostgresTools, SettingsField.UncTools,
            SettingsField.DockerTools, SettingsField.EventLogTools, SettingsField.HomeAssistantTools, SettingsField.ShoppingTools, SettingsField.Advisors,
            SettingsField.ImageTools, SettingsField.TimerTools, SettingsField.ClockTools, SettingsField.HelpTools, SettingsField.NetworkTools,
            SettingsField.ServiceTools, SettingsField.TaskTools, SettingsField.DirectoryTools, SettingsField.MonitorTools,
        ];

        Assert.All(sentences, field => Assert.True(SystemPromptSummary.SystemPrompt(all.Without(field)).Length < prompt.Length, field.ToString()));
        Assert.All([SettingsField.ComfyTools, SettingsField.PrintTools, SettingsField.CameraTools, SettingsField.ScreenTools, SettingsField.YouTubeTools],
            field => Assert.Same(all, all.Without(field)));
    }

    /// <summary>A group switched off takes its mention sign out of the sentence (2026-12-29); % stays while one database family is left.</summary>
    [Fact]
    public void Without_AGroup_TakesItsMentionSignOut()
    {
        const MentionSigns Every = MentionSigns.File | MentionSigns.Skill | MentionSigns.Tool | MentionSigns.Database | MentionSigns.Share | MentionSigns.Workflow;
        var all = new SystemPromptFacts(null, null, null, Memory: false, Memories: [], TtsOutput: false, SpeechReady: false,
            SqlEnabled: true, SqlTools: 1, DuckDbEnabled: true, DuckDbTools: 1, UncEnabled: true, UncTools: 1, Mentions: Every);

        Assert.EndsWith(" " + Assistant.MentionRule(Every), SystemPromptSummary.SystemPrompt(all with { SkillsEnabled = false }), StringComparison.Ordinal);
        Assert.Equal(Every & ~MentionSigns.File, all.Without(SettingsField.FileTools).Mentions);
        Assert.Equal(Every & ~MentionSigns.Skill, all.Without(SettingsField.AgentSkills).Mentions);
        Assert.Equal(Every & ~MentionSigns.Share, all.Without(SettingsField.UncTools).Mentions);
        Assert.Equal(Every & ~MentionSigns.Workflow, all.Without(SettingsField.ComfyTools).Mentions);
        Assert.Equal(Every, all.Without(SettingsField.SqlTools).Mentions);
        Assert.Equal(Every & ~MentionSigns.Database, all.Without(SettingsField.SqlTools).Without(SettingsField.DuckDbTools).Mentions);
        Assert.DoesNotContain("In the user's message, @path", SystemPromptSummary.SystemPrompt(all with { ToolsEnabled = false }), StringComparison.Ordinal);
    }

    /// <summary>
    /// The Prompt tab renders its text as Markdown (2026-11-29, Item #25, the user's pick): no <c>#</c> or <c>-</c> left, a link as
    /// <c>text (url)</c>, a hidden link-definition line warned of, the warning ending at "hidden text." since the source toggle went (2026-12-13).
    /// </summary>
    [Fact]
    public void PromptTab_RendersMarkdown_AHiddenLineWarned()
    {
        static string Draw(Spectre.Console.Rendering.IRenderable shown)
        {
            using var console = new TestConsole();
            console.Profile.Width = 200;
            console.Write(shown);
            return console.Output;
        }

        const string Persona = "# Neon\n\n- short answers\n\nSee [x](http://e.example).\n\n[//]: # (secret)\n";
        string rendered = Draw(SystemPromptSummary.PromptTab(Facts(persona: Persona)));
        Assert.DoesNotContain("# Neon", rendered);
        Assert.Contains("Neon", rendered);
        Assert.DoesNotContain("- short answers", rendered);
        Assert.Contains("short answers", rendered);
        Assert.Contains("x (http://e.example)", rendered);
        Assert.Contains(SkillsText.HiddenLinesWarning(1, source: false), rendered);
        Assert.DoesNotContain("secret", rendered);
        Assert.DoesNotContain("for source", rendered);

        var project = ProjectFacts(Facts(project: new ProjectNotes("NEON.md", "## Build\n\n- run `build.ps1`")), present: true);
        Assert.DoesNotContain("## Build", Draw(SystemPromptSummary.ProjectTab(project)));
        Assert.Contains("Build", Draw(SystemPromptSummary.ProjectTab(project)));
    }

    // ── The Project tab (2026-11-28, Item #18 of the /usage cleanup) ─────────────

    private static ProjectTabFacts ProjectFacts(SystemPromptFacts prompt, int? cut = null, IReadOnlyList<string>? others = null, bool present = false) =>
        new(prompt, Path.Combine("C:", "repo"), Path.Combine("C:", "repo", "NEON.md"), cut, others ?? [], present);

    private static string ProjectTabText(ProjectTabFacts facts)
    {
        using var console = new TestConsole();
        console.Profile.Width = 200;
        console.Write(SystemPromptSummary.ProjectTab(facts));
        return console.Output;
    }

    /// <summary>With notes: the heading with the status and tokens, the path, then the body as the prompt carries it; a cut and the other files said.</summary>
    [Fact]
    public void ProjectTab_WithNotes_ShowsThePath_TheBody_TheCut_AndTheOtherFiles()
    {
        var prompt = Facts(project: new ProjectNotes("NEON.md", "Build with build.ps1."));
        var lines = SystemPromptSummary.ProjectLines(ProjectFacts(prompt, cut: 21_503, others: ["CLAUDE.md"])).ToArray();

        Assert.StartsWith("Project notes — NEON.md (21 chars) · ~", lines[0], StringComparison.Ordinal);
        Assert.EndsWith(" tokens", lines[0], StringComparison.Ordinal);
        Assert.Equal("  " + Path.Combine("C:", "repo", "NEON.md"), lines[1]);
        Assert.Equal("  Cut at 16,000 characters; the file has 21,503.", lines[2]);
        Assert.Equal("  CLAUDE.md is here too; only NEON.md is read.", lines[3]);
        Assert.Contains(lines, l => l.Contains("Build with build.ps1.", StringComparison.Ordinal));
        Assert.Equal("AGENTS.md and CLAUDE.md are here too; only NEON.md is read.", SystemPromptSummary.ProjectOthersLine(["AGENTS.md", "CLAUDE.md"], "NEON.md"));

        string tab = ProjectTabText(ProjectFacts(prompt));
        Assert.Contains("Build with build.ps1.", tab, StringComparison.Ordinal);
        Assert.DoesNotContain("Cut at", tab, StringComparison.Ordinal);
        Assert.DoesNotContain("here too", tab, StringComparison.Ordinal);
    }

    /// <summary>No notes file: the none line naming the folder; off: the status's reason alone, nothing under it.</summary>
    [Fact]
    public void ProjectTab_None_AndOff()
    {
        var none = SystemPromptSummary.ProjectLines(ProjectFacts(Facts())).ToArray();
        Assert.Equal(NoNotesHeading, none[0]);
        Assert.Equal("  " + SystemPromptSummary.NoProjectNotesLine(Path.Combine("C:", "repo")), none[1]);
        Assert.Equal(2, none.Length);

        var off = SystemPromptSummary.ProjectLines(ProjectFacts(Facts(projectFile: false))).ToArray();
        Assert.Equal(["Project notes — off (" + SystemPromptSummary.ProjectFileOffSuffix + ")"], off);
        Assert.Equal(none, SystemPromptSummary.ProjectLines(ProjectFacts(Facts(skills: false))).ToArray());   // Agent skills off: the notes still read (2026-11-30)
    }

    /// <summary>
    /// A notes file that's there but blank or unreadable (2026-11-29, the review of 48472034's #25): its own heading note, the path, the blank
    /// line and the others line naming the file itself, never the none line.
    /// </summary>
    [Fact]
    public void ProjectTab_ABlankFile_SaysSo_NotNone()
    {
        var lines = SystemPromptSummary.ProjectLines(ProjectFacts(Facts(), others: ["AGENTS.md"], present: true)).ToArray();

        Assert.Equal("Project notes — " + SystemPromptSummary.ProjectBlankNote("NEON.md"), lines[0]);
        Assert.Equal("  " + Path.Combine("C:", "repo", "NEON.md"), lines[1]);
        Assert.Equal("  " + SystemPromptSummary.ProjectBlankLine("NEON.md"), lines[2]);
        Assert.Equal("  AGENTS.md is here too; only NEON.md is read.", lines[3]);
        Assert.Equal(4, lines.Length);
        Assert.DoesNotContain(lines, l => l.Contains(SystemPromptSummary.NoProjectNotesLine(Path.Combine("C:", "repo")), StringComparison.Ordinal));
    }
}

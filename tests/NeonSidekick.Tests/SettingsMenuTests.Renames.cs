using NeonSidekick.App;
using NeonSidekick.Help;

namespace NeonSidekick.Tests;

/// <summary>
/// The 2026-12-12 renames (the user's asks, one tab at a time): rows that lost their tab's word, <see cref="SettingsMenu.QualifiedName"/> putting the
/// tab back anywhere but the tab, the sections merged or renamed, and the tabs that trim their title.
/// </summary>
public partial class SettingsMenuTests
{
    private static IReadOnlyList<(SettingsField First, string Title)> MenuSections(string menu) =>
        SettingsMenu.ToolsMenuSections[ToolsText.MenuTitles.ToList().IndexOf(menu)];

    private static IReadOnlyList<SettingsField> MenuFields(string menu) =>
        SettingsMenu.ToolsTabFields[ToolsText.MenuTitles.ToList().IndexOf(menu)];

    [Theory]
    [InlineData(SettingsField.EventLogComputersOffered, "Computers", "EventLog › Computers")]
    [InlineData(SettingsField.ServiceComputersOffered, "Computers", "Services › Computers")]
    [InlineData(SettingsField.TaskComputersOffered, "Computers", "Tasks › Computers")]
    [InlineData(SettingsField.WebSearchMethod, "Search method", "Web › Search method")]
    [InlineData(SettingsField.ShellPolice, "Police", "Shell › Police")]
    [InlineData(SettingsField.ShellCommandAllowed, "Allowed commands", "Shell › Allowed commands")]
    [InlineData(SettingsField.FileBrowserMode, "Hidden files", "File › Hidden files")]
    [InlineData(SettingsField.DiffMaxLines, "Edit diff max lines", "Interface › Edit diff max lines")]
    [InlineData(SettingsField.FileAtMention, "@ files", "Mentions › @ files")]   // 2026-12-28, the Mentions tab
    [InlineData(SettingsField.DatabasePercentMention, "% databases", "Mentions › % databases")]
    [InlineData(SettingsField.GitLibDiffMaxLines, "Diff max lines", "Git › Diff max lines")]
    [InlineData(SettingsField.HuggingFaceApiKey, "Access token", "HuggingFace › Access token")]
    [InlineData(SettingsField.LlmUrl, "Server", "Model › Server")]
    [InlineData(SettingsField.LlmModel, "Model ID", "Model › Model ID")]
    [InlineData(SettingsField.LlmToolCompactType, "Compact mid-turn", "Model › Compact mid-turn")]
    [InlineData(SettingsField.LlmPreserveThinking, "Preserve thinking", "Common › Preserve thinking")]   // 2026-12-18, the user's asks
    [InlineData(SettingsField.LlmReasoningEstimate, "Thinking estimate", "Common › Thinking estimate")]
    [InlineData(SettingsField.LlmSampling, "Sampling", "Common › Sampling")]
    [InlineData(SettingsField.LlmSamplingCards, "Sampling cards", "Common › Sampling cards")]
    [InlineData(SettingsField.LlmServers, "Saved servers", "Saved servers")]   // unique: bare everywhere
    [InlineData(SettingsField.KeepMessageHistory, "Message history", "Interface › Message history")]
    [InlineData(SettingsField.WebUiReach, "Reach", "Web UI › Reach")]
    [InlineData(SettingsField.CodeAuditPasses, "Max passes", "Plans › Code audit › Max passes")]   // three Max passes on Plans: the section too
    [InlineData(SettingsField.PlanGapPasses, "Max passes", "Plans › Gap review › Max passes")]
    [InlineData(SettingsField.RalphLoopStopTone, "Stop tone", "Plans › Ralph loop › Stop tone")]
    [InlineData(SettingsField.CodeAuditFocus, "Focus", "Plans › Focus")]                        // unique on its tab
    [InlineData(SettingsField.RalphLoopCheckpoint, "Checkpoint", "Plans › Checkpoint")]
    [InlineData(SettingsField.ClaudeCodeModel, "Model", "Anthropic › /claude command › Model")]   // SectionNamed: never the API's model
    [InlineData(SettingsField.AdvisorMaxToolIterations, "Max tool iterations", "Advisors › Max tool iterations")]
    [InlineData(SettingsField.ReflectionMode, "Writes", "Reflection › Writes")]   // /skills › Reflection (2026-12-12, the user's ask)
    [InlineData(SettingsField.ReflectionProfile, "Profile", "Reflection › Profile")]
    [InlineData(SettingsField.ReflectionEditsSupportingFiles, "Edit supporting files", "Reflection › Edit supporting files")]
    [InlineData(SettingsField.TtsHttpUrl, "TTS URL", "TTS URL")]   // the TTS tab trims its title itself: no tab added
    [InlineData(SettingsField.WebTools, "Web tools", "Web tools")]   // untouched: its FieldName
    [InlineData(SettingsField.ShellCommandPolicy, "Shell policy", "Shell policy")]
    public void QualifiedName_PutsTheTabBack_OffTheTab(SettingsField field, string label, string qualified)
    {
        Assert.Equal(label, SettingsMenu.FieldName(field));
        Assert.Equal(qualified, SettingsMenu.QualifiedName(field));
    }

    [Fact]
    public void QualifiedName_TellsEveryRepeatedLabel_Apart()
    {
        // The Computers rule (the user's pick): one label on several tabs, a different name off them.
        var shortened = SettingsMenu.Shortened.ToList();
        var qualified = shortened.Select(SettingsMenu.QualifiedName).ToList();
        Assert.Equal(qualified.Count, qualified.Distinct(StringComparer.Ordinal).Count());
        Assert.All(shortened, f => Assert.NotEqual(SettingsMenu.FieldName(f), SettingsMenu.QualifiedName(f)));
    }

    [Fact]
    public void TheToolsMenus_MergedAndRenamedSections()
    {
        Assert.Equal(["Files", "Checkpoints", "Browsing", "Limits", "Outside apps"], MenuSections(ToolsText.FileMenuTitle).Select(s => s.Title));
        Assert.Equal(SettingsField.FileBrowserMode, MenuSections(ToolsText.FileMenuTitle)[2].First);
        var file = MenuFields(ToolsText.FileMenuTitle).ToList();
        Assert.Equal([SettingsField.FileBrowserMode, SettingsField.FileTreeMaxLength, SettingsField.FileTreeShowSizes],
            file.Skip(file.IndexOf(SettingsField.FileBrowserMode)).Take(3));
        Assert.Equal(["Editing", "Outside apps"], MenuSections(ToolsText.ImageMenuTitle).Select(s => s.Title));   // Folders went 2026-12-13 (fixed picture folders)
        Assert.Equal(SettingsField.ImageEditor, MenuSections(ToolsText.ImageMenuTitle)[1].First);   // Edit output ends Editing
        Assert.Equal(["Access", "Searches"], MenuSections(ToolsText.EventLogTabTitle).Select(s => s.Title));
        Assert.Equal(["Access"], MenuSections(ToolsText.ServicesMenuTitle).Select(s => s.Title));
        Assert.Equal(["Access"], MenuSections(ToolsText.TasksMenuTitle).Select(s => s.Title));
        Assert.Equal(["Access"], MenuSections(ToolsText.DirectoryMenuTitle).Select(s => s.Title));
        Assert.Equal(["Shopping"], MenuSections(ToolsText.ShoppingMenuTitle).Select(s => s.Title));
    }

    [Fact]
    public void TheSettingsTabs_RenamedSections_AndOrder()
    {
        Assert.Equal(["Advisors", "Asking", "Threads and servers"], SettingsMenu.TabSections[SettingsTab.Advisors].Select(s => s.Title));
        Assert.Equal(["Server", "Guardrails", "Page"], SettingsMenu.TabSections[SettingsTab.WebUi].Select(s => s.Title));
        Assert.Contains(SettingsMenu.TabSections[SettingsTab.Plans], s => s.Title == "Gap reviews and code audits");
        Assert.Equal(["Connection"], SettingsMenu.TabSections[SettingsTab.OpenAI].Select(s => s.Title));
        Assert.Equal(["Anthropic API", "Claude Code", "/claude command"], SettingsMenu.TabSections[SettingsTab.Anthropic].Select(s => s.Title));
        Assert.Equal(SettingsField.AnthropicApi, SettingsMenu.TabFields[(int)SettingsTab.Anthropic][0]);
        Assert.Equal("Model", SettingsMenu.LlmTabTitle);
        var model = SettingsMenu.TabFields[(int)SettingsTab.Llm].ToList();
        Assert.Equal(SettingsField.LlmOneLocalModel, model[0]);
        Assert.Equal(model.IndexOf(SettingsField.LlmCompactType) + 1, model.IndexOf(SettingsField.LlmToolCompactType));   // end-turn and mid-turn side by side
    }

    [Fact]
    public void TheTabsThatTrimTheirTitle()
    {
        // The hosted providers' tabs trim since 2026-12-12 (the user's call); the Model tab never does (Model ID must not read "ID").
        Assert.True(SettingsMenu.KeepsWholeNames(SettingsMenu.LlmTabTitle));
        Assert.False(SettingsMenu.KeepsWholeNames(SettingsMenu.OpenAITabTitle));
        Assert.False(SettingsMenu.KeepsWholeNames(SettingsMenu.GeminiTabTitle));
        Assert.False(SettingsMenu.KeepsWholeNames(SettingsMenu.OpenRouterTabTitle));
        Assert.Equal("ID", SettingsMenu.RowName(SettingsField.LlmModel, SettingsMenu.LlmTabTitle));   // why the Model tab keeps its whole names
        // Anthropic trims each row that carries its title, the Claude Code rows whole; off the tab the names are whole.
        Assert.True(SettingsMenu.TrimsEachRow(SettingsMenu.AnthropicTabTitle));
        Assert.False(SettingsMenu.TrimsEachRow(ToolsText.AskTabTitle));   // never a /tools tab: "Ask user" would read "User"
        Assert.Equal("API key", SettingsMenu.RowName(SettingsField.AnthropicApiKey, SettingsMenu.AnthropicTabTitle));
        Assert.Equal("Claude Code executable", SettingsMenu.RowName(SettingsField.ClaudeCodeExecutable, SettingsMenu.AnthropicTabTitle));
        Assert.Equal("Anthropic API key", SettingsMenu.FieldName(SettingsField.AnthropicApiKey));
        Assert.Equal("OpenAI API key", SettingsMenu.FieldName(SettingsField.OpenAIApiKey));
        Assert.Equal("API key", SettingsMenu.RowName(SettingsField.OpenAIApiKey, SettingsMenu.OpenAITabTitle));
    }

    [Fact]
    public void Botchat_IsTheAgentsGroupsThirdTab()
    {
        // 2026-12-12 (the user's ask): no plain root tab is left; every root a group.
        Assert.Equal(["Client", "Local", "Frontier", "Agents"], SettingsMenu.StripTitles);
        Assert.Equal([SettingsTab.Advisors, SettingsTab.Plans, SettingsTab.BotChat], SettingsMenu.StripTabs[3]);
        Assert.All(Enumerable.Range(0, SettingsMenu.StripTitles.Count), s => Assert.True(SettingsMenu.IsGroup(s)));
        Assert.Equal(SettingsMenu.Title + " › Agents", SettingsMenu.GroupCrumb(SettingsTab.BotChat));
        Assert.Equal("/settings › Agents › Botchat › Botchat camera", HelpLocation.Of(SettingsField.BotChatCamera).Path);
    }
}

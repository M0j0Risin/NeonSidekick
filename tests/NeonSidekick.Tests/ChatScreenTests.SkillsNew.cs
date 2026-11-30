using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Skills;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/skills new &lt;name&gt; [--global]</c> and the pane's <c>draft with the model</c> on the screen (2026-11-30, Item #27, the user's ask).
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task SkillsNew_OpensAtTheDescription_ThenSavesAnEmptyProfileSkill()
    {
        CommandsPane();
        StepsWhenIdle([Line("/skills new code-review"), Line("Reviews code."), Key(Keys.Enter),   // the description, then save empty draft
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.Contains(SkillsText.NewFormCloseKeys, output);
        Assert.DoesNotContain(SkillsText.NewWhereTitle("code-review"), output);
        Assert.True(File.Exists(SkillFile("code-review")));
        Assert.Contains("description: Reviews code.", File.ReadAllText(SkillFile("code-review")), StringComparison.Ordinal);
        Assert.Equal([SkillFile("code-review")], _openedFiles);
    }

    [Fact]
    public async Task SkillsNew_Global_GoesToTheHomesSkills()
    {
        CommandsPane();
        StepsWhenIdle([Line("/skills new code-review --global"), Line("Reviews code."), Key(Keys.Enter), Key(Keys.Escape), Line("/exit")]);

        await RunAsync();

        Assert.True(File.Exists(GlobalSkillFile("code-review")));
        Assert.False(File.Exists(SkillFile("code-review")));
    }

    [Fact]
    public async Task SkillsNew_EscAtTheDescription_ClosesThePane_NothingWritten()
    {
        CommandsPane();
        StepsWhenIdle([Line("/skills new code-review"), Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.False(Directory.Exists(Path.GetDirectoryName(SkillFile("code-review"))));
        Assert.DoesNotContain(SkillsText.NewChoiceTitle("code-review"), output);
    }

    [Fact]
    public async Task SkillsNew_BadNamesUsageAndGlobalOff_AreErrors()
    {
        CommandsPane();
        _settings.Update(d => d.GlobalSkills = false);
        StepsWhenIdle([Line("/skills new Code-Review"), Line("/skills new"), Line("/skills new code review"), Line("/skills new x --profile"),
            Line("/skills new code-review --global"), Line("/exit")]);

        string output = await RunAsync();

        Assert.Contains("✗ " + SkillsText.NewBadNameError("Code-Review")[..40], output);
        Assert.Equal(3, output.Split("✗ " + SkillRecordText.SkillsUsageError[..40]).Length - 1);
        Assert.Contains("✗ " + SkillsText.NewGlobalOffError[..40], output);
        Assert.False(Directory.Exists(Path.GetDirectoryName(SkillFile("code-review"))));
    }

    [Fact]
    public void SkillsNewArgs_TheTwoForms_ElseTheUsage()
    {
        Assert.Null(ChatScreen.SkillsNewArgs("add x"));
        Assert.Equal(("code-review", false), ChatScreen.SkillsNewArgs("new code-review"));
        Assert.Equal(("code-review", true), ChatScreen.SkillsNewArgs("NEW code-review --Global"));
        Assert.Equal((null, false), ChatScreen.SkillsNewArgs("new"));
        Assert.Equal((null, false), ChatScreen.SkillsNewArgs("new code review"));
        Assert.Equal((null, false), ChatScreen.SkillsNewArgs("new x --profile"));
    }

    /// <summary>
    /// The draft: one request holding the name and description alone (no conversation), the call's instructions written, the request counted
    /// in Side runs as a skill draft.
    /// </summary>
    [Fact]
    public async Task SkillsNew_DraftWithTheModel_TheRequestHoldsTheNameAndDescriptionAlone()
    {
        CommandsPane();
        _chat.EnqueueText("Hi.");
        _chat.Enqueue(FakeChatClient.Call("d1", DraftSkillTool.AnswerName, new Dictionary<string, object?> { ["instructions"] = "Step 1. Read the diff." }), FakeChatClient.Usage(120, 40));
        StepsWhenIdle([Line("a private word"), Line("/skills new code-review"), Line("Reviews code."), Key(Keys.Down), Key(Keys.Enter),   // draft with the model
            Key(Keys.Escape), Line("/exit")]);

        await RunAsync();

        Assert.Contains("Step 1. Read the diff.", File.ReadAllText(SkillFile("code-review")), StringComparison.Ordinal);
        var draft = _chat.Requests[^1];
        Assert.Equal([ChatRole.System, ChatRole.User], draft.Select(m => m.Role));
        Assert.Equal(SkillDraftText.Request("code-review", "Reviews code."), draft[1].Text);
        Assert.DoesNotContain(draft, m => m.Text.Contains("a private word", StringComparison.Ordinal));
        Assert.Equal(1, _session.Usage.ReviewRequests(SideRequest.SkillDraft));
    }

    [Fact]
    public void SkillsNew_TheWebUiRefusesIt()
    {
        Assert.False(WebCommands.Check("/skills new x", new WebCommandSettings(Commands: true, FileTools: true, ObsidianTools: true)).Allowed);   // /skills is Never on the page
    }
}

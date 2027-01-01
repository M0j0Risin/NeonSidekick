using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Skills;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>A skill page's <c>improve</c> in <c>/skills</c> (2027-01-01, the user's ask): its prompt on the input line, and when it isn't there.</summary>
public sealed partial class ChatScreenTests
{
    /// <summary>A pane wide enough for the page, a profile skill and the tools on.</summary>
    private void SkillImproveFixture()
    {
        _settings.Update(d => { d.TtsOutput = false; d.AgentSkills = true; });
        _console.Profile.Height = 50;
        _console.Profile.Width = 200;
        _geometry = new ScreenGeometry(() => null);
        PutSkill(ProfileSkills, "haiku");
    }

    /// <summary>From the page's first row to <c>improve</c>: read off the screen as drawn, so the rows above it can change.</summary>
    private ConsoleKeyInfo[] DownToImprove()
    {
        string page = Output[Output.LastIndexOf(SkillsMenu.ScopeTitle("haiku"), StringComparison.Ordinal)..];
        var rows = page.Split('\n').Skip(1).Select(l => l.TrimStart(' ', '▸')).ToList();
        int at = rows.FindIndex(l => l.StartsWith(SkillText.ImproveWord + " ", StringComparison.Ordinal));
        Assert.True(at > 0, page);
        string[] words = ["profile ", "global ", "project ", SkillsText.ViewWord + " ", SkillsMenu.MoveWord + " ", SkillsMenu.CopyWord + " ", "convert ", "clone ", SkillsMenu.RenameWord + " "];
        return [.. Enumerable.Repeat(Keys.Down, rows.Take(at).Count(l => words.Any(w => l.StartsWith(w, StringComparison.Ordinal))))];
    }

    [Fact]
    public async Task Skills_Improve_PutsItsPromptOnTheInputLine_AfterADraft()
    {
        SkillImproveFixture();
        _chat.EnqueueText("I would change two things.");
        StepsWhenIdle(
            Line("/skills"),
            Key(Keys.Enter),   // haiku, where the pane opens
            input => input.Push(DownToImprove()),
            Key(Keys.Enter),
            Key(Keys.Enter),   // sent as it stands
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(SkillText.ImproveNote, output);
        Assert.StartsWith("Improve my haiku skill with skill_editor: load it, tell me what you would change and why, and save it only after I agree.", UserText(Assert.Single(_chat.Requests)), StringComparison.Ordinal);
        Assert.Contains(SkillEditorTool.ToolName, _chat.Options[0]!.Tools!.Select(t => t.Name));
        Assert.Contains(LoadSkillTool.ToolName, _chat.Options[0]!.Tools!.Select(t => t.Name));
    }

    /// <summary>A draft already typed is kept as <c>/commands</c>' use keeps it: Ctrl+Alt+S opens the pane over it, and ↑ brings it back after.</summary>
    [Fact]
    public async Task Skills_Improve_KeepsATypedDraft()
    {
        SkillImproveFixture();
        _chat.EnqueueText("Noted.");
        StepsWhenIdle(
            input => { PushText(input, "my draft"); input.Push(Keys.CtrlAlt(ConsoleKey.S)); },
            Key(Keys.Enter),
            input => input.Push(DownToImprove()),
            Key(Keys.Enter),   // improve: its prompt on the line
            Key(Keys.Enter),   // sent
            input => input.Push(Keys.Up, Keys.Up, Keys.Enter),   // past the prompt just sent, the draft
            Line("/exit"));
        _chat.EnqueueText("Noted again.");

        await RunAsync();

        Assert.Equal(2, _chat.Requests.Count);
        Assert.StartsWith(SkillText.ImprovePrompt("haiku").TrimEnd(), LastUserText(_chat.Requests[0]), StringComparison.Ordinal);
        Assert.StartsWith("my draft", LastUserText(_chat.Requests[1]), StringComparison.Ordinal);
    }

    /// <summary>A pane the reply ended under: its page opens then, and improve reaches the line the same.</summary>
    [Fact]
    public async Task Skills_Improve_OnAPaneTheReplyEndedUnder_ReachesTheLine()
    {
        SkillImproveFixture();
        _chat.EnqueueText("One ", "two.");
        _chat.EnqueueText("I would change two things.");
        bool opened = false;
        _chat.BeforeUpdateOf = async (_, update, _) =>
        {
            if (update == 1 && !opened)
            {
                opened = true;
                PushLine(_scripted!, "/skills");
                await WaitUntilAsync(() => Output.Contains(SkillsText.Label, StringComparison.Ordinal) && Output.Contains("haiku", StringComparison.Ordinal));
            }
        };
        int step = 0;
        StepsWhenIdle(Line("hi"), Key(Keys.Enter), Line("/exit"));
        var input = Scripted();
        Action idle = input.OnWait!;
        input.OnWait = () =>
        {
            if (step < 3 && Output.Contains(SettingsMenu.ReplyEndedNotice, StringComparison.Ordinal))
            {
                input.Push(step switch { 0 => [Keys.Enter], 1 => DownToImprove(), _ => [Keys.Enter] });
                step++;
                return;
            }

            idle();
        };

        await RunAsync();

        Assert.Equal(3, step);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.StartsWith(SkillText.ImprovePrompt("haiku").TrimEnd(), LastUserText(_chat.Requests[1]), StringComparison.Ordinal);
    }

    /// <summary>No row where the turn has no way to do it: a tool off, tools off, plan mode, a private conversation but under <c>Private learning</c>.</summary>
    [Theory]
    [InlineData("load_skill", false)]
    [InlineData("skill_editor", false)]
    [InlineData("tools", false)]
    [InlineData("plan", false)]
    [InlineData("private", false)]
    [InlineData("private learning", true)]
    public async Task Skills_Improve_ShowsOnlyWhereATurnCouldDoIt(string how, bool shown)
    {
        SkillImproveFixture();
        _chat.EnqueueText("What should it cover?");
        _settings.Update(d =>
        {
            d.ToolsDisabled = how is "load_skill" or "skill_editor" ? [how] : d.ToolsDisabled;
            d.LlmOfferTools = how != "tools";
            d.PrivateLearning = how == "private learning";
        });
        var steps = new List<Action<ScriptedInput>>();
        if (how == "plan")
        {
            steps.Add(Line("/plan Add a guide"));
        }
        else if (how.StartsWith("private", StringComparison.Ordinal))
        {
            steps.Add(Line("/private"));
        }

        steps.AddRange([Line("/skills"), Key(Keys.Enter), Key(Keys.Escape), Key(Keys.Escape), Line("/exit")]);
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(SkillsMenu.ScopeTitle("haiku"), output);
        Assert.Equal(shown, output.Contains(SkillText.ImproveNote, StringComparison.Ordinal));
    }
}

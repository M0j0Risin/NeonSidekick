using Microsoft.Extensions.AI;
using NeonSidekick.CustomCommands;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>command_editor</c> on the screen (2026-12-13, the user's idea and picks): every write asks Keep · View · Discard on the pane; the
/// <c>Command editor</c> row takes it out of the turn; <c>/commands</c>' improve puts its prompt on the input line.
/// </summary>
public sealed partial class ChatScreenTests
{
    private string ProfileCommand(string name) => Path.Combine(_settings.ProfileCustomCommandsDirectory, name + ".md");

    /// <summary>The model's create call, then the pane's <paramref name="answer"/> once the ask's title shows, then a reply.</summary>
    private void CommandEditorFixture(params ConsoleKeyInfo[] answer)
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);   // the pane: nothing can ask without it
        _chat.Enqueue(FakeChatClient.Call("c1", CommandEditorTool.ToolName, new Dictionary<string, object?>
        {
            ["action"] = "create", ["name"] = "standup", ["body"] = "A stand-up for $days days.", ["summary"] = "A daily stand-up.",
        }));
        _chat.EnqueueText("Done.");
        var input = Scripted();
        StepsWhenIdle(Line("make me a standup command"), Line("/exit"));
        var idle = input.OnWait!;
        bool answered = false;
        input.OnWait = () =>
        {
            if (_keys is { PendingLine.IsCompleted: false })
            {
                if (!answered && _console.Output.Contains(CustomCommandText.AskCreate("/standup"), StringComparison.Ordinal))
                {
                    answered = true;
                    input.Push(answer);
                }

                return;
            }

            idle();
        };
    }

    [Fact]
    public async Task CommandEditor_Keep_WritesTheCommand_AndTheLineSaysSo()
    {
        CommandEditorFixture(Keys.Enter);

        string output = await RunAsync();

        Assert.Contains("A daily stand-up.", output);   // the summary is the caption
        Assert.True(File.Exists(ProfileCommand("standup")), output);
        Assert.Contains(CustomCommandText.CreatedLine("/standup", CustomCommandScope.Profile), output);
        Assert.DoesNotContain("A stand-up for $days days.", output);   // a quiet tool: the body never reaches the transcript
    }

    [Fact]
    public async Task CommandEditor_Esc_Discards_AndNothingIsWritten()
    {
        CommandEditorFixture(Keys.Escape);

        string output = await RunAsync();

        Assert.False(File.Exists(ProfileCommand("standup")));
        Assert.Contains(CustomCommandText.DiscardedLine("/standup"), output);
        var result = _chat.Requests[1].SelectMany(m => m.Contents).OfType<FunctionResultContent>().Single(r => r.CallId == "c1");   // past the opening calls
        Assert.Contains(CustomCommandText.Discarded, result.Result?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CommandEditor_IsOffered_WithAPane_AndNotWhenItsRowIsOff()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One.").EnqueueText("Two.");
        StepsWhenIdle(Line("one"), input => { _settings.Update(d => d.ToolsDisabled = [CommandEditorTool.ToolName]); PushLine(input, "two"); }, Line("/exit"));

        await RunAsync();

        Assert.Contains(CommandEditorTool.ToolName, _chat.Options[0]!.Tools!.Select(t => t.Name));
        Assert.DoesNotContain(CommandEditorTool.ToolName, _chat.Options[1]!.Tools!.Select(t => t.Name));
    }

    [Fact]
    public async Task CommandEditor_WithNoPane_IsNeverOffered()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("One.");
        LinesWhenIdle("one", "/exit");

        await RunAsync();

        Assert.DoesNotContain(CommandEditorTool.ToolName, _chat.Options[0]!.Tools!.Select(t => t.Name));
    }

    [Fact]
    public async Task Commands_Improve_PutsItsPromptOnTheInputLine()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 200;
        _geometry = new ScreenGeometry(() => null);
        WriteCustomCommand("review", "---\ndescription: review a file\n---\nReview $ARGUMENTS.");
        _chat.EnqueueText("Improved.");
        StepsWhenIdle(
            Line("/commands"),
            Key(Keys.Down),    // 🪄 New with the model…
            Key(Keys.Down),    // /review
            Key(Keys.Enter),   // its page
            Key(Keys.Down),    // improve, under use
            Key(Keys.Enter),
            Key(Keys.Enter),   // sent as it stands
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(CustomCommandText.NewWithModelRow, output);
        Assert.StartsWith(CustomCommandText.ImprovePrompt("/review").TrimEnd(), UserText(Assert.Single(_chat.Requests)), StringComparison.Ordinal);
    }

    /// <summary>
    /// Plan mode withholds <c>command_editor</c>, so <c>/commands</c> offers neither 🪄 New with the model nor improve (2026-12-15, review #3 of the
    /// series over 3135cec9^..cf93067a): both sent a turn that could not write the command.
    /// </summary>
    [Fact]
    public async Task Commands_InPlanMode_OfferNothingTheModelWrites()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 200;
        _geometry = new ScreenGeometry(() => null);
        WriteCustomCommand("review", "---\ndescription: review a file\n---\nReview $ARGUMENTS.");
        _chat.EnqueueText("What should it cover?");
        StepsWhenIdle(
            Line("/plan Add a guide"),
            Line("/commands"),
            Key(Keys.Down),    // /review: no New with the model row above it
            Key(Keys.Enter),   // its page
            Key(Keys.Escape),
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain(CustomCommandText.NewWithModelRow, output);
        Assert.DoesNotContain(CustomCommandText.ImproveNote, output);
        Assert.Single(_chat.Requests);
    }
}

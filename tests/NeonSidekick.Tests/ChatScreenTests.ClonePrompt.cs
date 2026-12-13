using NeonSidekick.App;
using NeonSidekick.Prompts;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/commands</c> › a command › clone as prompt (2026-11-30, Item #30, the user's ask): the body alone becomes a prompt, asked first; the
/// description and frontmatter dropped, a live placeholder kept as written, an escaped one plain.
/// </summary>
public sealed partial class ChatScreenTests
{
    // The command page's walk to clone as prompt: use, move, copy, rename, edit, convert to skill, clone as skill, clone as prompt.
    private static readonly Action<ScriptedInput>[] ToCloneAsPrompt = [.. Enumerable.Repeat(Key(Keys.Down), 9)];   // past view (2026-12-08) and arguments (2026-12-12) to clone as prompt

    private IReadOnlyList<string> SavedPromptTexts() => new SavedPrompts(_settings.ProfileDirectory).List().Select(p => p.Text).ToList();

    [Fact]
    public async Task CustomCommand_CloneAsPrompt_SavesTheBodyAlone_AfterAYes()
    {
        CommandsPane();
        string path = WriteCustomCommand("story", "---\ndescription: make a draft\nargument-hint: <topic>\n---\nDraft $ARGUMENTS in three lines; keep \\$1 literal.");
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter), .. ToCloneAsPrompt, Key(Keys.Enter),
            Key(Keys.Down), Key(Keys.Enter),   // Yes
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.Equal(["Draft $ARGUMENTS in three lines; keep $1 literal."], SavedPromptTexts());
        Assert.True(File.Exists(path));
        Assert.Contains(ConvertText.CloneAsPromptQuestion("/story"), output);
        Assert.Contains(ConvertText.PromptPlaceholdersNote(["$ARGUMENTS"]), output);
        Assert.Contains(ConvertText.CommandClonedAsPromptNotice("/story", 1), output);
    }

    [Fact]
    public async Task CustomCommand_CloneAsPrompt_No_KeepsNothing()
    {
        CommandsPane();
        WriteCustomCommand("story", "---\ndescription: make a draft\n---\nDraft it.");
        new SavedPrompts(_settings.ProfileDirectory).Add("Something else.", out _);
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter), .. ToCloneAsPrompt, Key(Keys.Enter),
            Key(Keys.Enter),   // No, the cursor's row
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.Equal(["Something else."], SavedPromptTexts());
        Assert.Contains(ChatScreen.KeptNotice, output);
    }

    [Fact]
    public async Task CustomCommand_CloneAsPrompt_ATextSavedAlready_IsSaid_WithNoQuestion()
    {
        CommandsPane();
        WriteCustomCommand("story", "---\ndescription: make a draft\n---\nDraft it.");
        new SavedPrompts(_settings.ProfileDirectory).Add("Draft it.", out _);
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter), .. ToCloneAsPrompt, Key(Keys.Enter),
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.Equal(["Draft it."], SavedPromptTexts());
        Assert.Contains(ConvertText.AlreadyAPromptNotice("/story", 1), output);
        Assert.DoesNotContain(ConvertText.CloneAsPromptQuestion("/story"), output);
    }

    [Fact]
    public async Task CustomCommand_CloneAsPrompt_TooLong_IsRefused_WithoutTheErrorPrefix()
    {
        CommandsPane();
        WriteCustomCommand("long", "---\ndescription: a long one\n---\n" + new string('x', SavedPrompts.MaxLength + 1));
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter), .. ToCloneAsPrompt, Key(Keys.Enter),
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.Empty(SavedPromptTexts());
        string refusal = SavedPromptText.Refusal(SavedPromptOutcome.TooLong)!;
        Assert.Contains(refusal[SavedPromptText.ErrorPrefix.Length..], output);
        Assert.DoesNotContain(refusal, output);
    }

    [Fact]
    public void CloneAsPrompt_Strings_ArePinned()
    {
        Assert.Equal("clone as prompt", ConvertText.CloneAsPromptWord);
        Assert.Equal("📣 Clone /review as a prompt?", ConvertText.CloneAsPromptQuestion("/review"));
        Assert.Equal("📣 /review cloned as prompt 4", ConvertText.CommandClonedAsPromptNotice("/review", 4));
        Assert.Equal("Its $ARGUMENTS placeholder stays as written in the prompt.", ConvertText.PromptPlaceholdersNote(["$ARGUMENTS"]));
        Assert.Equal("/review has no text to make a prompt of", ConvertText.BlankPromptError("/review"));
        Assert.Equal("📣 /review's text is prompt 2 already", ConvertText.AlreadyAPromptNotice("/review", 2));
    }
}

using NeonSidekick.App;
using NeonSidekick.Skills;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/commands</c> › a command › convert or clone as a skill asks where (2026-11-30, Item #32, the user's ask): profile or global, the command's
/// own scope first; a global command under <i>Global skills</i> off makes a profile skill with no page, never a refusal.
/// </summary>
public sealed partial class ChatScreenTests
{
    private string GlobalSkillFile(string name) => Path.Combine(_settings.GlobalSkillsDirectory, name, SkillCatalog.FileName);

    private static readonly Action<ScriptedInput>[] ToCloneAsSkill = [.. Enumerable.Repeat(Key(Keys.Down), 8)];   // past view (2026-12-08) and arguments (2026-12-12)

    private static readonly Action<ScriptedInput>[] ToConvertToSkill = [.. Enumerable.Repeat(Key(Keys.Down), 7)];   // past view (2026-12-08) and arguments (2026-12-12)

    [Fact]
    public async Task CustomCommand_AGlobalCommand_WithGlobalSkillsOff_ClonesAsAProfileSkill_NoWherePage()
    {
        CommandsPane();
        _settings.Update(d => d.GlobalSkills = false);
        WriteCustomCommand("review", ReviewFile, global: true);
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter), .. ToCloneAsSkill, Key(Keys.Enter),
            Key(Keys.Down), Key(Keys.Enter),   // Yes
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.DoesNotContain(ConvertText.SkillWhereTitle("/review"), output);
        Assert.True(File.Exists(SkillFile("review")));
        Assert.Contains(ConvertText.CommandClonedNotice("/review", "review", SkillScope.Profile), output);
    }

    [Fact]
    public async Task CustomCommand_AGlobalCommand_AsksWhere_TheCursorOnGlobal_UpMakesAProfileSkill()
    {
        CommandsPane();
        WriteCustomCommand("review", ReviewFile, global: true);
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter), .. ToCloneAsSkill, Key(Keys.Enter),
            Key(Keys.Up), Key(Keys.Enter),       // where: profile (the cursor was on global)
            Key(Keys.Down), Key(Keys.Enter),     // Yes
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.Contains(ConvertText.SkillWhereTitle("/review"), output);
        Assert.True(File.Exists(SkillFile("review")));
        Assert.False(File.Exists(GlobalSkillFile("review")));
    }

    [Fact]
    public async Task CustomCommand_AGlobalCommand_EnterOnTheWherePage_KeepsItGlobal()
    {
        CommandsPane();
        WriteCustomCommand("review", ReviewFile, global: true);
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter), .. ToCloneAsSkill, Key(Keys.Enter),
            Key(Keys.Enter),                     // where: global, the command's own
            Key(Keys.Down), Key(Keys.Enter),     // Yes
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.True(File.Exists(GlobalSkillFile("review")));
        Assert.False(File.Exists(SkillFile("review")));
        Assert.Contains(ConvertText.CommandClonedNotice("/review", "review", SkillScope.Global), output);
    }

    [Fact]
    public async Task CustomCommand_EscOnTheWherePage_WritesNothing()
    {
        CommandsPane();
        WriteCustomCommand("review", ReviewFile);
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter), .. ToCloneAsSkill, Key(Keys.Enter),
            Key(Keys.Escape),                    // the where page: nothing written
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.Contains(ConvertText.SkillWhereTitle("/review"), output);
        Assert.DoesNotContain(ConvertText.CloneCommandQuestion("/review", "review"), output);
        Assert.False(File.Exists(SkillFile("review")));
    }

    [Fact]
    public async Task CustomCommand_ConvertingAGlobalCommand_ToAProfileSkill_SaysItNarrows()
    {
        CommandsPane();
        _settings.Update(d => { d.GlobalSkills = false; d.FileDeletesToRecycleBin = false; });
        WriteCustomCommand("review", ReviewFile, global: true);
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter), .. ToConvertToSkill, Key(Keys.Enter),
            Key(Keys.Escape),                    // the question: No (Esc)
            Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.Contains(ConvertText.NarrowerNote("skill"), output.Replace("\n", " ", StringComparison.Ordinal).Replace("  ", " ", StringComparison.Ordinal));
        Assert.False(File.Exists(SkillFile("review")));
    }
}

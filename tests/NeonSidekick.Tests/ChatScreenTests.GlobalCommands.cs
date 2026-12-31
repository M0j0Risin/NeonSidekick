using NeonSidekick.App;
using NeonSidekick.CustomCommands;
using NeonSidekick.Prompts;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The <c>Global commands</c> switch on the screen (2026-11-29, the user's ask): <c>/commands</c>' Options tab flips it; off, a global command is
/// neither listed nor run, <c>--global</c> is refused, and <c>/prompts</c>' m saves to the profile without asking.
/// </summary>
public sealed partial class ChatScreenTests
{
    [Fact]
    public async Task GlobalCommands_TheOptionsTab_FlipsIt_AndTheGlobalRowGoes()
    {
        CommandsPane();
        WriteCustomCommand("triage", "Triage it.", global: true);
        StepsWhenIdle(
            Line("/commands"),
            Key(Keys.Left),        // the strip wraps: Commands › all → Options
            Key(Keys.Char(' ')),   // Global commands: off
            Key(Keys.Right),       // Commands again (the strip wraps)
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.False(_settings.Current.GlobalCommands);
        Assert.Contains(CustomCommandText.OptionsTabTitle, output);
        PaneMessage.AssertOnRule(output, "Global commands: off", whole: false);
        string after = output[output.LastIndexOf("Global commands: off", StringComparison.Ordinal)..];
        Assert.DoesNotContain("/triage  Triage it. · global", after);
        Assert.Contains("/triage  Triage it. · global", output[..output.LastIndexOf("Global commands: off", StringComparison.Ordinal)]);
    }

    [Fact]
    public async Task GlobalCommandsOff_AGlobalCommand_IsNotRun_AndGlobalIsRefused()
    {
        _settings.Update(d => { d.TtsOutput = false; d.GlobalCommands = false; });
        WriteCustomCommand("triage", "Triage it.", global: true);
        PushLine("/triage");
        PushLine("/commands new fresh --global");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.DoesNotContain(_chat.Requests, r => (UserText(r) ?? "").Contains("Triage it.", StringComparison.Ordinal));
        Assert.Contains("  ✗ " + CustomCommandText.GlobalCommandsOff, output);
        Assert.False(File.Exists(Path.Combine(_settings.GlobalCustomCommandsDirectory, "fresh.md")));
        Assert.Empty(_openedFiles);
    }

    [Fact]
    public async Task GlobalCommandsOff_APromptsM_SavesToTheProfile_WithoutAsking()
    {
        _settings.Update(d => d.GlobalCommands = false);
        CommandsPane();
        SavePrompts("Summarize the diff.");
        var steps = new List<Action<ScriptedInput>> { Line("/prompts"), Key(Keys.Alt(SavedPromptText.AsCommandKey)) };
        steps.AddRange("sum".Select(c => Key(Keys.Char(c))));
        steps.AddRange([Key(Keys.Enter), Key(Keys.Escape), Line("/exit")]);   // the name; no scope page; the pane closed
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.DoesNotContain(SavedPromptText.AsCommandScopeTitle("sum"), output);
        Assert.True(File.Exists(Path.Combine(_settings.ProfileCustomCommandsDirectory, "sum.md")));
    }
}

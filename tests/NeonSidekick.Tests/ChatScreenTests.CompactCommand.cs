using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/compact</c>'s forms on the screen (2026-12-09, Item #22, the user's asks): <c>auto &lt;n|off&gt;</c> saved through the row's step, the same
/// value said already, a bad one the typed edit's error; bare <c>auto</c> lands on the row (its value printed without the pane); a plain word is
/// the usage, never a focus; the mid-turn class and the completion.
/// </summary>
public partial class ChatScreenTests
{
    private string AutoCompactSaved(int share) =>
        "  · " + SettingsMenu.SavedNotice(SettingsField.LlmAutoCompactPercent, new AppSettingsData { LlmAutoCompactPercent = share }, _settings.ProfileDirectory) + "\n";

    [Fact]
    public async Task CompactAuto_Saves_SaysAlready_AndRefusesOutOfRange()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/compact auto 75");
        PushLine("/compact auto 75%");
        PushLine("/compact auto 40");
        PushLine("/compact auto tests");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(75, _settings.Current.LlmAutoCompactPercent);
        Assert.Contains(AutoCompactSaved(75), output);
        Assert.Contains("  · LLM auto compact (%): already 75 %", output);
        Assert.Contains("LLM auto compact (%) must be off or 50 to 99 percent; keeping 75.", output);
        Assert.Equal(2, output.Split("must be off or 50 to 99 percent").Length - 1);   // 40 and tests alike
        Assert.Empty(_chat.Requests);
    }

    /// <summary>"Already" compares the raw saved number: over a saved 100 (shown 99) <c>auto 99</c> saves and mends the profile; over 99 it is already so; off saves 0.</summary>
    [Fact]
    public async Task CompactAuto_OverASaved100_Saves99_AndOffSavesZero()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmAutoCompactPercent = 100; });
        bool mended = false;
        StepsWhenIdle(
            Line("/compact auto 99"),
            input => { mended = _settings.Current.LlmAutoCompactPercent == 99; PushLine(input, "/compact auto 99"); },
            Line("/compact auto off"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.True(mended, "99 saved over 100");
        Assert.Contains(AutoCompactSaved(99), output);
        Assert.Contains("  · LLM auto compact (%): already 99 %", output);
        Assert.Equal(0, _settings.Current.LlmAutoCompactPercent);
        Assert.Contains(AutoCompactSaved(0), output);
    }

    /// <summary>Bare <c>auto</c> without the pane prints the row's value, never on/off; an Advisors landing still prints its switch line.</summary>
    [Fact]
    public async Task CompactAuto_Bare_WithoutThePane_PrintsTheRowsValue()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/compact auto");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · LLM auto compact (%): 90 %\n", output);
        Assert.DoesNotContain("LLM auto compact (%): on", output);
        Assert.Equal(ToolsText.SwitchStateLine(SettingsField.Advisors, new AppSettingsData()),
            Assert.Single(ToolsMenu.LandingLines(SettingsField.Advisors, new AppSettingsData(), "")));   // a toggle keeps its switch line
    }

    [Fact]
    public async Task CompactAuto_Bare_WithThePane_LandsOnTheRow()
    {
        ShellPaneFixture();
        StepsWhenIdle(Line("/compact auto"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("▸ LLM auto compact (%)", output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>A plain word, a bare focus, prune and summary are the usage, nothing compacted (2026-12-09: a plain word was a focus until then).</summary>
    [Fact]
    public async Task Compact_APlainWord_IsTheUsage_NothingCompacted()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/compact keep the notes");
        PushLine("/compact focus");
        PushLine("/compact prune");
        PushLine("/compact summary");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(4, output.Split("✗ " + CompactionText.CompactUsage).Length - 1);
        Assert.Empty(_chat.Requests);
    }

    [Theory]
    [InlineData("auto", MidTurnClass.Pane)]
    [InlineData("auto 75", MidTurnClass.Deferred)]
    [InlineData("focus keep it", MidTurnClass.Deferred)]
    [InlineData("", MidTurnClass.Deferred)]
    public void Compact_MidTurn_TheBareAutoIsAPane_TheRestWait(string args, MidTurnClass expected) =>
        Assert.Equal(expected, ChatScreen.MidTurnPolicy(SlashCommand.Compact, args));

    [Fact]
    public void Compact_Completion_OffersFocusAndAuto_ThenOff()
    {
        var sources = new ChatScreen.ArgumentSources(() => [], "default", [], _ => [], _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false), _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false));

        Assert.Equal(["focus", "auto"], ChatScreen.ArgumentItems("/compact", "", sources).Select(i => i.Text));
        Assert.Equal(["auto"], ChatScreen.ArgumentItems("/compact", "a", sources).Select(i => i.Text));
        Assert.Equal(["auto off"], ChatScreen.ArgumentItems("/compact", "auto ", sources).Select(i => i.Text));
        Assert.Empty(ChatScreen.ArgumentItems("/compact", "focus ", sources));
        Assert.Equal(CompactionText.FocusNote, ChatScreen.ArgumentItems("/compact", "f", sources).Single().Note);
    }
}

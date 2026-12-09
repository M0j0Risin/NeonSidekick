using NeonSidekick.App;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

/// <summary><i>LLM auto compact (%)</i>'s range (2026-12-09, Item #22): 50 to 99 or off, a saved value outside clamped when read.</summary>
public sealed class AutoCompactShareTests
{
    [Theory]
    [InlineData(30, 50)]
    [InlineData(100, 99)]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(75, 75)]
    [InlineData(50, 50)]
    [InlineData(99, 99)]
    public void Resolve_ClampsTo50To99_OrOff(int saved, int share) => Assert.Equal(share, AutoCompactShare.Resolve(saved));

    [Theory]
    [InlineData("off", 0)]
    [InlineData("OFF", 0)]
    [InlineData("0", 0)]
    [InlineData("50", 50)]
    [InlineData("99", 99)]
    [InlineData("75%", 75)]
    [InlineData(" 75 % ", 75)]
    public void TryParse_TakesOffZeroAnd50To99(string text, int share)
    {
        Assert.True(AutoCompactShare.TryParse(text, out int parsed));
        Assert.Equal(share, parsed);
    }

    [Theory]
    [InlineData("49")]
    [InlineData("100")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("-5")]
    [InlineData("7.5")]
    public void TryParse_RefusesTheRest(string text) => Assert.False(AutoCompactShare.TryParse(text, out _));

    /// <summary>The row, its edit and the turn's guard read the clamped value: a saved 30 shows 50 %, a saved 100 acts at 99.</summary>
    [Fact]
    public void TheRowAndTheGuard_ReadTheClampedShare()
    {
        Assert.Equal("50 %", SettingsMenu.FieldValue(SettingsField.LlmAutoCompactPercent, new AppSettingsData { LlmAutoCompactPercent = 30 }, ""));
        Assert.Equal("99 %", SettingsMenu.FieldValue(SettingsField.LlmAutoCompactPercent, new AppSettingsData { LlmAutoCompactPercent = 100 }, ""));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.LlmAutoCompactPercent, new AppSettingsData { LlmAutoCompactPercent = 0 }, ""));
        Assert.Equal("LLM auto compact (%) must be off or 50 to 99 percent; keeping 90.", SettingsMenu.AutoCompactRangeError(new AppSettingsData()));
        Assert.Equal("LLM auto compact (%) must be off or 50 to 99 percent; keeping off.", SettingsMenu.AutoCompactRangeError(new AppSettingsData { LlmAutoCompactPercent = 0 }));
        var guard = ChatScreen.ContextGuardFor(new AppSettingsData { LlmAutoCompactPercent = 100 }, new Llm.ContextLength(1000, "LLM context length"));
        Assert.Equal(99, guard!.Percent);
    }
}

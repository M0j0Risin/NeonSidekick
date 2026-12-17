using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Tests;

/// <summary>Terminal.app before macOS 26 gets 256 colors whatever it inherited (2026-12-16): <see cref="TerminalColors"/>.</summary>
public sealed class TerminalColorsTests
{
    [Theory]
    [InlineData(ColorSystem.TrueColor, "Apple_Terminal", 15, ColorSystem.EightBit)]
    [InlineData(ColorSystem.TrueColor, "Apple_Terminal", 14, ColorSystem.EightBit)]
    [InlineData(ColorSystem.TrueColor, "Apple_Terminal", 16, ColorSystem.TrueColor)]   // 26, as an older SDK's program is told
    [InlineData(ColorSystem.TrueColor, "Apple_Terminal", 26, ColorSystem.TrueColor)]
    [InlineData(ColorSystem.TrueColor, "iTerm.app", 15, ColorSystem.TrueColor)]
    [InlineData(ColorSystem.TrueColor, null, 15, ColorSystem.TrueColor)]
    [InlineData(ColorSystem.TrueColor, "Apple_Terminal", null, ColorSystem.TrueColor)]   // off a Mac
    [InlineData(ColorSystem.EightBit, "Apple_Terminal", 15, ColorSystem.EightBit)]
    [InlineData(ColorSystem.NoColors, "Apple_Terminal", 15, ColorSystem.NoColors)]
    public void AnOldTerminalApp_NeverGetsTrueColor(ColorSystem detected, string? termProgram, int? macOS, ColorSystem expected) =>
        Assert.Equal(expected, TerminalColors.For(detected, termProgram, macOS));
}

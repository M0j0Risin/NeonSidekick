using Spectre.Console;

namespace NeonSidekick.UI;

/// <summary>
/// The colors a terminal can show where its environment says more (2026-12-16, the Mac pass, the user's screenshots: solid blocks of blue and
/// red all over the screen). Terminal.app opened from another terminal (<c>open -a Terminal</c> in iTerm2, a script) inherits its
/// <c>COLORTERM=truecolor</c>, the one thing Spectre asks; before macOS 26 it reads a true-color code's numbers as codes of their own.
/// </summary>
public static class TerminalColors
{
    /// <summary>
    /// <paramref name="detected"/>, or 256 colors for a Terminal.app (<paramref name="termProgram"/>) on a macOS before 26
    /// (<paramref name="macOSMajor"/>; null off a Mac) that claims true color. 16 is 26 too: what that release tells a program built against an
    /// older SDK, and no macOS of its own. Anything less than true color, no colors included, stays as detected. Pure. Pinned.
    /// </summary>
    public static ColorSystem For(ColorSystem detected, string? termProgram, int? macOSMajor) =>
        detected == ColorSystem.TrueColor && termProgram == "Apple_Terminal" && macOSMajor < 16 ? ColorSystem.EightBit : detected;
}

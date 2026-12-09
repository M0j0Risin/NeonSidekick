using System.Globalization;

namespace NeonSidekick.Settings;

/// <summary>
/// <see cref="AppSettingsData.LlmAutoCompactPercent"/>'s range (2026-12-09, Item #22, the user's asks): 50 to 99, or off. Below 50 compacts
/// almost every message, and 100 is too late to leave room for the reply. A saved value outside it (a profile saved at 30 or 100 before, a hand
/// edit) is clamped when read, never rewritten until the setting is changed (the user's pick); a negative one reads off.
/// </summary>
public static class AutoCompactShare
{
    /// <summary>The lowest share that can be set. Pinned.</summary>
    public const int Min = 50;

    /// <summary>The highest share that can be set. Pinned.</summary>
    public const int Max = 99;

    /// <summary>The word that turns it off (0 is taken too).</summary>
    public const string OffWord = "off";

    /// <summary>The share in force for <paramref name="saved"/>: 0 (off) at 0 or below, else clamped to <see cref="Min"/>–<see cref="Max"/>. Pure.</summary>
    public static int Resolve(int saved) => saved <= 0 ? 0 : Math.Clamp(saved, Min, Max);

    /// <summary>
    /// A typed share: <c>off</c> (any case) or <c>0</c> for off, else a whole number from <see cref="Min"/> to <see cref="Max"/> with an optional
    /// <c>%</c> after it (<c>75</c>, <c>75%</c>, <c>75 %</c>). False for anything else, <paramref name="share"/> then 0. Pure.
    /// </summary>
    public static bool TryParse(string? text, out int share)
    {
        share = 0;
        string trimmed = (text ?? "").Trim();
        if (string.Equals(trimmed, OffWord, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (trimmed.EndsWith('%'))
        {
            trimmed = trimmed[..^1].TrimEnd();
        }

        if (!int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || (value != 0 && (value < Min || value > Max)))
        {
            return false;
        }

        share = value;
        return true;
    }
}

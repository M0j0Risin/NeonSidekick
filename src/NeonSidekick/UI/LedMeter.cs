using NeonSidekick.Perf;
using Spectre.Console;

namespace NeonSidekick.UI;

/// <summary>
/// A meter in the performance bar's LEDs (2026-12-29, the user's ask: <c>/downloads</c>' bars in the theme's colors): <see cref="PerfText.LedOn"/> for
/// a lit cell, each in the theme's gradient by its place, <see cref="PerfText.LedOff"/> dim for the rest. Pure.
/// </summary>
public static class LedMeter
{
    /// <summary>The meter's plain text, one cell a glyph.</summary>
    public static string Text(int lit, int cells)
    {
        int on = Math.Clamp(lit, 0, cells);
        return string.Concat(Enumerable.Repeat(PerfText.LedOn, on)) + string.Concat(Enumerable.Repeat(PerfText.LedOff, cells - on));
    }

    /// <summary><see cref="Text"/> in the theme's colors.</summary>
    public static string Markup(int lit, int cells)
    {
        lit = Math.Clamp(lit, 0, cells);
        var markup = new System.Text.StringBuilder();
        for (int i = 0; i < lit; i++)
        {
            markup.Append(Theme.StyleMarkup(new Style(Theme.SampleGradient(cells == 1 ? 0 : i / (double)(cells - 1), Theme.GradientStops)), PerfText.LedOn));
        }

        if (cells > lit)
        {
            markup.Append(Theme.DimMarkup(Text(0, cells - lit)));
        }

        return markup.ToString();
    }

    /// <summary>The first run of LEDs in <paramref name="text"/>: where it starts and how many; null for none.</summary>
    public static (int Start, int Cells)? Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        int start = text.AsSpan().IndexOfAny(PerfText.LedOn[0], PerfText.LedOff[0]);
        if (start < 0)
        {
            return null;
        }

        int end = start;
        while (end < text.Length && (text[end] == PerfText.LedOn[0] || text[end] == PerfText.LedOff[0]))
        {
            end++;
        }

        return (start, end - start);
    }
}

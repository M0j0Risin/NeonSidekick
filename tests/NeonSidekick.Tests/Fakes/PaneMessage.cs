using System.Text.RegularExpressions;
using NeonSidekick.UI;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// A pane's message on its top rule (2026-12-30, <see cref="ScreenPane.FitsRule"/>): the tests' one place for where it stands, so none spells the rule.
/// Until then it was a <c>  · …</c> row between the tabs and the first heading.
/// </summary>
internal static class PaneMessage
{
    /// <summary>
    /// One drawing of a pane in <paramref name="output"/> has <paramref name="message"/> on its top rule (a warning's or an error's glyph in it, a plain notice's
    /// <c>·</c> not), its title row right under, and <paramref name="rows"/> somewhere in it. <paramref name="whole"/> off: the message only starts so.
    /// </summary>
    public static void AssertOnRule(string output, string message, string rows = "", bool whole = true)
    {
        var drawn = Drawings(output, message, whole);
        Assert.True(drawn.Count > 0, "No pane has this on its top rule: " + message + "\n" + output);
        Assert.True(drawn.Any(d => d.Contains(rows, StringComparison.Ordinal)), "The message is on the rule, over other rows than:\n" + rows + "\nThe panes:\n" + string.Join("\n====\n", drawn));
    }

    /// <summary>As above, the rows a pattern.</summary>
    public static void AssertOnRule(string output, string message, Regex rows)
    {
        var drawn = Drawings(output, message);
        Assert.True(drawn.Any(rows.IsMatch), "No pane has this on its top rule over the rows looked for: " + message + "\n" + string.Join("\n====\n", drawn) + "\nin:\n" + output);
    }

    /// <summary><paramref name="message"/> was never said: not in the transcript or a pane's rows, nor on a pane's top rule.</summary>
    public static void AssertNever(string output, string message)
    {
        Assert.DoesNotContain("  · " + message, output, StringComparison.Ordinal);
        Assert.Empty(Drawings(output, message, whole: false));
    }

    /// <summary>The top rule of the pane drawn last.</summary>
    public static string LastRule(string output)
    {
        var lines = output.Split('\n');
        return lines[Array.FindLastIndex(lines, IsTitleRow) - 1];
    }

    /// <summary>The drawings of a pane that have <paramref name="message"/> on its rule, each from the rule to the pane's bottom.</summary>
    public static List<string> Drawings(string output, string message, bool whole = true)
    {
        var lines = output.Split('\n');
        var found = new List<string>();
        for (int i = 0; i + 1 < lines.Length; i++)
        {
            // Not at the line's start where the pane was redrawn from a cursor in a row: the output runs on after what stood there.
            int at = lines[i].IndexOf("── " + message + (whole ? " ──" : ""), StringComparison.Ordinal);
            if (at >= 0 && IsTitleRow(lines[i + 1]))
            {
                int end = i + 2;
                while (end < lines.Length && !IsTitleRow(lines[end]))
                {
                    end++;
                }

                found.Add(lines[i][at..] + "\n" + string.Join('\n', lines[(i + 1)..Math.Min(end, lines.Length)]) + "\n");
            }
        }

        return found;
    }

    private static bool IsTitleRow(string line) => line.EndsWith(ScreenPane.CloseGlyph, StringComparison.Ordinal);
}

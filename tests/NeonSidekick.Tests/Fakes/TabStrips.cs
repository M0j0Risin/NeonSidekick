using NeonSidekick.UI;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// The screen tests' view of a pane's strip without its badges (2026-10-07). A settings tab's badge counts the rows that differ
/// from the default (<c>SettingsMenu.ChangedBadge</c>), the fixtures set rows of their own (an HTTP voice, scratch folders, tools
/// on), and many tests change a row between two draws, so a strip's badges move under the tests that pin everything else on it.
/// The badges themselves are pinned on their own (<c>InfoPaneTests.ABadge_HugsItsTitle_AndCountsInTheLayoutAndTheClick</c>,
/// <c>SettingsMenuTests.FieldsTab_Badge_CountsTheRowsThatDiffer</c>).
/// </summary>
public static class TabStrips
{
    private const string Superscripts = "⁰¹²³⁴⁵⁶⁷⁸⁹";

    /// <summary>
    /// A title row as it is drawn (2026-12-20, <see cref="InfoPane.TabStripRows(string, IReadOnlyList{string}, int, IReadOnlyList{string}, IReadOnlySet{int}, int, IReadOnlySet{int}?)"/>):
    /// the title and its bar, a dot between two tabs, a bar before each button. The one place the tests spell the rule.
    /// </summary>
    public static string Row(string title, IEnumerable<string> tabs, IEnumerable<string> buttons)
    {
        string shown = string.Join(" · ", tabs);
        return title + string.Concat((shown.Length == 0 ? [] : new[] { shown }).Concat(buttons).Select(part => " │ " + part)) + " ";
    }

    /// <summary><see cref="Row(string, IEnumerable{string}, IEnumerable{string})"/> for a page of buttons alone.</summary>
    public static string Row(string title, params string[] buttons) => Row(title, [], buttons);

    /// <summary><see cref="Row(string, string[])"/> for a menu page's drawn buttons.</summary>
    internal static string Row(string title, IEnumerable<MenuButton> buttons) => Row(title, [], buttons.Where(b => !b.Hidden).Select(b => b.Title));

    /// <summary>
    /// <paramref name="output"/> with the badges taken off every strip row (a row holding the label's bar), each one's cells put
    /// back as spaces before the row's × so the row keeps its width and the × its column, as an unbadged strip draws it.
    /// </summary>
    public static string Unbadged(string output)
    {
        if (output.AsSpan().IndexOfAny(Superscripts) < 0)
        {
            return output;
        }

        var lines = output.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (!line.Contains(InfoPane.LabelSeparator + " ", StringComparison.Ordinal) || line.AsSpan().IndexOfAny(Superscripts) < 0)
            {
                continue;
            }

            string bare = string.Concat(line.Where(c => !Superscripts.Contains(c)));
            int taken = line.Length - bare.Length;
            int close = bare.LastIndexOf(ScreenPane.CloseGlyph, StringComparison.Ordinal);
            lines[i] = close < 0 ? bare : bare[..close] + new string(' ', taken) + bare[close..];
        }

        return string.Join('\n', lines);
    }
}

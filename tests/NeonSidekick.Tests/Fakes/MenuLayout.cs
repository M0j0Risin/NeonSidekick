using NeonSidekick.App;
using NeonSidekick.UI;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// How a settings tab's rows print on a pane at a given width (2026-10-04, the UI review's sections and footer): the tests' one
/// place for the heading rules and the footer under the list, so a pinned layout reads as the pane draws it.
/// </summary>
internal static class MenuLayout
{
    /// <summary>
    /// <paramref name="output"/> with the blanks after a cursor row's text taken off (2026-12-20: the cursor's highlight runs to the list's edge, as
    /// blanks on it): a test of what a list says reads <c>▸ row</c> as any other row. The width itself is <c>MenuPaneTests</c>' and
    /// <c>InfoPaneTests</c>', on the raw output.
    /// </summary>
    public static string Rows(string output) => CursorPadding.Replace(output, "$1");

    private static readonly System.Text.RegularExpressions.Regex CursorPadding =
        new(@"(?m)^(▸ [^\n]*?[^ \n]) +$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A section heading as the pane prints it at <paramref name="width"/> columns: <c>── Title</c>, a space, the rule to the edge.</summary>
    public static string Heading(string title, int width)
    {
        string head = SectionRule.Lead + " " + title;
        return head + " " + new string(ScreenPane.RuleGlyph, Math.Max(0, width - TextCells.Width(head) - 1));
    }

    /// <summary>
    /// The footer as printed under the list at <paramref name="width"/> columns for the cursor on <paramref name="field"/> (null for a
    /// row with none: blank rows): its rule, then its <see cref="MenuPane.FooterRows"/> rows padded to the width (the slab, 2026-10-05),
    /// each ending in a line break.
    /// </summary>
    public static string Footer(SettingsField? field, int width) => Footer(field is { } f ? SettingsMenu.FieldFooter(f) : null, width);

    /// <summary>The footer's rows for any <paramref name="footer"/> (a tool's or a skill's, 2026-10-05), as <see cref="Footer(SettingsField?, int)"/>.</summary>
    public static string Footer(MenuFooter? footer, int width)
    {
        var lines = footer is { } f ? MenuPane.FooterLines(f, MenuPane.BandTextWidth(width)) : [];
        var sb = new System.Text.StringBuilder(new string(ScreenPane.RuleGlyph, width)).Append('\n');
        for (int i = 0; i < MenuPane.FooterRows; i++)
        {
            string row = MenuPane.NoPointer + (i < lines.Count ? lines[i] : "");
            sb.Append(row).Append(' ', Math.Max(0, width - TextCells.Width(row))).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>A footer that says nothing at <paramref name="width"/> columns: a row with no text under the list (the servers, a heading, the off line).</summary>
    public static string BlankFooter(int width) => Footer((MenuFooter?)null, width);
}

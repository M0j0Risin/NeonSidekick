using NeonSidekick.Skills;
using NeonSidekick.UI;
using NeonSidekick.UI.Markdown;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.CustomCommands;

/// <summary>
/// A command's <c>.md</c> file drawn for reading (2026-12-08, the user's ask: <c>/commands</c>' view, as <c>/skills</c>' and the trust question's
/// View draw a <c>SKILL.md</c>, <see cref="SkillView"/>). Read by <see cref="CustomCommandFile.Read"/>, which is lenient, so it always draws: a
/// front matter that didn't read shows its warning in the warning color on top, then the body. With front matter, a header: the word in bold, the
/// description, the front matter's other lines dim and verbatim (an acting key such as <c>allowed-tools</c> in the warning color), a rule. The
/// body is markdown with links drawn as <c>text (url)</c> and HTML off, hidden link-definition lines warned about. Pure.
/// </summary>
internal static class CommandView
{
    /// <summary><paramref name="text"/>, the whole file of the command <paramref name="word"/> (<c>/write-poem</c>), drawn.</summary>
    public static IRenderable Of(string word, string text)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(text);
        var read = CustomCommandFile.Read(text);
        var parts = new List<IRenderable>();
        if (read.FrontmatterWarning is { } warning)
        {
            parts.Add(new Markup($"[{Theme.WarnText.ToMarkup()}]{Markup.Escape(warning)}[/]"));
        }

        if (read.OtherLines is { } other)
        {
            parts.Add(new Markup("[bold]" + Markup.Escape(word) + "[/]"));
            if (read.Description is { Length: > 0 } description)
            {
                parts.Add(new Markup(Markup.Escape(description)));
            }

            foreach (string line in SkillView.HeaderLines(other))
            {
                parts.Add(new Markup(line));
            }

            parts.Add(new SectionRule(SectionRule.Bare));
        }

        parts.Add(SkillView.Warned(MarkdownView.Of(read.Body), read.Body));
        return new Rows(parts);
    }
}

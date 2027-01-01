using System.Globalization;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The block a <c>/botchat</c> opens with (2026-12-31, the user's ask: a fancy header, as <c>/bench</c>'s and <c>/shell doctor</c>'s): the cast and
/// the limits on the heading, the topic under its rule, a line per bot (its model and level), then how to join in and stop. One long dim notice
/// until then, after a longer one per bot under <c>Botchat servers</c> <c>multi</c>.
/// </summary>
public static partial class BotChat
{
    /// <summary>The heading's words, spaced as the banner's. Pinned.</summary>
    public static string HeadingTitle => TranscriptHeadings.Title("BOTCHAT");

    /// <summary>Between the heading's parts, and between a bot's model and its level.</summary>
    public const string HeadingSeparator = " · ";

    /// <summary>The most rows the topic takes (a topic can be a paragraph, the user's point); the bots are sent all of it.</summary>
    public const int TopicRows = 3;

    /// <summary>The margin of the lines under the heading, the title's own.</summary>
    private const string HeadingMargin = "  ";

    /// <summary>The cells between a bot's name and its model.</summary>
    private const int BotLineGap = 3;

    /// <summary>The last line of the block: how to join in, and how to stop. Pinned.</summary>
    public const string HowToLine = "Type to join in · Esc stops the voice, then the reply, then the chat · Ctrl+Alt+B ends it at once";

    /// <summary>
    /// One bot under the heading: its name in its speaker color, led by its avatar (or ◆) as the line above each of its replies is, and what it
    /// really talks through. <paramref name="Server"/> is for the log alone. <paramref name="Other"/> as in <see cref="TranscriptRenderer.SpeakerMarkup"/>.
    /// </summary>
    public sealed record BotLine(string Name, Color Color, string Avatar, string Model, string Reasoning, Uri? Server = null, string? Other = null);

    /// <summary><c>resumed · 3 replies so far · 10 replies · 5 minutes</c>: a resumed chat's replies, then the limits in force; empty with none.</summary>
    public static string HeadingRight(int turnLimit, int minuteLimit, int? resumedReplies = null)
    {
        var parts = new List<string>();
        if (resumedReplies is { } said)
        {
            parts.Add("resumed");
            parts.Add(UsageText.Plural(said, "reply", "replies") + " so far");
        }

        if (turnLimit > 0)
        {
            parts.Add(UsageText.Plural(turnLimit, "reply", "replies"));
        }

        if (minuteLimit > 0)
        {
            parts.Add(UsageText.Plural(minuteLimit, "minute", "minutes"));
        }

        return string.Join(HeadingSeparator, parts);
    }

    /// <summary>The heading for any width (<see cref="TranscriptHeadings.At"/>): the cast on the left, <see cref="HeadingRight"/> at the edge.</summary>
    public static Func<int, string> HeadingAt(IReadOnlyList<string> names, string right) => TranscriptHeadings.At(HeadingTitle, JoinNames(names), right);

    /// <summary>The page's and the log's heading: <c>👥 Botchat · neon, ada and max · 10 replies</c>.</summary>
    public static string HeadingPlain(IReadOnlyList<string> names, string right) =>
        ResumeGlyph + " Botchat" + HeadingSeparator + JoinNames(names) + (right.Length == 0 ? "" : HeadingSeparator + right);

    /// <summary>The topic on one line, quoted, its line breaks and runs of blanks as one space; empty for none.</summary>
    public static string TopicPlain(string topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        string line = string.Join(' ', topic.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length == 0 ? "" : "\"" + line + "\"";
    }

    /// <summary><see cref="TopicPlain"/> wrapped at words for a <paramref name="width"/>, at most <see cref="TopicRows"/> rows, the last cut with an ellipsis.</summary>
    public static IReadOnlyList<string> TopicLines(string topic, int width)
    {
        string plain = TopicPlain(topic);
        if (plain.Length == 0)
        {
            return [];
        }

        int room = Math.Max(4, width - 2 * HeadingMargin.Length);
        var rows = TextCells.WrapWords(plain, room);
        if (rows.Count <= TopicRows)
        {
            return rows;
        }

        const string cut = "…\"";
        string last = rows[TopicRows - 1];
        if (TextCells.Width(last) + TextCells.Width(cut) > room)
        {
            last = ScreenPane.Fit(last + "…", room - 1).TrimEnd('…');   // a mark over, so a row one cell short of the room is cut too
        }

        return [.. rows.Take(TopicRows - 1), last.TrimEnd() + cut];
    }

    /// <summary>The topic's rows as one line of markup for any width, so a resize wraps it again.</summary>
    public static Func<int, string> TopicAt(string topic)
    {
        var style = Theme.Body;
        return width => string.Join("\n", TopicLines(topic, width).Select(row => HeadingMargin + Theme.StyleMarkup(style, row)));
    }

    /// <summary>One bot's line for any width, the models in a column. The colors are taken now.</summary>
    public static Func<int, string> BotLineAt(IReadOnlyList<BotLine> bots, int index)
    {
        ArgumentNullException.ThrowIfNull(bots);
        var bot = bots[index];
        int names = bots.Max(b => TextCells.Width(TranscriptRenderer.SpeakerText(b.Name, b.Avatar, b.Other)));
        string name = TranscriptRenderer.SpeakerMarkup(bot.Name, bot.Color, bot.Avatar, bot.Other);
        string pad = new(' ', names - TextCells.Width(TranscriptRenderer.SpeakerText(bot.Name, bot.Avatar, bot.Other)) + BotLineGap);
        var dim = Theme.DimText;
        return width => HeadingMargin + name + pad + Theme.StyleMarkup(dim, ScreenPane.Fit(ModelWords(bot), Math.Max(1, width - HeadingMargin.Length - names - BotLineGap)));
    }

    /// <summary>The page's line for a bot: <c>🤖 neon · qwen3 · high</c>.</summary>
    public static string BotLinePlain(BotLine bot)
    {
        ArgumentNullException.ThrowIfNull(bot);
        return TranscriptRenderer.SpeakerText(bot.Name, bot.Avatar, null) + HeadingSeparator + ModelWords(bot);
    }

    /// <summary>The log's line for a bot, with its server (on the screen until 2026-12-31 under <c>multi</c>).</summary>
    public static string BotLogLine(BotLine bot)
    {
        ArgumentNullException.ThrowIfNull(bot);
        return string.Create(CultureInfo.InvariantCulture, $"Botchat: {bot.Name} on {bot.Server} model={bot.Model} reasoning={bot.Reasoning}");
    }

    /// <summary><see cref="HowToLine"/> for any width, wrapped at words when narrow.</summary>
    public static Func<int, string> HowToAt()
    {
        var dim = Theme.DimText;
        return width => string.Join("\n", TextCells.WrapWords(HowToLine, Math.Max(1, width - HeadingMargin.Length)).Select(row => HeadingMargin + Theme.StyleMarkup(dim, row)));
    }

    private static string ModelWords(BotLine bot) =>
        bot.Reasoning.Length == 0 ? bot.Model : bot.Model + HeadingSeparator + bot.Reasoning;
}

using System.Text;

namespace NeonSidekick.UI;

/// <summary>
/// A completion item's value as one word of its command (2026-10-27, the review): a path or a folder name with a blank is double-quoted, so
/// the command's parse (<c>PrintCommand.Words</c>, <c>TaskCommand</c>'s words, <c>ComfyImagine.Parse</c>) reads it back whole; and a match
/// that ignores the quotes, so <c>My</c> and <c>"My</c> both reach <c>"My Folder"</c>. Since 2026-12-23 (the completion review) also the
/// quote-aware splitter the admin parses share (<see cref="Words"/>, <c>EventLogCommand</c>'s until then) and the free-order lists' rule that an
/// option already given isn't offered again (<see cref="Unused"/>). Pure.
/// </summary>
public static class CompletionWord
{
    /// <summary><paramref name="value"/> double-quoted when it holds a blank, else as it is.</summary>
    public static string Quoted(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Any(char.IsWhiteSpace) ? "\"" + value + "\"" : value;
    }

    /// <summary>Whether <paramref name="item"/> starts with <paramref name="typed"/>, any case, with every double quote left out of both.</summary>
    public static bool StartsQuoteBlind(string item, string typed)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(typed);
        return item.Replace("\"", "", StringComparison.Ordinal).StartsWith(typed.Replace("\"", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The words split as a person types them: spaces part words, double quotes keep a word's spaces (<c>"Directory Service"</c>,
    /// <c>provider:"Service Control Manager"</c>). The parses of <c>/eventlog</c>, the Mac log, <c>/services</c>, <c>/tasks</c> and <c>/ad</c> read
    /// through it, and so do their completions, so the two never split a line two ways.
    /// </summary>
    public static IReadOnlyList<string> Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var words = new List<string>();
        var word = new StringBuilder();
        bool quoted = false, any = false;
        foreach (char c in text)
        {
            if (c == '"')
            {
                quoted = !quoted;
                any = true;
                continue;
            }

            if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any)
                {
                    words.Add(word.ToString());
                    word.Clear();
                    any = false;
                }

                continue;
            }

            word.Append(c);
            any = true;
        }

        if (any)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    /// <summary>
    /// Whether <paramref name="option"/> is already on the line (2026-12-23, the user's rule for lists whose options come in any order): a
    /// typed word equals it, any case, or, for a key ending in <c>:</c> or <c>=</c> (<c>state:</c>, <c>to=</c>), starts with it, whatever its value.
    /// <paramref name="words"/> are the words before the one being typed.
    /// </summary>
    public static bool Given(string option, IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(option);
        ArgumentNullException.ThrowIfNull(words);
        string bare = option.Replace("\"", "", StringComparison.Ordinal);
        bool key = bare.EndsWith(':') || bare.EndsWith('=') || bare.EndsWith(":\\", StringComparison.Ordinal);
        string stem = bare.EndsWith(":\\", StringComparison.Ordinal) ? bare[..^1] : bare;
        return words.Any(w => key ? w.StartsWith(stem, StringComparison.OrdinalIgnoreCase) : string.Equals(w, bare, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// <paramref name="options"/> less those already <see cref="Given"/> in <paramref name="words"/>: each option offered once, then dropped (2026-12-23).
    /// The list still opens at every blank, with what's left.
    /// </summary>
    public static IEnumerable<string> Unused(IEnumerable<string> options, IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(options);
        var typed = words as IReadOnlyCollection<string> ?? [.. words];
        return options.Where(option => !Given(option, typed));
    }

    /// <summary><see cref="Unused(IEnumerable{string}, IEnumerable{string})"/> over items, judged by each item's <see cref="CompletionItem.Text"/>.</summary>
    public static IEnumerable<CompletionItem> Unused(IEnumerable<CompletionItem> options, IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(options);
        var typed = words as IReadOnlyCollection<string> ?? [.. words];
        return options.Where(option => !Given(option.Text, typed));
    }

    /// <summary>Where the word being typed starts in <paramref name="text"/>: after the last blank outside a double quote.</summary>
    public static int WordStart(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        bool quoted = false;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '"')
            {
                quoted = !quoted;
            }
            else if (char.IsWhiteSpace(text[i]) && !quoted)
            {
                start = i + 1;
            }
        }

        return start;
    }

    /// <summary>The words of <paramref name="argText"/> before the one being typed (<see cref="WordStart"/>), split by <see cref="Words"/>.</summary>
    public static IReadOnlyList<string> Before(string argText)
    {
        ArgumentNullException.ThrowIfNull(argText);
        return Words(argText[..WordStart(argText)]);
    }

    /// <summary>
    /// The word being typed (<paramref name="current"/>, after <paramref name="head"/>) narrowed over <paramref name="pool"/>, each item written
    /// after the head: a prefix match with the quotes left out (<see cref="StartsQuoteBlind"/>), and none at all once the word is one of them
    /// whole, as <see cref="MentionCompleter.Matches"/> closes, except a key (<c>state:</c>), which stays open on its values.
    /// </summary>
    public static IReadOnlyList<CompletionItem> Narrow(string head, string current, IEnumerable<CompletionItem> pool)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(pool);
        string typed = current.Replace("\"", "", StringComparison.Ordinal);
        var matches = new List<CompletionItem>();
        foreach (var item in pool)
        {
            if (string.Equals(item.Text.Replace("\"", "", StringComparison.Ordinal), typed, StringComparison.OrdinalIgnoreCase))
            {
                if (!MentionCompleter.TakesSpace(item.Text, isWordList: true))
                {
                    continue;
                }

                return [];
            }

            if (StartsQuoteBlind(item.Text, current))
            {
                matches.Add(item with { Text = head + item.Text });
            }
        }

        return matches;
    }
}

namespace NeonSidekick.App;

/// <summary>
/// What a <c>/compact</c> line asks for (2026-12-09, Item #22, the user's calls): bare, one compact under <i>Model › Compact end-turn</i>;
/// <c>focus &lt;text&gt;</c>, the same with the summary told what to keep; <c>auto [50–99|off]</c>, <i>Model › Auto compact (%)</i> landed on or set;
/// anything else <see cref="CompactionText.CompactUsage"/>, so a typo never compacts (a plain <c>/compact keep the notes</c> was a focus until
/// then). The first word ends at any white space, as a command's own word does (a line break after <c>focus</c> too), and is matched in any
/// case; the focus keeps its own line breaks. Pure.
/// </summary>
public abstract record CompactArgs
{
    /// <summary>A compact now, with <paramref name="Focus"/> for the summary (null: none).</summary>
    public sealed record Run(string? Focus) : CompactArgs;

    /// <summary>Bare <c>/compact auto</c>: the row's landing.</summary>
    public sealed record AutoLand : CompactArgs;

    /// <summary><c>/compact auto &lt;text&gt;</c>: the text as typed, which the menu checks (it knows the saved value its error names).</summary>
    public sealed record AutoSet(string Text) : CompactArgs;

    /// <summary>A form <c>/compact</c> doesn't take: <paramref name="Message"/> is the usage line.</summary>
    public sealed record Usage(string Message) : CompactArgs;

    /// <summary>Parses <paramref name="args"/> (the text after <c>/compact</c>).</summary>
    public static CompactArgs Parse(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string text = args.Trim();
        if (text.Length == 0)
        {
            return new Run(null);
        }

        int blank = 0;
        while (blank < text.Length && !char.IsWhiteSpace(text[blank]))
        {
            blank++;
        }

        string word = text[..blank];
        string rest = text[blank..].Trim();
        if (string.Equals(word, CompactionText.FocusWord, StringComparison.OrdinalIgnoreCase))
        {
            return rest.Length > 0 ? new Run(rest) : new Usage(CompactionText.CompactUsage);
        }

        if (string.Equals(word, CompactionText.AutoWord, StringComparison.OrdinalIgnoreCase))
        {
            return rest.Length > 0 ? new AutoSet(rest) : new AutoLand();
        }

        return new Usage(CompactionText.CompactUsage);
    }
}

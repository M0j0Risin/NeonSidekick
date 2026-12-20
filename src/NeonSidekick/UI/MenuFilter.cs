namespace NeonSidekick.UI;

/// <summary>
/// The type-to-filter of a list tab (2026-10-03, the user's ask: "type a string like 'haiku' and it would only show me the
/// ones with haiku in the name", name or description by the user's pick): <c>/tools</c>' Offered tab, <c>/skills</c>' Offered
/// tab and <c>/mcp</c>'s Tools tab. A tab that filters carries its text as <see cref="MenuTab.Filter"/>; the pane hands each
/// typed character, Backspace and ESC back as <see cref="MenuPick.Filter"/> (<see cref="Edit"/>), and the menu builds the tab's
/// rows again with the rows that <see cref="Matches"/>, the way the embedded model lists' filter buttons rebuild theirs.
/// The wording is here so the tests can pin it.
/// </summary>
public static class MenuFilter
{
    /// <summary>The move keys' piece of a hint (2026-10-13, the saved lists' order), dropped while a filter is typed.</summary>
    public const string MoveKeys = "Shift+↑/↓";

    /// <summary>The most characters a filter holds; a key past it is nothing.</summary>
    public const int MaxLength = 40;

    /// <summary>The hint row's piece while nothing is typed. Pinned.</summary>
    public const string TypeKeys = "type = filter";

    /// <summary>The hint row's piece while a filter is typed. Pinned.</summary>
    public const string FilteringKeys = "Backspace = erase · Esc = clear filter";

    /// <summary>
    /// Whether a row whose name is <paramref name="name"/> and description <paramref name="description"/> stays under
    /// <paramref name="filter"/>: an empty filter keeps every row; otherwise either text holds the filter, case folded. Pure.
    /// </summary>
    public static bool Matches(string filter, string name, string? description)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(name);
        return filter.Length == 0
            || name.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || (description?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    /// <summary>
    /// The filter after <paramref name="key"/>, or null when the key is no edit of it (the pane goes on with the key as
    /// before): Backspace takes the last character off a filter that has one; a character that types (not a control
    /// character, not the console's <c>'\0'</c>) goes on the end — a space never first, and never on a page where Space is a
    /// flip (<paramref name="spaceToggles"/>) — up to <see cref="MaxLength"/>. Pure.
    /// </summary>
    public static string? Edit(string filter, ConsoleKeyInfo key, bool spaceToggles, int maxLength = MaxLength)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (key.Key == ConsoleKey.Backspace)
        {
            // The last text element whole (2026-10-10, the avatar picker: an emoji typed in, a surrogate pair or a ZWJ sequence, went
            // a UTF-16 unit at a time and left a broken half).
            return filter.Length > 0 ? filter[..^LastElementLength(filter)] : null;
        }

        char c = key.KeyChar;
        if (TypedChar(key) is null || (c == ' ' && (spaceToggles || filter.Length == 0)) || filter.Length >= maxLength || NoRoomForPair(filter, c, maxLength))
        {
            return null;
        }

        return filter + c;
    }

    /// <summary>
    /// The character a key types into a filter or a find (2026-12-09, Item #11: the info panes' <c>FindChar</c>, shared): a printable one typed
    /// bare, with Shift, or with Ctrl+Alt (AltGr on Windows: <c>@</c>, <c>€</c>, <c>{</c> on European layouts); null for Alt alone (the chord a
    /// button answers on a page that filters, <see cref="AltChar"/>, so an unbound one types nothing), Ctrl alone, and a control character. Pure.
    /// </summary>
    public static char? TypedChar(ConsoleKeyInfo key)
    {
        var chord = key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt);
        bool bare = chord == 0 || chord == (ConsoleModifiers.Control | ConsoleModifiers.Alt);
        return bare && key.KeyChar != '\0' && !char.IsControl(key.KeyChar) ? key.KeyChar : null;
    }

    /// <summary>
    /// The letter (or digit) a key is when typed with exactly Alt (2026-12-09, Item #11, the user's call: where a page filters or finds, its buttons
    /// answer Alt+letter, and every plain or shifted letter types), lowercased; null for any other key, Ctrl+Alt (AltGr) and Shift+Alt among them.
    /// The character when the terminal gives one, else the <see cref="ConsoleKey"/>'s letter or digit (Windows may give none under Alt; a Mac's
    /// Option as Meta arrives as ESC and the key, which <c>VtInputParser</c> reads as Alt). Pure.
    /// </summary>
    public static char? AltChar(ConsoleKeyInfo key)
    {
        if ((key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift)) != ConsoleModifiers.Alt)
        {
            return null;
        }

        if (key.KeyChar != '\0' && !char.IsControl(key.KeyChar))
        {
            return char.ToLowerInvariant(key.KeyChar);
        }

        return key.Key switch
        {
            >= ConsoleKey.A and <= ConsoleKey.Z => (char)('a' + (key.Key - ConsoleKey.A)),
            >= ConsoleKey.D0 and <= ConsoleKey.D9 => (char)('0' + (key.Key - ConsoleKey.D0)),
            _ => null,
        };
    }

    /// <summary>
    /// The Alt keys' piece of a hint (2026-12-09, Item #11: one Alt prefix for them all, the user's pick of three): <c>Alt + r refresh · l llm</c>,
    /// in the order given; empty for none. Its pieces carry no <c> = </c>, so the filtering hint keeps them (<see cref="Hint"/>): they still work. Pure.
    /// </summary>
    public static string AltKeys(params (char Key, string Word)[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return keys.Length == 0 ? "" : "Alt + " + string.Join(" · ", keys.Select(k => k.Key + " " + k.Word));
    }

    /// <summary>
    /// A high surrogate where only one unit is left (2026-12-08, review fix #127): an emoji arrives as two key events, and the low half would be
    /// refused at the cap, leaving a lone half; the pair is refused whole. Pure.
    /// </summary>
    private static bool NoRoomForPair(string filter, char c, int maxLength) => char.IsHighSurrogate(c) && filter.Length >= maxLength - 1;

    /// <summary>
    /// <see cref="Edit"/> at a caret (2026-12-06, <c>/hf</c>'s search, the user's ask: ←/→ move in it): Backspace takes the text element before
    /// <paramref name="caret"/>, Del the one after it, a character that types goes in at it (a space never first, never where Space flips, the
    /// length cap) and the caret after it. The filter and the caret after the key, or null when it is no edit (the caret at an end for
    /// Backspace or Del, a key that doesn't type). <paramref name="caret"/> is clamped to the text. Pure.
    /// </summary>
    public static (string Filter, int Caret)? EditAt(string filter, int caret, ConsoleKeyInfo key, bool spaceToggles, int maxLength = MaxLength)
    {
        ArgumentNullException.ThrowIfNull(filter);
        caret = Math.Clamp(caret, 0, filter.Length);
        if (key.Key == ConsoleKey.Backspace)
        {
            if (caret == 0)
            {
                return null;
            }

            int start = CaretStep(filter, caret, -1);
            return (filter[..start] + filter[caret..], start);
        }

        if (key.Key == ConsoleKey.Delete)
        {
            if (caret == filter.Length)
            {
                return null;
            }

            int end = CaretStep(filter, caret, 1);
            return (filter[..caret] + filter[end..], caret);
        }

        char c = key.KeyChar;
        if (TypedChar(key) is null || (c == ' ' && (spaceToggles || caret == 0)) || filter.Length >= maxLength || NoRoomForPair(filter, c, maxLength))
        {
            return null;
        }

        return (filter[..caret] + c + filter[caret..], caret + 1);
    }

    /// <summary>
    /// The caret one text element to the left (<paramref name="step"/> −1) or right (+1) of <paramref name="caret"/>, clamped to the ends, so an emoji
    /// (a surrogate pair, a ZWJ sequence) is stepped over whole (2026-12-06). Pure.
    /// </summary>
    public static int CaretStep(string filter, int caret, int step)
    {
        ArgumentNullException.ThrowIfNull(filter);
        caret = Math.Clamp(caret, 0, filter.Length);
        int[] starts = System.Globalization.StringInfo.ParseCombiningCharacters(filter);
        if (step < 0)
        {
            int before = 0;
            foreach (int s in starts)
            {
                if (s < caret)
                {
                    before = s;
                }
            }

            return before;
        }

        foreach (int s in starts)
        {
            if (s > caret)
            {
                return s;
            }
        }

        return filter.Length;
    }

    /// <summary>
    /// <see cref="Pasted"/> at a caret (2026-12-06): the paste's first line, flattened as there, goes in at <paramref name="caret"/>, cut between
    /// text elements to the length cap; the filter and the caret after the paste, or null when nothing of it went in. Its leading blanks are
    /// dropped at the start or after a blank, its trailing ones before a blank that follows the caret (2026-12-07, review #77: no doubled
    /// spaces), never at the filter's end. Pure.
    /// </summary>
    public static (string Filter, int Caret)? PastedAt(string filter, int caret, string text, int maxLength = MaxLength)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(text);
        caret = Math.Clamp(caret, 0, filter.Length);
        string line = text.ReplaceLineEndings("\n").Split('\n').FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? "";
        string piece = string.Concat(line.Select(c => char.IsControl(c) ? ' ' : c));
        if (caret == 0 || char.IsWhiteSpace(filter[caret - 1]))
        {
            piece = piece.TrimStart();
        }

        if (caret < filter.Length && char.IsWhiteSpace(filter[caret]))
        {
            piece = piece.TrimEnd();
        }

        while (piece.Length > 0 && filter.Length + piece.Length > maxLength)
        {
            piece = piece[..^LastElementLength(piece)];
        }

        return piece.Length == 0 ? null : (filter[..caret] + piece + filter[caret..], caret + piece.Length);
    }

    /// <summary>
    /// The filter after <paramref name="text"/> is pasted onto it (2026-10-10, the avatar picker: an emoji from Windows' emoji panel or the
    /// clipboard): its first line that is not blank alone (2026-10-14, the user's call, when the finds took a paste too: a copied paragraph
    /// searches for its opening words; every line joined by spaces until then), any other control character a space, the blanks leading it
    /// dropped on an empty filter or one ending in a blank (2026-12-07, review #77: no doubled spaces), cut to <see cref="MaxLength"/> between text elements; null when nothing of it is left or the filter is full. The
    /// menus' filter, the info panes' find and <c>/find</c>'s, one rule. Pure.
    /// </summary>
    public static string? Pasted(string filter, string text, int maxLength = MaxLength)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(text);
        string line = text.ReplaceLineEndings("\n").Split('\n').FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? "";
        string flat = string.Concat(line.Select(c => char.IsControl(c) ? ' ' : c));
        string joined = filter.Length == 0 || char.IsWhiteSpace(filter[^1]) ? filter + flat.TrimStart() : filter + flat;
        while (joined.Length > maxLength)
        {
            joined = joined[..^LastElementLength(joined)];
        }

        return joined.Length > filter.Length ? joined : null;
    }

    // The UTF-16 length of the last text element (a grapheme cluster) of a non-empty text.
    private static int LastElementLength(string text)
    {
        var elements = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        int last = 0;
        while (elements.MoveNext())
        {
            last = elements.ElementIndex;
        }

        return text.Length - last;
    }

    /// <summary>The tab's caption while a filter is typed: the text and how many of the rows it keeps (<c>Filter: haiku · 3 of 128</c>). Pinned.</summary>
    public static string Caption(string filter, int shown, int total) =>
        "Filter: " + filter + " · " + shown.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of " + total.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The one row a filter that keeps nothing leaves, dim. Pinned.</summary>
    public static string NoMatchLine(string filter) => "Nothing here has \"" + filter + "\" in its name or description.";

    /// <summary><see cref="NoMatchLine"/> as a dim markup row.</summary>
    public static string NoMatchRow(string filter) => Theme.DimMarkup(NoMatchLine(filter));

    /// <summary>The no-match row's line on a list whose rows have a name alone (the model picker, 2026-10-03). Pinned.</summary>
    public static string NoMatchNameLine(string filter) => "Nothing here has \"" + filter + "\" in its name.";

    /// <summary><see cref="NoMatchNameLine"/> as a dim markup row.</summary>
    public static string NoMatchNameRow(string filter) => Theme.DimMarkup(NoMatchNameLine(filter));

    /// <summary>The end of a filtering tab's own hint while nothing is typed (<c>ToolsText.OfferedKeys</c>, <c>SkillsMenu.LoadedKeys</c>). Pinned.</summary>
    public const string TypeAndCloseKeys = TypeKeys + " · Esc = close";

    /// <summary>The end of a filtering picker's hint where ESC keeps what is in use (the model picker, 2026-10-03). Pinned.</summary>
    public const string TypeAndKeepKeys = TypeKeys + " · Esc = keep";

    /// <summary>The end of a filtering page's hint where ESC goes back to the pane it opened over (2026-12-20, the MIDI picker). Pinned.</summary>
    public const string TypeAndBackKeys = TypeKeys + " · Esc = back";

    /// <summary>
    /// A filtering tab's hint: <paramref name="keys"/> (which ends in <see cref="TypeAndCloseKeys"/>, <see cref="TypeAndKeepKeys"/> or <see cref="TypeAndBackKeys"/>; the
    /// <c>type / Shift+letter = filter</c> forms of 2026-10-13 went with Item #11's Alt rule, 2026-12-09)
    /// as it is while nothing is typed, else with <see cref="FilteringKeys"/> in place of that end (ESC clears the filter first). Pure.
    /// </summary>
    public static string Hint(string keys, string filter)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.Length > 0)
        {
            foreach (string end in (ReadOnlySpan<string>)[TypeAndCloseKeys, TypeAndKeepKeys, TypeAndBackKeys])
            {
                if (keys.EndsWith(end, StringComparison.Ordinal))
                {
                    return WithoutLetterKeys(keys[..^end.Length]) + FilteringKeys;
                }
            }
        }

        return keys;
    }

    /// <summary>
    /// A filtering list's hint built from a hint that knows nothing of the filter (2026-10-07: the server picker's <c>ESC = keep</c> and
    /// <c>Esc = the first server found</c>): <see cref="TypeKeys"/> before its <c>ESC = …</c> part while nothing is typed, else
    /// <see cref="FilteringKeys"/> in that part's place. A hint with no ESC part gets the piece at its end. Pure.
    /// </summary>
    public static string HintBeforeEsc(string keys, string filter)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(filter);
        int esc = keys.LastIndexOf("Esc = ", StringComparison.Ordinal);
        string head = esc > 0 ? keys[..esc] : keys + " · ";
        return filter.Length > 0 ? WithoutLetterKeys(head) + FilteringKeys : head + TypeKeys + (esc > 0 ? " · " + keys[esc..] : "");
    }

    /// <summary>
    /// A hint's head (its pieces each ending in <c> · </c>) without the pieces a typed character works (2026-10-07, the consistency pass:
    /// <c>d = remove</c> went on showing while a <c>d</c> went on the filter): a key of one character, or several joined by <c> / </c>
    /// (<c>w = watch</c>, <c>d / h / c = browser mode</c>). <c>Enter</c>, <c>Space</c> and the arrows stay; the move keys go too
    /// (2026-10-13: a list's order moves only while no filter shows part of it). The Alt keys' piece (<see cref="AltKeys"/>, 2026-12-09) has no
    /// <c> = </c> and stays: an Alt key works whatever is typed. Pure.
    /// </summary>
    private static string WithoutLetterKeys(string head)
    {
        var kept = head.Split(Separator, StringSplitOptions.RemoveEmptyEntries).Where(piece =>
        {
            int equals = piece.IndexOf(" = ", StringComparison.Ordinal);
            return equals < 0 || (!piece[..equals].Split(" / ").All(key => key.Length == 1) && !piece[..equals].StartsWith(MoveKeys, StringComparison.Ordinal));
        });
        string joined = string.Join(Separator, kept);
        return joined.Length == 0 ? "" : joined + Separator;
    }

    /// <summary>Between a hint's pieces. Pinned.</summary>
    private const string Separator = " · ";

    /// <summary>
    /// A pane's hint in <paramref name="cells"/> (2026-12-20, the UI polish: in a 90-column window a long one was cut at the end, where <c>Esc</c>
    /// stands): whole when it fits, else its pieces go one at a time, the scroll keys first, then <c>↑/↓ = move</c>, then from the right, never
    /// <c>Enter</c> or <c>Esc</c>; with no room for both, <c>Esc</c> alone. The Alt keys (<see cref="AltKeys"/>) go from their end, so their
    /// prefix stays with the first one left. Pure.
    /// </summary>
    public static string Fitted(string hint, int cells)
    {
        ArgumentNullException.ThrowIfNull(hint);
        if (TextCells.Width(hint) <= cells)
        {
            return hint;
        }

        var pieces = hint.Split(Separator).ToList();
        while (TextCells.Width(string.Join(Separator, pieces)) > cells)
        {
            int at = pieces.FindIndex(piece => piece.EndsWith("= scroll", StringComparison.Ordinal));
            at = at >= 0 ? at : pieces.FindIndex(piece => piece.StartsWith("↑/↓", StringComparison.Ordinal) && piece.EndsWith("= move", StringComparison.Ordinal));
            at = at >= 0 ? at : pieces.FindLastIndex(piece => !Is(piece, "Enter") && !Is(piece, "Esc"));
            at = at >= 0 ? at : pieces.Exists(piece => Is(piece, "Esc")) ? pieces.FindLastIndex(piece => Is(piece, "Enter")) : -1;
            if (at < 0)
            {
                break;
            }

            pieces.RemoveAt(at);
        }

        return string.Join(Separator, pieces);

        static bool Is(string piece, string key) => piece.StartsWith(key, StringComparison.Ordinal);
    }

    /// <summary><paramref name="keys"/> for a page opened from the input line (2026-12-20): its ending <c>Esc = back</c> says <c>Esc = close</c>, there being nothing to go back to. Pure.</summary>
    public static string Closing(string keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        const string Back = "Esc = back";
        return keys.EndsWith(Back, StringComparison.Ordinal) ? keys[..^Back.Length] + "Esc = close" : keys;
    }

    /// <summary>The caption for a filtering tab: null while nothing is typed, else <see cref="Caption"/>.</summary>
    public static string? CaptionOrNull(string filter, int shown, int total) => filter.Length == 0 ? null : Caption(filter, shown, total);
}

using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>A candidate of the command or skill list: what a pick writes and a dim note beside it (the help summary, the skill's description).</summary>
public sealed record CompletionItem(string Text, string Note);

/// <summary>
/// A saved list offered by number (2026-10-27, the completion survey: <c>/prompts</c>, <c>/browser</c>, <c>/youtube unsave</c>): <c>&lt;n&gt;</c>
/// after a head, its item's text as the note on one line (line breaks and runs of spaces folded) cut to <see cref="NoteCells"/>. The numbers
/// are the list's own, from 1. Pure.
/// </summary>
public static class NumberedItems
{
    /// <summary>The widest a note is cut to.</summary>
    public const int NoteCells = 60;

    /// <summary><paramref name="notes"/> as <c>head + n</c>, each noted by its text on one line.</summary>
    public static IReadOnlyList<CompletionItem> Of(string head, IEnumerable<string> notes)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(notes);
        return notes.Select((note, i) => new CompletionItem(head + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Note(note))).ToList();
    }

    /// <summary><paramref name="text"/> on one line, its whitespace runs folded to single spaces, cut to <see cref="NoteCells"/> with an ellipsis.</summary>
    public static string Note(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ScreenPane.Fit(string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), NoteCells);
    }
}

/// <summary>
/// What the argument source answers for a command's argument (2026-09-17): a word list
/// (<paramref name="Words"/>, drawn with their notes, narrowed by the source) — or, for a command
/// whose argument is a sandbox path (<c>/read</c>), the <c>@</c>-mention shape:
/// <paramref name="Paths"/> as <c>WorkingDirectory.Complete</c> lists them (folders first, a
/// trailing <c>/</c>, the folder-mode rules on a pick) and <paramref name="Truncated"/> when a
/// cap cut them. <see cref="IsPathList"/> tells the two apart; <see cref="None"/> opens nothing.
/// </summary>
public sealed record ArgumentList(IReadOnlyList<CompletionItem> Words, IReadOnlyList<string>? Paths = null, bool Truncated = false)
{
    public static readonly ArgumentList None = new([]);

    public bool IsPathList => Paths is not null;
}

/// <summary>
/// A completion list open over the input line: the word's span in the draft
/// (<paramref name="Start"/> is the <c>@</c> of a mention, the <c>/</c> of a command, the first
/// letter of a skill name; <paramref name="End"/> one past the word), the <paramref name="Query"/>
/// between the start (after the <c>@</c>) and the cursor, the <paramref name="Matches"/>
/// (relative paths with a trailing <c>/</c> on a folder; commands; skill names),
/// <paramref name="Truncated"/> when a cap cut them, the highlighted row and the viewport's first
/// row. <see cref="Notes"/>, set on a command or skill list, is the dim note per match (null on
/// the path list).
/// </summary>
public sealed record MentionList(int Start, int End, string Query, IReadOnlyList<string> Matches, bool Truncated, int Cursor, int First)
{
    /// <summary>The dim note per match (a command's summary, a skill's description); null on the path list.</summary>
    public IReadOnlyList<string>? Notes { get; init; }

    /// <summary>What a pick writes ahead of the match (2026-09-17): <c>@</c> on the path list, <c>#</c> on the skill-mention list, <c>$</c> on the tool-mention list (2026-09-19), <c>%</c> on the SQL connections' (2026-09-23), <c>^</c> on the UNC shares' and <c>*</c> on the ComfyUI workflows' (the other way around until 2026-12-29), nothing on a command or argument list.</summary>
    public string Prefix { get; init; } = "";

    /// <summary>Whether this is a word list with notes (a command, an argument, a <c>#</c>skill), drawn by <see cref="MentionCompleter.WordRows"/>; else the path list.</summary>
    public bool IsWordList => Notes is not null;

    /// <summary>The highlight moved by <paramref name="step"/> rows, wrapping at either end.</summary>
    public MentionList Move(int step)
    {
        if (Matches.Count == 0)
        {
            return this;
        }

        int count = Matches.Count;
        return this with { Cursor = ((Cursor + step) % count + count) % count };
    }

    /// <summary>The highlight moved by <paramref name="step"/> rows, stopping at either end (2026-10-14: the wheel and the more row's pages, as the menus' wheel never wraps).</summary>
    public MentionList Step(int step) =>
        Matches.Count == 0 ? this : this with { Cursor = Math.Clamp(Cursor + step, 0, Matches.Count - 1) };
}

/// <summary>
/// The pure side of the input line's @-mention completion: where the <c>@</c>word under the cursor
/// is, what applying a pick writes, and how the list lays out as rows. The disk side is
/// <c>WorkingDirectory.Complete</c>; the keys and the overlay are <see cref="InputLine"/>'s.
/// </summary>
public static class MentionCompleter
{
    /// <summary>The hint row while the list is open. The user's wording (2026-09-16), pinned.</summary>
    public const string Hint = "↑/↓ pick · Enter/Tab apply · Esc close";

    /// <summary>The dim row under the list when a cap cut it. Pinned.</summary>
    public const string TruncatedRow = "… keep typing to narrow the list";

    /// <summary>The most list rows shown, fewer when the window is short (<see cref="ScreenPane.MaxOverlayRows"/>).</summary>
    public const int MaxRows = 8;

    /// <summary>
    /// The <c>@</c>word under the cursor: a word starts at the draft's start or after whitespace
    /// (a line break included) or a paste token, ends at the next of those or the draft's end;
    /// it is a mention when it starts with <c>@</c> and the cursor sits after the <c>@</c> and
    /// no later than its end. <paramref name="query"/> is the text between the <c>@</c> and the
    /// cursor. <c>a@b.com</c> is no mention (the <c>@</c> is inside a word); a bare <c>@</c> is
    /// one with an empty query. A quote straight after the <c>@</c> keeps the word's blanks (2026-12-29, <see cref="QuotedAt"/>), and the query
    /// leaves the quotes out.
    /// </summary>
    public static bool TryFind(string text, int cursor, out int start, out int end, out string query) =>
        TryFind(text, cursor, '@', out start, out end, out query);

    /// <summary>
    /// The same word rule for any <paramref name="trigger"/> character (2026-09-17): <c>@</c> for
    /// the path list, <c>#</c> for the skill-mention list.
    /// </summary>
    public static bool TryFind(string text, int cursor, char trigger, out int start, out int end, out string query)
    {
        ArgumentNullException.ThrowIfNull(text);
        cursor = Math.Clamp(cursor, 0, text.Length);
        if (QuotedAt(text, cursor, out start, out end))
        {
            // Inside a quoted path no other sign opens its list: @"my #1 file is the files' alone.
            bool path = trigger == '@';
            query = path ? text[(start + 1)..cursor].Replace("\"", "", StringComparison.Ordinal) : "";
            return path;
        }

        start = cursor;
        while (start > 0 && !IsBoundary(text[start - 1]))
        {
            start--;
        }

        end = cursor;
        while (end < text.Length && !IsBoundary(text[end]))
        {
            end++;
        }

        if (start < text.Length && text[start] == trigger && cursor > start)
        {
            query = text[(start + 1)..cursor];
            return true;
        }

        query = "";
        return false;
    }

    /// <summary>
    /// Whether the cursor stands in a quoted path mention (2026-12-29, the user's ask: a path with spaces is written <c>@"my notes.txt"</c>): a word
    /// starting <c>@"</c>, its blanks its own up to the closing quote — the next one with no blank before it, so another word's opening quote is not
    /// taken for it — and on to the word's end. Not closed yet, the word reaches the line's end for the cursor, and <paramref name="end"/> is the
    /// end of the piece the cursor is in, so a pick never takes the text typed after it. <c>chat.js</c>' <c>wordEnd</c> is the same rule. Pure.
    /// </summary>
    internal static bool QuotedAt(string text, int cursor, out int start, out int end)
    {
        int i = 0;
        while (i < cursor)
        {
            if (IsBoundary(text[i]))
            {
                i++;
                continue;
            }

            start = i;
            if (text[i] == '@' && i + 1 < text.Length && text[i + 1] == '"')
            {
                int close = i + 2;
                while (close < text.Length && text[close] != '"' && !IsLineEnd(text[close]))
                {
                    close++;
                }

                bool closed = close < text.Length && text[close] == '"' && !char.IsWhiteSpace(text[close - 1]);
                if (!closed)
                {
                    while (close < text.Length && !IsLineEnd(text[close]))
                    {
                        close++;
                    }
                }

                end = closed ? WordEnd(text, close) : close;
                if (cursor <= end)
                {
                    end = closed ? end : WordEnd(text, cursor);
                    return true;
                }

                i = end;
                continue;
            }

            i = WordEnd(text, i);
        }

        start = end = cursor;
        return false;
    }

    private static int WordEnd(string text, int at)
    {
        while (at < text.Length && !IsBoundary(text[at]))
        {
            at++;
        }

        return at;
    }

    private static bool IsLineEnd(char c) => c is '\n' or '\r' || PasteBlocks.IsToken(c);

    /// <summary>
    /// What a pick writes (2026-12-29): the list's sign and the match, a path with a blank in quotes after its <c>@</c>
    /// (<see cref="CompletionWord.Quoted"/>); a command's own path list, with no sign, as it is. Pure.
    /// </summary>
    public static string Written(string prefix, string match) => prefix + (prefix == "@" ? CompletionWord.Quoted(match) : match);

    /// <summary>The blank cells between a word and its note on a command or skill row.</summary>
    public const int NoteGap = 2;

    /// <summary>
    /// The command word under the cursor: the draft's first character is <c>/</c> (index 0, no
    /// leading whitespace), the word runs to the first whitespace or paste token (<paramref name="end"/>)
    /// and the cursor sits after the <c>/</c> and no later than the word's end.
    /// <paramref name="query"/> is the text from the <c>/</c> to the cursor (<c>/se</c>).
    /// <c>see /tmp</c> is no command; a cursor past the word (<c>/settings x</c>) is none either.
    /// </summary>
    public static bool TryFindCommand(string text, int cursor, out int end, out string query)
    {
        ArgumentNullException.ThrowIfNull(text);
        cursor = Math.Clamp(cursor, 0, text.Length);
        end = 0;
        query = "";
        if (text.Length == 0 || text[0] != '/' || cursor < 1)
        {
            return false;
        }

        while (end < text.Length && !IsBoundary(text[end]))
        {
            end++;
        }

        if (cursor > end)
        {
            return false;
        }

        query = text[..cursor];
        return true;
    }

    /// <summary>
    /// A command's argument under the cursor: the draft starts with a <c>/</c>word
    /// (<paramref name="command"/>, as typed — an alias included; the app resolves it) and at least
    /// one whitespace character; the argument runs from the first character after that run
    /// (<paramref name="start"/>; the draft's end when nothing follows) and the cursor sits at or
    /// after it; <paramref name="end"/> is the end of the word the cursor is in (the cursor itself
    /// on whitespace). <paramref name="query"/> is the WHOLE argument text from
    /// <paramref name="start"/> to the cursor, spaces included (<c>delete </c>, <c>stop the big</c>),
    /// so a multi-word argument is one candidate and a word after a complete one (<c>on x</c>)
    /// matches nothing. A cursor inside the whitespace run before more text is no argument.
    /// </summary>
    public static bool TryFindArgument(string text, int cursor, out string command, out int start, out int end, out string query)
    {
        ArgumentNullException.ThrowIfNull(text);
        cursor = Math.Clamp(cursor, 0, text.Length);
        command = query = "";
        start = end = 0;
        if (text.Length == 0 || text[0] != '/')
        {
            return false;
        }

        int word = 0;
        while (word < text.Length && !IsBoundary(text[word]))
        {
            word++;
        }

        if (word == text.Length || !char.IsWhiteSpace(text[word]))
        {
            return false;
        }

        start = word;
        while (start < text.Length && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        if (cursor < start)
        {
            return false;
        }

        end = cursor;
        while (end < text.Length && !IsBoundary(text[end]))
        {
            end++;
        }

        command = text[..word];
        query = text[start..cursor];
        return true;
    }

    /// <summary>
    /// The items whose text starts with <paramref name="query"/> (case ignored), in their order —
    /// and none at all when the query IS one of them: the word is complete, so the list closes
    /// and Enter sends (<c>/exit</c> exits in one press; a longer word sharing the prefix reopens the list at the next letter).
    /// </summary>
    public static IReadOnlyList<CompletionItem> Matches(IReadOnlyList<CompletionItem> items, string query)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(query);
        var matches = new List<CompletionItem>();
        foreach (var item in items)
        {
            if (string.Equals(item.Text, query, StringComparison.OrdinalIgnoreCase))
            {
                // A key typed whole (monitor:, to=) stays open on its values (2026-12-23, #9): it is no answer of its own.
                if (!TakesSpace(item.Text, isWordList: true))
                {
                    continue;
                }

                return [];
            }

            if (item.Text.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(item);
            }
        }

        return matches;
    }

    /// <summary>
    /// Whether a pick is followed by a space (2026-12-23, the completion review's #9): a word-list pick ending in <c>:</c>, <c>=</c> or <c>:\</c>
    /// (<c>monitor:</c>, <c>state:</c>, <c>to=</c>, <c>/tasks</c>' <c>folder:\</c>) takes none, so its values list next; every other word takes one.
    /// A path is the caller's (a folder under folder-remain takes none). The input line and the Web UI's dropdown both ask here, so they agree.
    /// </summary>
    public static bool TakesSpace(string pick, bool isWordList)
    {
        ArgumentNullException.ThrowIfNull(pick);
        return !isWordList || !(pick.EndsWith(':') || pick.EndsWith('=') || pick.EndsWith(":\\", StringComparison.Ordinal));
    }

    /// <summary>
    /// The draft with the word at <paramref name="start"/>..<paramref name="end"/> replaced by
    /// <paramref name="replacement"/> (<c>@path</c>, a command, a skill name) and a space when
    /// <paramref name="space"/> — none for a folder the list stays open on — and the cursor just after it.
    /// </summary>
    public static (string Text, int Cursor) Apply(string text, int start, int end, string replacement, bool space)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(replacement);
        string written = replacement + (space ? " " : "");
        string replaced = string.Concat(text.AsSpan(0, start), written, text.AsSpan(end));
        return (replaced, start + written.Length);
    }

    /// <summary>
    /// The matches in view over <paramref name="capacity"/> rows (<see cref="MenuPane.Viewport"/>): the first and how many, one row fewer
    /// for a truncated path list's note. <see cref="Rows"/>' and <see cref="WordRows"/>' layout, and what a click on the drawn list is
    /// measured against (2026-10-14). Pure.
    /// </summary>
    public static (int First, int Shown) View(MentionList list, int capacity)
    {
        ArgumentNullException.ThrowIfNull(list);
        int room = Math.Max(1, capacity - (!list.IsWordList && list.Truncated ? 1 : 0));
        return MenuPane.Viewport(list.Matches.Count, list.Cursor, room, list.First);
    }

    /// <summary>
    /// The list as overlay rows (markup): the matches in view — <see cref="MenuPane.Viewport"/>
    /// over <paramref name="capacity"/> rows, one fewer when the list is truncated — with
    /// <see cref="MenuPane.Pointer"/> and the menu highlight on the cursor's row, the
    /// <see cref="MenuPane.MoreHint"/> row when the view is cut, then <see cref="TruncatedRow"/>
    /// when a cap cut the matches; and the viewport's new first row. The path list's shape; a
    /// command or skill list draws through <see cref="WordRows"/>.
    /// </summary>
    public static (IReadOnlyList<string> Rows, int First) Rows(MentionList list, int capacity)
    {
        ArgumentNullException.ThrowIfNull(list);
        var (first, shown) = View(list, capacity);
        var rows = new List<string>(shown + 2);
        for (int i = 0; i < shown; i++)
        {
            int r = first + i;
            rows.Add(MenuPane.RowMarkup(Markup.Escape(list.Matches[r]), r == list.Cursor));
        }

        if (shown < list.Matches.Count)
        {
            rows.Add(Theme.DimMarkup(MenuPane.NoPointer + MenuPane.MoreHint(first, shown, list.Matches.Count)));
        }

        if (list.Truncated)
        {
            rows.Add(Theme.DimMarkup(MenuPane.NoPointer + TruncatedRow));
        }

        return (rows, first);
    }

    /// <summary>
    /// A command or skill list as overlay rows: the matches in view (<see cref="MenuPane.Viewport"/>
    /// over <paramref name="capacity"/> rows), each the pointer or its blank, the word padded to the
    /// longest shown plus <see cref="NoteGap"/>, then its note dim — one <see cref="FittedLine"/>
    /// per row, so a long note is cut at the row's edge with an ellipsis (the user's call,
    /// 2026-09-16; Spectre's <c>Overflow.Ellipsis</c> would wrap it), the cursor's row in the menu
    /// highlight throughout; then the <see cref="MenuPane.MoreHint"/> row when the view is cut; and
    /// the viewport's new first row. <see cref="WordRowText"/> is each row's text.
    /// </summary>
    public static (IReadOnlyList<IRenderable> Rows, int First) WordRows(MentionList list, int capacity)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.Notes is null)
        {
            throw new ArgumentException("A word list carries a note per match.", nameof(list));
        }

        var (first, shown) = View(list, capacity);
        int width = 0;
        for (int i = 0; i < shown; i++)
        {
            width = Math.Max(width, TextCells.Width(list.Matches[first + i]));
        }

        width += NoteGap;
        var rows = new List<IRenderable>(shown + 1);
        for (int i = 0; i < shown; i++)
        {
            int r = first + i;
            bool active = r == list.Cursor;
            rows.Add(new FittedLine(
                WordRowText(list.Matches[r], list.Notes[r], width, active),
                active ? Theme.MenuHighlightDim : Theme.DimText,
                leadCells: TextCells.Width(MenuPane.Pointer) + width,
                leadStyle: active ? Theme.MenuHighlight : Theme.Body,
                fill: active));
        }

        if (shown < list.Matches.Count)
        {
            rows.Add(new Markup(Theme.DimMarkup(MenuPane.NoPointer + MenuPane.MoreHint(first, shown, list.Matches.Count))));
        }

        return (rows, first);
    }

    /// <summary>One row of a word list as plain text: the pointer (or its blank), the word padded to <paramref name="width"/> cells, the note. Pinned.</summary>
    public static string WordRowText(string word, string note, int width, bool active)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(note);
        return (active ? MenuPane.Pointer : MenuPane.NoPointer) + word + new string(' ', Math.Max(0, width - TextCells.Width(word))) + note;
    }

    private static bool IsBoundary(char c) => char.IsWhiteSpace(c) || PasteBlocks.IsToken(c);

    /// <summary>
    /// The characters that start a mention: <c>@</c> a path, <c>#</c> a skill, <c>$</c> a tool, <c>%</c> a database connection, <c>^</c> a UNC share,
    /// <c>*</c> a ComfyUI workflow (those two the other way around until 2026-12-29). Pinned. (<c>~</c> listed the picture favorites for a day, 2026-11-29: gone, the user's call, since it
    /// collided with "about ~20" and <c>~/</c> paths.)
    /// </summary>
    public const string Triggers = "@#$%^*";

    /// <summary>
    /// The mention character the word under <paramref name="cursor"/> starts with (2026-09-30, the user's ask: a mention inside a
    /// slash command's text completes as it does in a message), by <see cref="TryFind(string, int, char, out int, out int, out string)"/>'s
    /// word rule — that very method, so the two never drift apart; null for a plain word, a cursor still on the character
    /// itself, or one in the middle of a word (<c>a@b</c>).
    /// </summary>
    public static char? TriggerAt(string text, int cursor)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (char trigger in Triggers)
        {
            if (TryFind(text, cursor, trigger, out _, out _, out _))
            {
                return trigger;
            }
        }

        return null;
    }
}

using NeonSidekick.Files;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>
/// One tab of the info pane: a title in the strip and the content it shows, built on every show (live state) — and, for
/// a tab not shown, once when the pane opens (and again on a width change) to measure it, every tab padded to the
/// tallest one's height (2026-10-01).
/// </summary>
public sealed record InfoTab(string Title, Func<IRenderable> Content)
{
    /// <summary>The tab's toggle on the strip (2026-10-12, <see cref="InfoToggle"/>); null for none (every tab but <c>/help</c>'s Keys).</summary>
    public InfoToggle? Toggle { get; init; }

    /// <summary>
    /// Told the plain text of a content line double-clicked (later on 2026-10-15, the user's ask: <c>/webui</c>'s link opens on a double-click);
    /// the pane stays open. Null: the content takes no clicks, as before.
    /// </summary>
    public Action<string>? LineDoubleClicked { get; init; }

    /// <summary>
    /// Told a double-clicked content line's index and plain text (2026-10-15, the AD gaps plan: a <c>/ad</c> card's row opens that object's card):
    /// true closes the pane as a pressed button does, <see cref="InfoPane.Pressed"/> null and <see cref="InfoPane.ChosenLine"/> the line; false
    /// keeps it open. Tried before <see cref="LineDoubleClicked"/>.
    /// </summary>
    public Func<int, string, bool>? LineChosen { get; init; }

    /// <summary>
    /// The content lines a row cursor visits (2026-11-27, <c>/usage</c> › Context's rows), read each time the content is built; null for no cursor,
    /// as every other tab. ↑/↓ move it, scrolling to keep it shown and handing on to the line scroll past either end.
    /// </summary>
    public Func<IReadOnlyList<int>>? Stops { get; init; }

    /// <summary>
    /// Told Space or Enter on the cursor's stop (its index among <see cref="Stops"/>), awaited with the pane still shown (a flip saves, an MCP
    /// server connects): <see cref="InfoStopResult.Stay"/> rebuilds the content in place.
    /// </summary>
    public Func<int, InfoStopKey, Task<InfoStopResult>>? StopKey { get; init; }

    /// <summary>The stop the cursor starts on when the tab is shown without one given; null for the first.</summary>
    public Func<int>? InitialStop { get; init; }

    /// <summary>
    /// The keys the hint names for the cursor's stop (2026-11-28, the user's call: the hint follows the cursor's row), its index among
    /// <see cref="Stops"/>; null for the fixed <see cref="InfoPane.StopsHintText"/>. The pane builds the hint around it (<see cref="InfoPane.StopsHint"/>).
    /// </summary>
    public Func<int, string>? StopKeys { get; init; }

    /// <summary>
    /// The tab's button on the strip (2026-11-28: <c>/usage</c> › Context's <c>⊟ collapse all</c>, Bench's <c>🗑️ delete all</c>), after the tabs'
    /// titles and a toggle's, drawn idle and only while <see cref="InfoButton.Shown"/>; null for none.
    /// </summary>
    public InfoButton? Button { get; init; }

    /// <summary>
    /// More buttons on the strip (2026-12-02, the user's ask: Bench's <c>▶ run</c> beside <c>🗑️ delete all</c>), after <see cref="Button"/>, each
    /// drawn and answering only while its <see cref="InfoButton.Shown"/>; null for none.
    /// </summary>
    public IReadOnlyList<InfoButton>? Buttons { get; init; }

    /// <summary>The tab's buttons shown now, in strip order: <see cref="Button"/>, then <see cref="Buttons"/>.</summary>
    internal IReadOnlyList<InfoButton> ShownButtons() =>
        [.. (Button is null ? Array.Empty<InfoButton>() : [Button]).Concat(Buttons ?? []).Where(b => b.Shown())];

    /// <summary>
    /// What the tab adds to the plain hint before <c>Esc = close</c> (2026-11-28, the Memory tab's <c>/memory to manage</c>); null for none, the
    /// hint as every other tab's (<see cref="InfoPane.PlainHint"/>).
    /// </summary>
    public string? HintPart { get => field ?? HintNow?.Invoke(); init; }

    /// <summary><see cref="HintPart"/> read at each draw (2026-12-31, the Database tab's, whose buttons go by figures read when the tab is first shown).</summary>
    public Func<string?>? HintNow { get; init; }

    /// <summary>
    /// The content line the tab's <see cref="InfoButton.InContent"/> buttons sit on, read after each build (2026-12-09, Item #10); null for none. A left
    /// click there hits among their titles from <see cref="ButtonGutter"/> cells in, as a strip button's click; the line is no stop.
    /// </summary>
    public Func<int?>? ButtonLine { get; init; }

    /// <summary>The cells before the in-content buttons' first title on <see cref="ButtonLine"/> (the tab's cursor gutter).</summary>
    public int ButtonGutter { get; init; }

    /// <summary>
    /// The tab's sub-tabs (2026-11-28, <c>/usage</c>' System): a second strip while it is on show, ←/→ walking every sub-tab as
    /// <c>/tools</c> walks its own; the tab itself has no content (<see cref="Group"/>). Null for a tab of its own.
    /// </summary>
    public IReadOnlyList<InfoTab>? SubTabs { get; init; }

    /// <summary>
    /// Typing filters the tab instead of finding in it (2026-12-04, <c>/usage</c> › Sessions, the user's pick): the host holds the text
    /// (<see cref="InfoFilter"/>), so it outlives the pane's close and reopen within a visit, and the tab's <see cref="Content"/> reads it. Null for
    /// the find, as every other tab.
    /// </summary>
    public InfoFilter? Filter { get; init; }

    /// <summary>
    /// The box under the tab's content for the cursor's stop (2026-12-04, <c>/usage</c> › Sessions' detail box, the menus' footer band): a rule and
    /// <see cref="MenuPane.FooterRows"/> slab rows, kept while the cursor moves so the pane doesn't jump; null for none, as every other tab.
    /// </summary>
    public Func<int, MenuFooter?>? Footer { get; init; }

    /// <summary>A tab that holds <paramref name="subs"/> and nothing else (2026-11-28): its own content is never built.</summary>
    public static InfoTab Group(string title, IReadOnlyList<InfoTab> subs)
    {
        ArgumentNullException.ThrowIfNull(subs);
        if (subs.Count == 0)
        {
            throw new ArgumentException("At least one sub-tab.", nameof(subs));
        }

        return new InfoTab(title, subs[0].Content) { SubTabs = subs };
    }
}

/// <summary>A key on an <see cref="InfoTab"/>'s stop (2026-11-27); <see cref="Delete"/> (Del or Backspace) and <see cref="Button"/> (a tab button's close) since 2026-11-28.</summary>
public enum InfoStopKey
{
    Space,
    Enter,
    Delete,
    Button,
}

/// <summary>What a stop's key did (2026-11-28: a struct, was a two-value enum).</summary>
public enum InfoStopKind
{
    /// <summary>The pane stays, its content rebuilt with the cursor kept.</summary>
    Stay,

    /// <summary>The pane closes for the host to act and reopen (<see cref="InfoPane.ChosenStop"/>).</summary>
    Close,

    /// <summary>The pane stays with the cursor on <see cref="InfoStopResult.Stop"/>.</summary>
    StayAt,

    /// <summary>The pane stays and shows <see cref="InfoStopResult.Tab"/>, scrolled to <see cref="InfoStopResult.ScrollTo"/>'s line.</summary>
    ShowTab,

    /// <summary>
    /// The key did nothing (2026-11-29, the review of 48472034's #45): the pane stays with nothing rebuilt, so a key a tab has no use for
    /// doesn't measure every tab again.
    /// </summary>
    Ignored,
}

/// <summary>
/// What a stop's key did (2026-11-28, Item #1 of the /usage cleanup: a cursor move and a tab switch were added to Stay and Close): <see cref="Stay"/>,
/// <see cref="Close"/>, <see cref="StayAt"/> a stop, or <see cref="ShowTab"/> a tab (a leaf index) with the first line that reads
/// <see cref="ScrollTo"/> (or starts with it and a space) at the top.
/// </summary>
public readonly record struct InfoStopResult(InfoStopKind Kind, int Stop = -1, int Tab = -1, string? ScrollTo = null)
{
    public static InfoStopResult Stay => new(InfoStopKind.Stay);

    public static InfoStopResult Close => new(InfoStopKind.Close);

    public static InfoStopResult StayAt(int stop) => new(InfoStopKind.StayAt, Stop: stop);

    public static InfoStopResult ShowTab(int tab, string? scrollTo = null) => new(InfoStopKind.ShowTab, Tab: tab, ScrollTo: scrollTo);

    public static InfoStopResult Ignored => new(InfoStopKind.Ignored);
}

/// <summary>
/// A tab button's key (2026-11-28): a character (<c>-</c>, as the toggle's) or a named key with its modifiers (<c>Shift+Del</c>, which has no
/// character). A named key answers only while no find is typed; a character answers Alt+it whatever is typed on a pane that finds (2026-12-09,
/// Item #11), its bare self only where the find is off.
/// </summary>
public readonly record struct InfoKey(char? Char, ConsoleKey? Key = null, ConsoleModifiers Modifiers = 0)
{
    /// <summary>
    /// Whether <paramref name="key"/> is this one: the character typed bare (with Alt alone when <paramref name="alt"/>: a pane that finds or
    /// filters, Item #11's rule, 2026-12-09), or the named key with exactly these modifiers. Backspace is a
    /// Del key too (2026-11-29, the review of 48472034's #47: a Mac's delete key sends it), so Shift+⌫ is Shift+Del.
    /// </summary>
    public bool Matches(ConsoleKeyInfo key, bool alt = false)
    {
        const ConsoleModifiers chords = ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift;
        if (Char is char c)
        {
            return alt
                ? MenuFilter.AltChar(key) == char.ToLowerInvariant(c)
                : !InfoPane.ShiftedLetter(key) && InfoPane.FindChar(key) == c;
        }

        return Key is { } named && (key.Key == named || (named == ConsoleKey.Delete && key.Key == ConsoleKey.Backspace))
            && (key.Modifiers & chords) == Modifiers;
    }
}

/// <summary>
/// A tab's button (2026-11-28, <see cref="InfoTab.Button"/>): <paramref name="Title"/> on the strip, <paramref name="Key"/> pressing it,
/// <paramref name="Shown"/> whether it is drawn and answers now, and <paramref name="Press"/> what it does, told the cursor's stop (-1 for none): a <see cref="InfoStopKind.StayAt"/>
/// (the content rebuilt with the cursor there), a stay, or a <see cref="InfoStopKind.Close"/> (<see cref="InfoPane.ChosenStop"/> with stop -1
/// and <see cref="InfoStopKey.Button"/>).
/// </summary>
public sealed record InfoButton(string Title, InfoKey Key, Func<bool> Shown, Func<int, InfoStopResult> Press)
{
    /// <summary>Drawn lit (<see cref="Theme.TabLit"/>) while true (2026-12-04, Sessions' <c>📁 here</c>): a switch that is on; null for idle always.</summary>
    public Func<bool>? Lit { get; init; }

    /// <summary>
    /// A button drawn in the tab's content, not on the strip (2026-12-09, Item #10: <c>/hf</c>'s settings row over the fit legend, the user's ask: by what
    /// it changes). The tab draws it (<see cref="InfoPane.ButtonRowMarkup"/>) on its <see cref="InfoTab.ButtonLine"/>, where a click presses it; its key
    /// works as any tab button's, the line scrolled away too.
    /// </summary>
    public bool InContent { get; init; }
}

/// <summary>
/// A tab's filter (2026-12-04, <see cref="InfoTab.Filter"/>): <paramref name="Get"/> and <paramref name="Set"/> the host's text, and
/// <paramref name="Caption"/> the status line's dim count while one is typed (<see cref="MenuFilter.CaptionOrNull"/>), read after each build.
/// </summary>
public sealed record InfoFilter(Func<string> Get, Action<string> Set, Func<string?> Caption);

/// <summary>
/// A tab's toggle (2026-10-12, the user's ask: a "key check" action at the top of <c>/help</c>'s Keys tab that shows
/// <c>/keycheck</c>'s list and, pressed again, the Keys tab as it was): <paramref name="Title"/> on the strip after the tabs' titles,
/// <paramref name="Key"/> the key that presses it, <paramref name="Word"/> what the hint calls it, and <paramref name="Content"/> what
/// the tab shows while it is on — built each time it is switched on, never to measure the pane.
/// </summary>
public sealed record InfoToggle(string Title, char Key, string Word, Func<IRenderable> Content);

/// <summary>
/// A button of the whole pane (2026-10-14, the user's ask: <c>/webui</c>'s <c>enabled │ lan</c>, two switches ahead of its address tabs):
/// <paramref name="Title"/> on the strip after the tabs and a tab's toggle, before a tab's own buttons, a dim <c>│</c> before each (2026-12-06,
/// the user's ask: the tabs first; right after the label, ahead of the tabs, until then); <paramref name="Key"/> presses it
/// (while no find is typed), <paramref name="Word"/> is what the hint calls it. Pressed, by its key or a click, the pane closes and
/// <see cref="InfoPane.Pressed"/> names it, for the host to act and open the pane again on what changed.
/// </summary>
public sealed record InfoAction(string Title, char Key, string Word)
{
    /// <summary>Drawn lit (<see cref="Theme.TabLit"/>) as a switch that is on; idle otherwise.</summary>
    public bool Lit { get; init; }
}

/// <summary>
/// The info pane: a box that rises from the bottom of the window over the input row — a tab strip,
/// the active tab's content, a hint row — and closes on ESC. The Claude Code <c>/help</c> shape,
/// kept out of the transcript. It is an overlay of the <see cref="ScreenPane"/>, which draws it and
/// keeps it in place under flow writes and a resize; this class owns the tabs, the viewport and the keys.
///
/// <para>Keys: ESC closes; → and Tab go to the next tab, ← and Shift+Tab to the previous one,
/// wrapping; ↑/↓ scroll the content by a line, PageUp/PageDown by a page, Home/End to either end;
/// a typed character starts a find over the shown tab's lines (2026-10-07, the user's ask, phase 4 of the UI round): the
/// matches marked, the view on the first from its top down, the hint row the find's (<see cref="FindHint"/>); Enter or F3 goes
/// to the next, Shift with either back, Backspace erases, and the first ESC clears it. Every other key is swallowed, so nothing
/// typed by accident lands on the input line.
/// The keys come through the <see cref="KeySource"/> like the input line's, never from the console
/// directly. Without the pane on the screen (no geometry) there is nothing to show and nothing is
/// read: the caller prints instead.</para>
///
/// <para>Mouse: the pane takes the console's mouse for the visit (the injected hook, the one the
/// menu pane uses) and hands it back
/// when it closes; a left click on a tab's title (<see cref="TabAt"/>) switches to that tab exactly
/// as the keys would; one on the × at the corner is ESC; two left clicks off the pane — the
/// transcript, a rule, the hint row — within <see cref="DoubleClick.Interval"/> close it too (later
/// on 2026-09-18, the menu's rule); a single click anywhere else, a right click and a drag do
/// nothing. The terminal's own selection needs Shift while the pane is up, as it does over a draft.</para>
///
/// <para>The viewport is the <see cref="MenuPane"/>'s: the content is laid out at the window's width
/// once per draw, and when it outgrows the rows the window leaves over one transcript row, the strip
/// and the spacer, one fewer row is shown and a dim <see cref="MenuPane.MoreHint"/> row takes the last
/// slot (<see cref="Viewport"/>, pure). Switching tabs starts at the top again. The rows are the
/// <c>Menus max height</c> share of the window (<see cref="ScreenPane.MenuContentRows"/>, 2026-10-01), and
/// every tab is padded with blank rows under its content to the tallest tab's height (the same day, the
/// user's ask: the pane jumped as one tabbed through <c>/help</c> and <c>/usage</c>).</para>
///
/// <para>One tab (2026-10-04, the user's report: the one-tab list panes read <c>/screen list   /screen list</c>): the strip is the
/// label alone, no chip, and the hint is <see cref="SingleTabHintText"/>, with nothing to switch to.</para>
///
/// <para>A tab's toggle (2026-10-12, the user's ask, <see cref="InfoToggle"/>): while that tab is shown its title follows the tabs'
/// after a dim <c>│</c>, lit (<see cref="Theme.TabLit"/>, a switch, so no underline) while on. A click on it or its key — while no find
/// is typed, the menus' rule for a button's key — swaps the tab's content for the toggle's and back, the view from the top as a tab
/// switch starts it; the tab keeps it on for the visit, and the hint names the key (<see cref="ToggleHint"/>).</para>
///
/// <para>The pane's buttons (2026-10-14, the user's ask, <see cref="InfoAction"/>): after the tabs since 2026-12-06 (the user's ask: one rule for
/// every pane, the tabs first), a dim <c>│</c> before each — <c>📱 Web UI │ 192.168.1.217 · 100.78.20.125 │ enabled │ lan │ reset │ copy</c>. Its key or a click closes the pane, and
/// <see cref="Pressed"/> names it for the host to act on (<see cref="ButtonsHint"/>).</para>
/// </summary>
public sealed class InfoPane
{
    /// <summary>The strip's label for <c>/help</c> (the glyph since 2026-09-28, the user's ask: every other pane's label wore one).</summary>
    public const string Title = "❓ Help";

    /// <summary>The hint row under the pane (the find and PgUp/PgDn since 2026-10-07, in the <c>key = what</c> form of the menus' hints). Pinned.</summary>
    public const string HintText = "↑/↓ PgUp/PgDn = scroll · ←/→ = tabs · type = find · Esc = close";

    /// <summary>The hint row while a tab's row cursor is in view (2026-11-27, <c>/usage</c> › Context), for a tab with no <see cref="InfoTab.StopKeys"/>. Pinned.</summary>
    public const string StopsHintText = "↑/↓ = move · Space = on/off · Enter = open · PgUp/PgDn = scroll · ←/→ = tabs · type = find · Esc = close";

    /// <summary>
    /// The hint row while a tab's row cursor is in view, built around the cursor's row's <paramref name="keys"/> (2026-11-28, Item #3 of the
    /// /usage cleanup): <c>↑/↓ = move · keys · PgUp/PgDn = scroll · ←/→ = tabs · type = find · Esc = close</c>; empty keys leave their part out.
    /// Pure, pinned.
    /// </summary>
    /// <remarks>Wider than <paramref name="cells"/> (2026-12-09, Item #15: <c>/hf</c>'s Files keys), <c>PgUp/PgDn = scroll</c> goes, then <c>↑/↓ = move</c>,
    /// as other hints drop their scroll lead; no room given keeps both.</remarks>
    public static string StopsHint(string keys, bool tabs = true, int cells = int.MaxValue)
    {
        string middle = (string.IsNullOrEmpty(keys) ? "" : keys + " · ");
        string end = (tabs ? "←/→ = tabs · " : "") + "type = find · Esc = close";
        string full = "↑/↓ = move · " + middle + "PgUp/PgDn = scroll · " + end;
        if (TextCells.Width(full) <= cells)
        {
            return full;
        }

        string noScroll = "↑/↓ = move · " + middle + end;
        return TextCells.Width(noScroll) <= cells ? noScroll : middle + end;
    }

    /// <summary>
    /// The plain hint (<see cref="HintText"/>, or <see cref="SingleTabHintText"/> with no tabs to switch) with a tab's <see cref="InfoTab.HintPart"/>
    /// before <c>Esc = close</c> (2026-11-28, Item #9 of the /usage cleanup); with no part, exactly those two. Pure, pinned.
    /// </summary>
    public static string PlainHint(bool tabs, string? part)
    {
        string plain = tabs ? HintText : SingleTabHintText;
        return string.IsNullOrEmpty(part) ? plain : plain[..^"Esc = close".Length] + part + " · Esc = close";
    }

    /// <summary>
    /// The hint on a tab that filters (2026-12-04, <see cref="InfoTab.Filter"/>): with the cursor's row in view
    /// <c>↑/↓ = move · keys · ←/→ = tabs · type = filter · Esc = close</c> (no PgUp/PgDn, as the menus' filtering lists have none, so the
    /// filtering form fits 119 cells), else the scroll keys and <paramref name="keys"/> before the filter's; while a filter is typed
    /// <see cref="MenuFilter.Hint"/> swaps the end for <see cref="MenuFilter.FilteringKeys"/>. Pure, pinned.
    /// </summary>
    public static string FilterHint(string keys, string filter, bool cursor, bool tabs = true)
    {
        string head = (cursor ? "↑/↓ = move · " : ScrollLead) + (string.IsNullOrEmpty(keys) ? "" : keys + " · ") + (tabs ? "←/→ = tabs · " : "");
        return MenuFilter.Hint(head + MenuFilter.TypeAndCloseKeys, filter);
    }

    /// <summary>The rows the footer band takes under the content (2026-12-04, <see cref="InfoTab.Footer"/>): its rule and the slab.</summary>
    public const int FooterBandRows = 1 + MenuPane.FooterRows;

    /// <summary>The cursor's mark in the margin of its row (2026-11-27): one cell and a space, where the row's indent was; the menus' since 2026-12-20 (the user's pick: one cursor everywhere).</summary>
    public const string StopPointer = MenuPane.Pointer;

    /// <summary>The hint row under a pane of one tab (2026-10-04): no tabs to switch. Pinned.</summary>
    public const string SingleTabHintText = "↑/↓ PgUp/PgDn = scroll · type = find · Esc = close";

    /// <summary>
    /// The hint row on a tab with a toggle (2026-10-12): <see cref="HintText"/> (or <see cref="SingleTabHintText"/> on a pane of one
    /// tab) with the toggle's key before the find, <c>k = key check</c>. Pinned.
    /// </summary>
    /// <remarks><paramref name="part"/> (2026-11-29): the tab's <see cref="InfoTab.HintPart"/>, kept before <c>Esc = close</c> as <see cref="PlainHint"/> keeps it.</remarks>
    public static string ToggleHint(char key, string word, bool tabs = true, int cells = int.MaxValue, string? part = null) => ButtonsHint([(key, word)], tabs, cells, part: part);

    /// <summary>
    /// The hint row with the pane's buttons (2026-10-14, <see cref="InfoAction"/>, and a tab's toggle before them since 2026-12-07, review #38,
    /// as the strip draws it): each <c>key = word</c> before
    /// the find, in the strip's order, <c>e = on/off · r = lan/local</c>. Pinned. A hint wider than <paramref name="cells"/> leaves out
    /// <see cref="ScrollLead"/> (2026-10-16, the user's ask: every hint fits a 120-column window; ↑/↓ and PgUp/PgDn scroll every info
    /// pane, so they are the words a short row can spare). The pane passes its window's width less one, the Hints bar's room.
    /// </summary>
    /// <remarks>
    /// <paramref name="part"/> (2026-11-29, the Project tab's <c>/code init to draft</c> beside its new source toggle): the tab's
    /// <see cref="InfoTab.HintPart"/> before <c>Esc = close</c>; this branch dropped it until then.
    /// </remarks>
    public static string ButtonsHint(IReadOnlyList<(char Key, string Word)> buttons, bool tabs = true, int cells = int.MaxValue, bool find = true, string? part = null)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        var rest = new System.Text.StringBuilder(tabs ? "←/→ = tabs · " : "");
        if (find)
        {
            // A pane that finds presses its buttons with Alt (2026-12-09, Item #11, the user's call: Shift+letter started a find since 2026-10-15),
            // one Alt prefix for them all.
            if (buttons.Count > 0)
            {
                rest.Append(MenuFilter.AltKeys([.. buttons])).Append(" · ");
            }

            rest.Append("type = find · ");
        }
        else
        {
            // A pane with its find off (2026-11-04, self-update): the bare letters, and no find named.
            foreach (var (key, word) in buttons)
            {
                rest.Append(key).Append(" = ").Append(word).Append(" · ");
            }
        }

        if (!string.IsNullOrEmpty(part))
        {
            rest.Append(part).Append(" · ");
        }

        string tail = rest.Append("Esc = close").ToString();
        string full = ScrollLead + tail;
        return TextCells.Width(full) > cells ? tail : full;
    }

    /// <summary>What leads <see cref="ButtonsHint"/> while the window has room for it (2026-10-16).</summary>
    public const string ScrollLead = "↑/↓ PgUp/PgDn = scroll · ";

    /// <summary>
    /// The Hints bar's room in a 120-column window, the width every hint is held to (2026-10-16, the user's ask; the bar draws a
    /// hint in the window's width less one, <c>ScreenPane.WriteHintsRow</c>). Pinned by <c>ConsistencyPassTests</c>.
    /// </summary>
    public const int HintCells = 119;

    /// <summary>What sits between the tabs' last title and a toggle's (2026-10-12): a dim bar, one cell as <see cref="TitleSeparator"/>, so the layout is the strip's.</summary>
    public const string ToggleSeparator = "│";

    /// <summary>The longest find (the menus' filter's cap).</summary>
    public const int FindMaxLength = MenuFilter.MaxLength;

    /// <summary>
    /// The hint row while a find is typed (2026-10-07, phase 4 of the UI round): the text, which match of how many the view is
    /// on and the keys; with none, the keys that get out of it. Pinned.
    /// </summary>
    public static string FindHint(string find, int index, int count) =>
        count > 0
            ? $"find: {find} · {(index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)} of {count.ToString(System.Globalization.CultureInfo.InvariantCulture)} · Enter = next · {FindBack} = back · Esc = clear"
            : $"find: {find} · no match · Backspace = erase · Esc = clear";

    /// <summary>The rows above the content when the strip fits one row: the strip and the spacer; a strip that takes more rows (<see cref="TabStripLayout"/>) adds them.</summary>
    public const int HeaderRows = 2;

    /// <summary>Content lines one wheel notch scrolls (Windows' own lines-per-notch default); a notch lands anywhere, the pane is modal.</summary>
    public const int WheelLines = 3;

    private const int DefaultHeight = 24;

    private readonly ScreenPane _pane;
    private readonly KeySource _keys;
    private readonly Action<bool>? _mouse;
    private readonly DoubleClick _clicks;

    /// <summary>
    /// Whether a double-click on tab <paramref name="active"/>'s lines does something: a handler for them, its toggle (if any) off. The click's
    /// test and the aim's, one rule (2026-11-07, the code review).
    /// </summary>
    private bool LinesAct(IReadOnlyList<InfoTab> tabs, int active) =>
        (tabs[active].LineDoubleClicked is not null || tabs[active].LineChosen is not null) && !(tabs[active].Toggle is not null && _toggled.Contains(active));

    private int _first;
    private int _shown;
    private int _count;
    private int _stripRows = 1;

    // A content line's double-click target, apart from the outside parts' (later on 2026-10-15).
    private const int ContentClickBase = 1_000_000;
    // Whether the last draw put the more row under the content (2026-10-14: a click on it pages).
    private bool _moreShown;
    private readonly Func<string?>? _clipboard;
    private int _width = int.MaxValue;

    // The tallest tab's content lines and the width they were laid out at (2026-10-01): every tab is padded to it, so the
    // pane keeps its height as one tabs through it; −1 = not measured this visit.
    private int _tallest;
    private int _tallestWidth = -1;

    // The shown tab's laid-out lines, its index and the width (2026-10-03, the user's ask: a held arrow in /sys lagged, every
    // press building the tab afresh — the prompt's facts, the skill scan — and wrapping all of it): a scroll draws from these;
    // a tab switch, a new width or a new visit builds again. −1 = none this visit.
    private List<SegmentLine>? _content;
    private int _contentTab = -1;
    private int _contentWidth = -1;
    private bool _contentToggled;

    // The tabs whose toggle is on this visit (2026-10-12, InfoToggle): kept across a tab switch, cleared when the pane opens.
    private readonly HashSet<int> _toggled = [];

    // The find (2026-10-07, phase 4 of the UI round): the text typed this visit, where it occurs in the shown tab's lines and
    // which of those the view is on. The places are worked out again when the text, the tab or the width moves; _findMoved says
    // the text or the tab did, so the find starts again from the view's top; _seek scrolls the one it is on into view.
    private string _find = "";
    private List<TextFind.Hit> _hits = [];
    private int _hit;
    private string _hitsFind = "";
    private int _hitsTab = -1;
    private int _hitsWidth = -1;
    private bool _findMoved;
    private bool _seek;

    /// <param name="mouse">Takes (true) or hands back (false) the console's mouse; null when the screen has none to take.</param>
    /// <param name="clipboard">The clipboard's text a right-click pastes into the find (2026-10-14, the user's call); null = a right-click is nothing.</param>
    public InfoPane(ScreenPane pane, KeySource keys, Action<bool>? mouse = null, Func<string?>? clipboard = null)
    {
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));
        _mouse = mouse;
        _clipboard = clipboard;
        _clicks = new DoubleClick(pane.Time);
    }

    /// <summary>
    /// What follows the label when there are titles (2026-10-07, the user's pick): a space and a dim bar, two cells as the
    /// two-space gap it replaced, so the first title's column is where it was. A later row of a wrapped strip carries the bar
    /// on under it, a column of its own between the label and the titles.
    /// </summary>
    public const string LabelSeparator = " │";

    /// <summary>What sits between two titles (2026-10-07): one dim dot, where two blank cells were, so the strip is a cell shorter per title and reads as one row of choices.</summary>
    public const string TitleSeparator = "·";

    /// <summary>
    /// The separator before a button that starts a group of its own (2026-12-07, <c>/hf</c>'s one-row legend: this PC's filters │ the capabilities).
    /// One cell, as <see cref="TitleSeparator"/>, so a row's layout and its clicks are the same either way.
    /// </summary>
    public const string GroupSeparator = "│";

    /// <summary>The cells between the label and the first title's highlight (<see cref="LabelSeparator"/>).</summary>
    private const int LabelGap = 2;

    /// <summary>The cells between one title's highlight and the next's (<see cref="TitleSeparator"/>).</summary>
    private const int TitleGap = 1;

    /// <summary>
    /// The strip: the label, the <see cref="LabelSeparator"/>, then every title with a space either side (so the strip does not
    /// shift when the mark moves) and a <see cref="TitleSeparator"/> between them, the active one <see cref="Theme.TabActive"/>
    /// (underlined, 2026-10-07; highlighted as the cursor's row before), the others <see cref="Theme.TabIdle"/>. A title with a
    /// badge (<paramref name="badges"/>, by index; null or a null entry for none) wears it right after, inside its click span. Pinned.
    /// </summary>
    public static string TabStripMarkup(string label, IReadOnlyList<string> titles, int active, IReadOnlyList<string?>? badges = null) =>
        TabStripRows(label, titles, Set(active), Theme.TabActive, int.MaxValue, badges)[0];

    /// <summary>The strip of a page's tabs and its buttons (<see cref="TabStripRows(string, IReadOnlyList{string}, int, IReadOnlyList{string}, IReadOnlySet{int}, int, IReadOnlySet{int}?, IReadOnlyList{string?}?)"/>) on one row.</summary>
    public static string TabStripMarkup(string label, IReadOnlyList<string> tabs, int active, IReadOnlyList<string> buttons, IReadOnlySet<int> lit, IReadOnlyList<string?>? badges = null) =>
        TabStripRows(label, tabs, active, buttons, lit, int.MaxValue, badges: badges)[0];

    /// <summary>
    /// Where each title of the strip sits at <paramref name="width"/> columns: its row and the column
    /// its highlight starts in. A strip wider than the row's budget breaks between titles, and every
    /// row after the first starts at the column of the first title, so a title that does not fit lines
    /// up under the one above instead of dropping to column 0 under the label (2026-09-27, the user's
    /// ask: Spectre's word-wrap had put /tools' Options under the 🛠️ label, where no click reached it).
    /// The budget is the one <see cref="ScreenPane"/> tests before drawing the
    /// <see cref="ScreenPane.CloseGlyph"/>, so the first row always keeps the ×; the later rows take the
    /// same budget so the columns stay even. A title too wide for any row sits alone on its own. A badge counts in its
    /// title's cells (<see cref="TitleCells"/>). The label is the one the strip shows (<see cref="StripLabel"/>, 2026-11-07). A title in
    /// <paramref name="rowStarts"/> starts a row of its own whatever room is left (2026-12-19, the user's ask: <c>/favorites</c>' buttons under its
    /// tabs, <see cref="MenuButton.RowStart"/>); everything that measures the strip is handed the same ones. Pure.
    /// </summary>
    public static (int Rows, (int Row, int Column)[] Places) TabStripLayout(string label, IReadOnlyList<string> titles, int width, IReadOnlyList<string?>? badges = null, IReadOnlySet<int>? rowStarts = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        return Layout(StripIndent(StripLabel(label, titles, width, badges, rowStarts)), titles, width, badges, rowStarts);
    }

    /// <summary>
    /// <paramref name="label"/> as the strip of <paramref name="titles"/> shows it in a window <paramref name="width"/> cells wide (2026-11-07, the
    /// code review: <c>/tasks</c>' label holds the folder's path, and a long one pushed the titles onto more rows than the clicks counted and off
    /// the window). Whole while it fits its cap, or while the whole label still lays the strip out in <see cref="MaxStripRows"/> rows or fewer
    /// with every title on its row, so a wide window that works stays as it is. Else cut to the cap: half the window, less if the widest title
    /// needs more room, never under <see cref="MinLabelCells"/>. The cut keeps everything up to the last <see cref="LabelPartSeparator"/> whole
    /// when that leaves <see cref="MinLabelTailCells"/> or more for the rest, which then loses its front (a path keeps its innermost folders);
    /// else the label keeps both its ends around the "…". A strip with no titles keeps its label: it wraps, with nothing to misclick. Only the
    /// first strip decides: the second strip (<see cref="SubStripLayout"/>) is handed the label already cut. Pure.
    /// </summary>
    public static string StripLabel(string label, IReadOnlyList<string> titles, int width, IReadOnlyList<string?>? badges = null, IReadOnlySet<int>? rowStarts = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(titles);
        if (titles.Count == 0)
        {
            return label;
        }

        int budget = StripBudget(width);
        int widest = Enumerable.Range(0, titles.Count).Max(i => TitleCells(titles, badges, i));
        int spacing = TextCells.Width(TextCells.Spaced(label)) - TextCells.Width(label);   // a selector's space where the terminal draws it narrow
        int cap = Math.Max(MinLabelCells, Math.Min(width / 2, budget - widest - LabelGap - spacing));
        if (TextCells.Width(label) <= cap)
        {
            return label;
        }

        var (rows, places) = Layout(StripIndent(label), titles, width, badges, rowStarts);
        bool runsOff = Enumerable.Range(0, titles.Count).Any(i => places[i].Column + TitleCells(titles, badges, i) > budget);
        if (rows <= MaxStripRows && !runsOff)
        {
            return label;
        }

        int split = label.LastIndexOf(LabelPartSeparator, StringComparison.Ordinal);
        if (split >= 0)
        {
            string head = label[..(split + LabelPartSeparator.Length)];
            int rest = cap - TextCells.Width(head);
            if (rest >= MinLabelTailCells)
            {
                return head + ScreenPane.FitTail(label[head.Length..], rest);
            }
        }

        // Both ends around one "…": the front's cut leaves its own, the back's is dropped.
        int front = (cap - 1) / 2;
        return ScreenPane.Fit(label, front + 1) + ScreenPane.FitTail(label, cap - front)[1..];
    }

    /// <summary>The most rows a strip takes with its whole label before <see cref="StripLabel"/> cuts it (2026-11-07).</summary>
    public const int MaxStripRows = 3;

    /// <summary>The fewest cells <see cref="StripLabel"/> cuts a label to (2026-11-07).</summary>
    public const int MinLabelCells = 12;

    /// <summary>The fewest cells <see cref="StripLabel"/> keeps for what follows the last <see cref="LabelPartSeparator"/> (2026-11-07).</summary>
    public const int MinLabelTailCells = 8;

    /// <summary>The separator between a label's parts (<c>🗓️ Tasks · PC · \Folder</c>): <see cref="StripLabel"/> keeps what comes before the last one whole when it can.</summary>
    public const string LabelPartSeparator = " · ";

    /// <summary>
    /// The second strip under a tab that holds sub-tabs (2026-10-10, the user's call: <c>/tools</c>' Database and Media), laid out as
    /// <see cref="TabStripLayout"/> lays out the first's later rows, its titles starting <see cref="SubStripLead"/>'s cells further in,
    /// under the strip of <paramref name="label"/>. Pure.
    /// </summary>
    public static (int Rows, (int Row, int Column)[] Places) SubStripLayout(string label, IReadOnlyList<string> titles, int width, IReadOnlyList<string?>? badges = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        return Layout(StripIndent(label) + TextCells.Width(SubStripLead), titles, width, badges);
    }

    /// <summary>
    /// What leads the second strip's first row, after the bar (2026-10-10): a space and a hook, so its titles read as the active tab's
    /// own; a later row of it is indented by as many cells.
    /// </summary>
    public const string SubStripLead = " ↳";

    /// <summary>The column the first title's highlight starts in, after <paramref name="label"/> and the <see cref="LabelSeparator"/>.</summary>
    private static int StripIndent(string label) => TextCells.Width(TextCells.Spaced(label)) + LabelGap;

    /// <summary>The cells a strip's row has for its titles: the window less the last column and the ×'s room.</summary>
    private static int StripBudget(int width) => width - 1 - ScreenPane.TrailerGap - TextCells.Width(ScreenPane.CloseGlyph);

    private static (int Rows, (int Row, int Column)[] Places) Layout(int indent, IReadOnlyList<string> titles, int width, IReadOnlyList<string?>? badges, IReadOnlySet<int>? rowStarts = null)
    {
        ArgumentNullException.ThrowIfNull(titles);
        int budget = StripBudget(width);
        var places = new (int Row, int Column)[titles.Count];
        int row = 0;
        int column = indent;
        bool first = true;
        for (int i = 0; i < titles.Count; i++)
        {
            int cells = TitleCells(titles, badges, i);
            if (!first && (column + cells > budget || rowStarts?.Contains(i) == true))
            {
                row++;
                column = indent;
            }

            places[i] = (row, column);
            column += cells + TitleGap;
            first = false;
        }

        return (row + 1, places);
    }

    /// <summary>
    /// The strip laid out for <paramref name="width"/> columns (<see cref="TabStripLayout"/>): one markup
    /// line per row, the first as <see cref="TabStripMarkup"/> draws it, the later ones indented to the
    /// first title's column, the <see cref="LabelSeparator"/>'s bar carried down, with the same separators and styles. The titles in
    /// <paramref name="off"/> (2026-10-16, <see cref="MenuTab.Off"/>) are drawn <see cref="Theme.TabOff"/>, the active one among them
    /// <see cref="Theme.TabActiveOff"/>; null for none, the strip byte for byte as before.
    /// </summary>
    public static IReadOnlyList<string> TabStripRows(string label, IReadOnlyList<string> titles, int active, int width, IReadOnlyList<string?>? badges = null, IReadOnlySet<int>? off = null) =>
        TabStripRows(label, titles, Set(active), Theme.TabActive, width, badges, off: off);

    /// <summary>
    /// The strip with a toggle after the titles (2026-10-12, <see cref="InfoToggle"/>): <paramref name="toggle"/>'s title laid out as one
    /// more title (so <see cref="TabAt(string, IReadOnlyList{string}, int, int, int, IReadOnlyList{string?}?)"/> over the titles and it
    /// answers <c>titles.Count</c> on it), after a dim <see cref="ToggleSeparator"/>, <see cref="Theme.TabLit"/> while on. Pinned.
    /// </summary>
    public static IReadOnlyList<string> TabStripRows(string label, IReadOnlyList<string> titles, int active, int width, (string Title, bool On) toggle)
    {
        ArgumentNullException.ThrowIfNull(titles);
        return TabStripRows(label, [.. titles, toggle.Title], Set(active), Theme.TabActive, width, null, toggle: toggle.On);
    }

    /// <summary>
    /// The strip with the pane's buttons after the titles (2026-10-14, <see cref="InfoAction"/>; ahead of them until 2026-12-06, when the user
    /// asked for the tabs first: the pane-wide actions keep their place whichever tab is on show, and a tab's own buttons stay last): the titles
    /// and a tab's toggle as ever, then each action laid out as one more title (so a click's
    /// <see cref="TabAt(string, IReadOnlyList{string}, int, int, int, IReadOnlyList{string?}?)"/> over the titles, the toggle and the actions answers
    /// in that order), a dim <see cref="ToggleSeparator"/> before each, lit while <see cref="InfoAction.Lit"/>. Pinned.
    /// </summary>
    public static IReadOnlyList<string> TabStripRows(string label, IReadOnlyList<InfoAction> actions, IReadOnlyList<string> titles, int active, int width, (string Title, bool On)? toggle = null)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(titles);
        string[] all = [.. titles, .. toggle is { } t ? [t.Title] : Array.Empty<string>(), .. actions.Select(a => a.Title)];
        return TabStripRows(label, all, Set(active), Theme.TabActive, width, null, toggle: toggle?.On, actions: actions);
    }

    /// <summary>
    /// The strip of a page's <paramref name="tabs"/>, then its <paramref name="buttons"/> (2026-12-20, the user's ask: <c>/memory</c>'s title row as
    /// <c>/webui</c>'s, its buttons apart from its tabs): a dot between two tabs, a dim <see cref="ToggleSeparator"/> before each button, the tab on
    /// show (<paramref name="active"/>; −1 for none) underlined, and a button in <paramref name="lit"/> (a switch that is on, later on 2026-09-29)
    /// <see cref="Theme.TabLit"/>, with no underline: the underline always means the tab one is on. The bar is the dot's one cell, so the
    /// layout and its clicks are those of the titles in a row, tabs first. <paramref name="rowStarts"/> and the tabs' <paramref name="badges"/> (2026-12-20) count them so too. Pinned.
    /// </summary>
    public static IReadOnlyList<string> TabStripRows(string label, IReadOnlyList<string> tabs, int active, IReadOnlyList<string> buttons, IReadOnlySet<int> lit, int width, IReadOnlySet<int>? rowStarts = null, IReadOnlyList<string?>? badges = null)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        ArgumentNullException.ThrowIfNull(buttons);
        ArgumentNullException.ThrowIfNull(lit);
        return TabStripRows(label, [.. tabs, .. buttons], Set(active), Theme.TabActive, width, badges,
            buttons: buttons.Count, litButtons: [.. Enumerable.Range(0, buttons.Count).Select(lit.Contains)], rowStarts: rowStarts);
    }

    /// <summary>
    /// The second strip (2026-10-10, <see cref="SubStripLayout"/>): every row the label's width of blanks and the bar carried down, the
    /// first then <see cref="SubStripLead"/>, the titles drawn as the first strip draws them, <paramref name="active"/> underlined, those in
    /// <paramref name="off"/> dim and italic (2026-10-16). Its <c>│</c> dividers (2026-12-04, <c>/settings</c> › Servers') went on 2026-12-06 with
    /// that group (the user's ask: Local and Frontier, each one kind of server). Pinned.
    /// </summary>
    public static IReadOnlyList<string> SubStripRows(string label, IReadOnlyList<string> titles, int active, int width, IReadOnlyList<string?>? badges = null, IReadOnlySet<int>? off = null) =>
        TabStripRows(label, titles, Set(active), Theme.TabActive, width, badges, sub: true, off: off);

    private static IReadOnlySet<int> Set(int active) => active < 0 ? new HashSet<int>() : new HashSet<int> { active };

    /// <summary>The badge of title <paramref name="i"/>: null for none, and for an empty one.</summary>
    private static string? BadgeOf(IReadOnlyList<string?>? badges, int i) =>
        badges is not null && i < badges.Count && !string.IsNullOrEmpty(badges[i]) ? badges[i] : null;

    /// <summary>
    /// The cells title <paramref name="i"/> takes, its click span: a space either side, the title, and its badge right after it. The title as
    /// drawn, <see cref="TextCells.Spaced"/> (2026-12-16, the user's iTerm2 screenshot: <c>✏️persona</c>, <c>🛠️tools</c>), so callers pass it plain.
    /// </summary>
    private static int TitleCells(IReadOnlyList<string> titles, IReadOnlyList<string?>? badges, int i) =>
        TextCells.Width(TextCells.Spaced(titles[i])) + 2 + (BadgeOf(badges, i) is { } badge ? TextCells.Width(badge) : 0);

    // toggle: null for a strip of titles alone; else the title after the tabs' is a toggle's (2026-10-12), on or off. actions: the pane's
    // buttons, after the tabs and the toggle (2026-12-06; the first titles from 2026-10-14), a bar before each. off: the plain titles whose
    // switch is off (2026-10-16), dim and italic.
    // buttons (2026-11-28, InfoTab.Button; a count since 2026-12-02, InfoTab.Buttons): the last titles are a tab's buttons, after a toggle's
    // when both, each drawn idle after a dim bar.
    // litButtons (2026-12-04, InfoButton.Lit): per button, whether it is drawn lit. rowStarts: the titles that start a row (2026-12-19).
    private static IReadOnlyList<string> TabStripRows(string label, IReadOnlyList<string> titles, IReadOnlySet<int> active, Style lit, int width, IReadOnlyList<string?>? badges, bool sub = false, bool? toggle = null, IReadOnlyList<InfoAction>? actions = null, IReadOnlySet<int>? off = null, int buttons = 0, IReadOnlyList<bool>? litButtons = null, IReadOnlySet<int>? rowStarts = null)
    {
        int actionCount = actions?.Count ?? 0;
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(titles);
        ArgumentNullException.ThrowIfNull(active);
        // The first strip's label cut once, here, and laid out with it (2026-11-07): never cut again from the cut one. The second strip's
        // arrives cut (MenuPane passes the first strip's).
        if (!sub)
        {
            label = StripLabel(label, titles, width, badges, rowStarts);
        }

        var (rows, places) = sub ? SubStripLayout(label, titles, width, badges) : Layout(StripIndent(label), titles, width, badges, rowStarts);
        string separator = Theme.TabSeparator.ToMarkup();
        string bar = $"[{separator}]{Markup.Escape(LabelSeparator)}[/]";
        var lines = new System.Text.StringBuilder[rows];
        for (int r = 0; r < rows; r++)
        {
            // A later row starts with the label's width of spaces and the bar, so its first title lands in the first title's column.
            lines[r] = new System.Text.StringBuilder(r == 0 && !sub ? $"[{Theme.Label.ToMarkup()}]{Markup.Escape(TextCells.Spaced(label))}[/]" : new string(' ', TextCells.Width(TextCells.Spaced(label))));
            if (titles.Count > 0)
            {
                lines[r].Append(bar);
                if (sub)
                {
                    // The second strip's hook on its first row, blanks as wide under it (2026-10-10).
                    lines[r].Append(r == 0 ? $"[{separator}]{Markup.Escape(SubStripLead)}[/]" : new string(' ', TextCells.Width(SubStripLead)));
                }
            }
        }

        // From the end (2026-12-06): a tab's buttons last, the pane's actions before them, the toggle before those, the tabs first.
        int actionStart = titles.Count - buttons - actionCount;
        for (int i = 0; i < titles.Count; i++)
        {
            var line = lines[places[i].Row];
            bool isButton = i >= titles.Count - buttons;
            bool isAction = i >= actionStart && i < titles.Count - buttons;
            bool isToggle = toggle is not null && i == actionStart - 1;
            if (i > 0 && places[i - 1].Row == places[i].Row)
            {
                line.Append($"[{separator}]{(isToggle || isButton || isAction ? ToggleSeparator : TitleSeparator)}[/]");
            }

            // The spaces either side are unstyled (2026-10-07): the underline sits under the title alone; the click still takes them.
            var style = isAction ? (actions![i - actionStart].Lit ? Theme.TabLit : Theme.TabIdle)
                : isButton ? (litButtons is { } litOnes && i - (titles.Count - buttons) is int b && b < litOnes.Count && litOnes[b] ? Theme.TabLit : Theme.TabIdle)
                : isToggle ? (toggle == true ? Theme.TabLit : Theme.TabIdle)
                : off is not null && off.Contains(i) ? (active.Contains(i) ? Theme.TabActiveOff : Theme.TabOff)
                : active.Contains(i) ? lit : Theme.TabIdle;
            line.Append($" [{style.ToMarkup()}]{Markup.Escape(TextCells.Spaced(titles[i]))}[/]");
            if (BadgeOf(badges, i) is { } badge)
            {
                // Outside the title's style (2026-10-07): never underlined, its own colour on every tab.
                line.Append($"[{Theme.TabBadge.ToMarkup()}]{Markup.Escape(badge)}[/]");
            }

            line.Append(' ');
        }

        var result = new string[rows];
        for (int r = 0; r < rows; r++)
        {
            result[r] = lines[r].ToString();
        }

        return result;
    }

    /// <summary>
    /// A row of buttons with no label (2026-12-06, <see cref="MenuPage.ButtonsAt"/>: <c>/server</c>'s filters under its Embedded heading): every
    /// title with a space either side and a <see cref="TitleSeparator"/> between, laid out from column 0 as the strip lays its titles out, those
    /// in <paramref name="lit"/> <see cref="Theme.TabLit"/>, the others <see cref="Theme.TabIdle"/>. One row; the list cuts it when narrow. A title in
    /// <paramref name="breaks"/> starts a group: <see cref="GroupSeparator"/> before it, dim as the <c>·</c> (2026-12-07). Pinned.
    /// </summary>
    public static string ButtonRowMarkup(IReadOnlyList<string> titles, IReadOnlySet<int> lit, IReadOnlySet<int>? breaks = null)
    {
        ArgumentNullException.ThrowIfNull(titles);
        ArgumentNullException.ThrowIfNull(lit);
        string separator = Theme.TabSeparator.ToMarkup();
        var line = new System.Text.StringBuilder();
        for (int i = 0; i < titles.Count; i++)
        {
            if (i > 0)
            {
                line.Append($"[{separator}]{(breaks?.Contains(i) == true ? GroupSeparator : TitleSeparator)}[/]");
            }

            line.Append($" [{(lit.Contains(i) ? Theme.TabLit : Theme.TabIdle).ToMarkup()}]{Markup.Escape(TextCells.Spaced(titles[i]))}[/] ");
        }

        return line.ToString();
    }

    /// <summary>Which button of <see cref="ButtonRowMarkup"/> a click at column <paramref name="x"/> (from the row's first cell) lands on; null between two, before or past them. Pure.</summary>
    public static int? ButtonRowAt(IReadOnlyList<string> titles, int x)
    {
        ArgumentNullException.ThrowIfNull(titles);
        return At(Layout(0, titles, int.MaxValue, null).Places, titles, null, x, 0);
    }

    /// <summary>
    /// Which tab a click at column <paramref name="x"/> of the strip lands on: the title's
    /// highlighted cells (the title and its one space either side), laid out as
    /// <see cref="TabStripMarkup"/> draws them from column 0; null on the label, a gap, past the
    /// end or before the start. Shared with the <see cref="MenuPane"/>. Pure.
    /// </summary>
    public static int? TabAt(string label, IReadOnlyList<string> titles, int x) => TabAt(label, titles, int.MaxValue, x, 0);

    /// <summary>
    /// <see cref="TabAt(string, IReadOnlyList{string}, int)"/> on the strip laid out for
    /// <paramref name="width"/> columns (<see cref="TabStripLayout"/>): the click's
    /// <paramref name="row"/> of the strip as well as its column; null on the indent of a later row. A click on a badge is
    /// its tab's. Pure.
    /// </summary>
    public static int? TabAt(string label, IReadOnlyList<string> titles, int width, int x, int row, IReadOnlyList<string?>? badges = null, IReadOnlySet<int>? rowStarts = null) =>
        At(TabStripLayout(label, titles, width, badges, rowStarts).Places, titles, badges, x, row);

    /// <summary>Which sub-tab a click at column <paramref name="x"/> of the second strip's <paramref name="row"/> lands on (2026-10-10, <see cref="SubStripLayout"/>); null off every title. Pure.</summary>
    public static int? SubTabAt(string label, IReadOnlyList<string> titles, int width, int x, int row, IReadOnlyList<string?>? badges = null) =>
        At(SubStripLayout(label, titles, width, badges).Places, titles, badges, x, row);

    private static int? At((int Row, int Column)[] places, IReadOnlyList<string> titles, IReadOnlyList<string?>? badges, int x, int row)
    {
        for (int i = 0; i < titles.Count; i++)
        {
            int cells = TitleCells(titles, badges, i);
            if (places[i].Row == row && x >= places[i].Column && x < places[i].Column + cells)
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>
    /// The tab keys, shared with the <see cref="MenuPane"/>: +1 for → or Tab, -1 for ← or
    /// Shift+Tab, null for any other key. On a strip with sub-tabs (2026-10-10) the arrows walk every sub-tab and Tab a whole
    /// tab (<see cref="MenuPane.StepLeaf"/>); elsewhere the two are the same. Pure.
    /// </summary>
    public static int? TabStep(ConsoleKeyInfo key)
    {
        if (key.Key == ConsoleKey.RightArrow || (key.Key == ConsoleKey.Tab && (key.Modifiers & ConsoleModifiers.Shift) == 0))
        {
            return 1;
        }

        return key.Key == ConsoleKey.LeftArrow || key.Key == ConsoleKey.Tab ? -1 : null;
    }

    /// <summary>
    /// Which content lines to show: all of them when <paramref name="count"/> fits <paramref name="capacity"/>;
    /// otherwise one fewer than the capacity (the more row takes the last slot), starting at
    /// <paramref name="first"/> clamped so the last page is full. Pure.
    /// </summary>
    public static (int First, int Shown) Viewport(int count, int capacity, int first)
    {
        if (count <= 0 || capacity <= 0)
        {
            return (0, 0);
        }

        if (count <= capacity)
        {
            return (0, count);
        }

        int shown = Math.Max(1, capacity - 1);
        return (Math.Clamp(first, 0, count - shown), shown);
    }

    /// <summary>The pane's button (<see cref="InfoAction"/>) that closed the last visit, or null when it closed otherwise.</summary>
    public InfoAction? Pressed { get; private set; }

    /// <summary>The content line a tab's <see cref="InfoTab.LineChosen"/> closed the last visit on (its text), or null when it closed otherwise.</summary>
    public string? ChosenLine { get; private set; }

    /// <summary>
    /// The tab (its leaf index), stop and key that closed the pane (2026-11-27, <see cref="InfoStopResult.Close"/>; the tab since 2026-11-28, so a
    /// host with stops on two tabs tells them apart; stop -1 and <see cref="InfoStopKey.Button"/> for a tab button's close); null otherwise.
    /// </summary>
    public (int Tab, int Stop, InfoStopKey Key)? ChosenStop { get; private set; }

    /// <summary>The status line's text while one shows (2026-11-28, <see cref="Status"/>); null for none. For tests.</summary>
    public string? StatusLine => _status?.Text;

    // The status line (2026-11-28, Item #5 of the /usage cleanup): drawn in the spacer under the strip, cleared by the next key.
    private (MenuPane.NoticeKind Kind, string Text)? _status;

    // The visit, for a status written while a stop's handler awaits (2026-11-28): the label, the leaves and the leaf on show; null outside one.
    private string? _visitLabel;
    private IReadOnlyList<InfoTab>? _visitTabs;
    private int _visitActive;

    // The tabs as the strip shows them (2026-11-28, InfoTab.SubTabs): the roots; per leaf its root and sub-tab (-1 for a root of its own); the
    // sub-tab each group shows, kept while the strip is elsewhere; the first strip's rows and the second strip's room, kept on every tab.
    private IReadOnlyList<InfoTab> _roots = [];
    private int[] _leafRoot = [];
    private int[] _leafSub = [];
    private int[] _kept = [];
    private int _firstStripRows = 1;

    // A stop's or a button's ShowTab (2026-11-28): the leaf to show next, and the line to scroll to once its content is built.
    private int _jumpTab = -1;
    private string? _scrollTo;

    /// <summary>
    /// A message on the status line under the strip (2026-11-28, Item #5 of the /usage cleanup: a Space whose answer is a notice, an MCP server's
    /// connect): in the transcript's glyph and color, one row cut with <c>…</c>, cleared by the next key or replaced by the next message. During
    /// a visit it is drawn at once, so one written while a stop's handler awaits shows during the wait; outside one it is only kept. On the
    /// pane's upper rule since 2026-12-30 when it fits there (<see cref="ScreenPane.FitsRule"/>), so the row under the strip keeps its blank or caption.
    /// </summary>
    public void Status(MenuPane.NoticeKind kind, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _status = (kind, text);
        if (_visitTabs is { } tabs && _visitLabel is { } label)
        {
            Show(label, tabs, _visitActive);
        }
    }

    /// <summary>The cursor's stop when the pane closed (-1 for none), for a host that reopens it on the same row.</summary>
    public int LastStop { get; private set; } = -1;

    /// <summary>
    /// The view's first line when the pane closed (2027-01-01), for a host that reopens it scrolled as it was (<c>initialFirst</c>): from the top, a seeded stop
    /// far down only comes in at the view's bottom.
    /// </summary>
    public int LastFirst { get; private set; }

    // The row cursor (2026-11-27): the shown tab's stop lines, and the stop it is on (-1: the tab's own start).
    private List<int> _stopLines = [];
    private int _stop = -1;

    // Whether the stop was just seeded (2026-11-27, the last-3 review's #26): by the pane's open (its initialStop, or the tab's own) or a tab
    // change, until the first settle. A seeded stop off the view brings the view to it; later settles keep the nearest-visible rule.
    private bool _stopSeeded;

    /// <summary>The tab shown when the pane last closed (later on 2026-10-15): a host that opens it again after a button keeps the user's tab.</summary>
    public int LastTab { get; private set; }

    // The pane's buttons this visit (2026-10-14): after the tabs and a toggle on the strip, before a tab's buttons (2026-12-06).
    private IReadOnlyList<InfoAction> _actions = [];

    // The find off for this visit (2026-11-04, self-update, the user's call on the update panes): typed characters, Shift+letter, Ctrl+V and a right-click's paste do nothing, so nothing invites typing beside an Install button.
    private bool _noFind;

    // A Backspace just emptied the find (2026-11-29, the review of 48472034's #32): until another key, Backspace is no Del, so a held one that
    // erases a find never goes on to a stop's delete question or the delete-all button.
    private bool _findErased;

    /// <summary>Told the pane's label as it opens (later on 2026-10-14, as <see cref="MenuPane.Opening"/>).</summary>
    public Action<string>? Opening { get; set; }

    /// <summary>
    /// Shows the pane under <paramref name="label"/> on <paramref name="tabs"/>[<paramref name="initial"/>]
    /// and reads keys until ESC, the token, or the end of input; on every path the pane is closed, or the one it opened over
    /// handed back as it was (2026-10-14, <see cref="ScreenPane.RestoreOverlay"/>); one of <paramref name="actions"/>, the pane's buttons,
    /// closes it too, named by <see cref="Pressed"/>.
    /// </summary>
    /// <param name="initialStop">The initial tab's cursor stop (2026-11-27, a host reopening on the row it left); -1 for the tab's own start.</param>
    /// <param name="initialFirst">The line the view starts on (2027-01-01, <see cref="LastFirst"/>), clamped to the content; a cursor stop off it still brings the view along.</param>
    /// <param name="keepSubTabs">
    /// A host's reopen of the same pane (2026-11-29, the review of 48472034's #57: /usage after a jump): each group keeps the sub-tab it
    /// last showed, when the groups' sub-tab counts are the last show's; else, and on every fresh show, each starts on its first.
    /// </param>
    /// <remarks>A <c>scrollTo</c> parameter (2026-11-29, <c>/usage models</c> opening Context at its Models rule) went with the word on
    /// 2026-11-30; a <see cref="InfoStopResult.ShowTab"/>'s scroll still goes through <see cref="_scrollTo"/>.</remarks>
    /// <param name="stale">
    /// Fires when what the tabs show has changed under the pane (2026-12-04, <c>/usage</c> under a reply: the reply ended, as
    /// <see cref="MenuPane.PickAsync"/>'s <c>stale</c>): the shown tab is built again where it stood and the status line says
    /// <paramref name="staleNotice"/>; the pane goes on reading. Default for none.
    /// </param>
    public async Task ShowAsync(string label, IReadOnlyList<InfoTab> tabs, int initial, CancellationToken cancellationToken, IReadOnlyList<InfoAction>? actions = null, bool noFind = false, int initialStop = -1, bool keepSubTabs = false,
        CancellationToken stale = default, string? staleNotice = null, int initialFirst = 0)
    {
        Opening?.Invoke(label);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(tabs);
        Pressed = null;
        CutShort = false;
        ChosenLine = null;
        ChosenStop = null;
        _stop = initialStop;
        _stopSeeded = true;
        _stopLines = [];
        _actions = actions ?? [];
        _noFind = noFind;
        if (tabs.Count == 0)
        {
            throw new ArgumentException("At least one tab.", nameof(tabs));
        }

        if (!_pane.Enabled)
        {
            return;
        }

        // The leaves from here on (2026-11-28, InfoTab.SubTabs): a group's sub-tabs in its place, so every index below is a leaf's; a pane
        // without groups has leaf = tab.
        tabs = Flatten(tabs, keepSubTabs);
        int active = Math.Clamp(initial, 0, tabs.Count - 1);
        Keep(active);
        LastTab = active;
        // A status kept since the last visit shows at this one's open (2026-11-28: a failed bench delete's error, written with the pane closed
        // for its question); every visit clears its own at its end, so nothing older carries over.
        _jumpTab = -1;
        _scrollTo = null;
        _visitLabel = label;
        _visitTabs = tabs;
        _visitActive = active;
        _first = Math.Max(0, initialFirst);
        _tallestWidth = -1;
        _content = null;
        _contentTab = -1;
        _contentWidth = -1;
        _toggled.Clear();
        _find = "";
        _findErased = false;
        _hits = [];
        _hit = 0;
        _hitsTab = -1;
        _findMoved = false;
        _seek = false;
        _clicks.Reset();
        // The pane under this one, if any (2026-10-14: a command's details over its approval, a menu's): handed back as it was
        // when this closes, its height and all, instead of the input line for a frame.
        var under = _pane.CurrentOverlay;
        _mouse?.Invoke(true);
        var live = stale.CanBeCanceled && !stale.IsCancellationRequested ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stale) : null;
        try
        {
            Show(label, tabs, active);
            while (true)
            {
                if (_pane.DismissedByChord)
                {
                    return;   // pressed in a pane opened over this one (2026-12-19): this one closes too, and the chord runs
                }

                // A command chord (2026-10-01, the user's ask: as everywhere else) is done in place, or the pane backs out as
                // on ESC and the screen runs it (KeySource.ReadPaneInputAsync).
                var input = await _keys.ReadPaneInputAsync(_pane, live?.Token ?? cancellationToken).ConfigureAwait(false);
                if (input is null && live is not null && stale.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    // What the tabs show changed under the pane (2026-12-04): built again where it stood, said once, and read on as before.
                    live.Dispose();
                    live = null;
                    _content = null;
                    _tallestWidth = -1;
                    if (staleNotice is not null)
                    {
                        _status = (MenuPane.NoticeKind.Notice, staleNotice);
                    }

                    Show(label, tabs, active);
                    continue;
                }

                if (input is null)
                {
                    CutShort = true;
                    return;
                }

                if (input is InputEvent.Resize)
                {
                    Show(label, tabs, active);   // laid out at the window's new size with no key (2026-11-02, review P7-3)
                    continue;
                }

                // Any key or click clears the status line (2026-11-28, Item #5); one that changes nothing else still redraws without it.
                bool hadStatus = _status is not null;
                if (input is InputEvent.Key or InputEvent.Click)
                {
                    _status = null;
                }

                // Any key but Backspace ends an erased find's hold on Backspace (#32); a tab key is one, so a tab switch does too.
                if (input is InputEvent.Key { Info.Key: not ConsoleKey.Backspace })
                {
                    _findErased = false;
                }

                int next = active;
                int first = _first;
                bool redraw = hadStatus;
                bool flip = false;
                InfoButton? press = null;
                var leaf = tabs[active];
                var buttons = leaf.ShownButtons();
                bool typing = !_noFind || FilterOf(tabs, active) is not null;   // Item #11 (2026-12-09): a pane you can type into presses with Alt
                if (input is InputEvent.Click click)
                {
                    // A left click on the × at the corner is ESC (2026-09-18), one on a tab's title
                    // that tab, a second off the pane within the interval the close too, one on the more row's ▲ or ▼ a page
                    // (2026-10-14); a right click pastes the clipboard's text into the find (2026-10-14, Ctrl+V's paste too); the
                    // label, a gap, the content and a drag are nothing.
                    if (click.Button == MouseButton.Left && _pane.TryHitClose(click.X, click.Y))
                    {
                        return;
                    }

                    if (click.Button == MouseButton.Left && _pane.TryHitOutside(click.X, click.Y))
                    {
                        // Per part (later on 2026-09-21): two on the same toolbar glyph or hint-row
                        // part, and the dismiss keeps it for the screen's close-or-switch.
                        if (_clicks.Second(_pane.OutsideKey(click.X, click.Y), click.At))
                        {
                            _pane.Dismiss(click.X, click.Y);
                            return;
                        }

                        continue;
                    }

                    // A click on the in-content buttons' line (2026-12-09, Item #10) presses the button under it, as the strip's would.
                    if (click.Button == MouseButton.Left && leaf.ButtonLine?.Invoke() is int buttonLine
                        && _pane.TryHitOverlay(click.X, click.Y, out int buttonRow) && buttonRow > _stripRows && buttonRow <= _stripRows + _shown
                        && _first + buttonRow - _stripRows - 1 == buttonLine)
                    {
                        _clicks.Reset();
                        var inContent = buttons.Where(b => b.InContent).ToList();
                        if (ButtonRowAt([.. inContent.Select(b => b.Title)], click.X - leaf.ButtonGutter) is int inContentHit)
                        {
                            press = inContent[inContentHit];
                        }
                    }
                    else if (click.Button == MouseButton.Left && StopsShown(tabs, active)
                        && _pane.TryHitOverlay(click.X, click.Y, out int stopRow) && stopRow > _stripRows && stopRow <= _stripRows + _shown
                        && _stopLines.IndexOf(_first + stopRow - _stripRows - 1) is int clickedStop and >= 0)
                    {
                        if (_pane.DropsStaleClick(click, stopRow, _clicks))
                        {
                            continue;
                        }

                        _stop = clickedStop;
                        if (_clicks.Second(ContentClickBase + _stopLines[clickedStop], click.At) && await PressStopAsync(tabs, active, InfoStopKey.Enter).ConfigureAwait(false))
                        {
                            return;
                        }

                        redraw = true;
                    }
                    else
                    {
                        // A double-click on a content line (later on 2026-10-15) goes to the tab's handlers, when it has one: a chosen line closes
                        // the pane (a /ad card's row, the AD gaps plan), otherwise the pane stays.
                        if (click.Button == MouseButton.Left && LinesAct(tabs, active)
                            && _pane.TryHitOverlay(click.X, click.Y, out int row) && row > _stripRows && row <= _stripRows + _shown && _content is { } shownLines)
                        {
                            int line = _first + row - _stripRows - 1;
                            if (_pane.DropsStaleClick(click, row, _clicks))
                            {
                                continue;
                            }

                            // A blank line is no target (2026-11-07, the code review): no slab, and a double-click on it does nothing.
                            if (line < shownLines.Count && string.IsNullOrWhiteSpace(TextFind.LineText(shownLines[line])))
                            {
                                _clicks.Reset();
                                continue;
                            }

                            if (line < shownLines.Count && _clicks.Second(ContentClickBase + line, click.At))
                            {
                                string text = TextFind.LineText(shownLines[line]);
                                if (leaf.LineChosen?.Invoke(line, text) == true)
                                {
                                    ChosenLine = text;
                                    return;
                                }

                                leaf.LineDoubleClicked?.Invoke(text);
                            }

                            continue;
                        }

                        _clicks.Reset();
                        var shown = Shown(_roots);
                        var toggle = leaf.Toggle;
                        if (click.Button == MouseButton.Right && FilterOf(tabs, active) is { } clickFilter)
                        {
                            // Onto a tab's filter (2026-12-04), as the find takes it.
                            if (_clipboard?.Invoke() is { } text && MenuFilter.Pasted(clickFilter.Get(), text) is { } onto)
                            {
                                SetFilter(clickFilter, onto);
                                redraw = true;
                            }
                        }
                        else if (click.Button == MouseButton.Right && !_noFind && _clipboard?.Invoke() is { } clip && MenuFilter.Pasted(_find, clip) is { } clipped)
                        {
                            _find = clipped;
                            _findMoved = true;
                            redraw = true;
                        }
                        else if (click.Button == MouseButton.Left && _pane.TryHitOverlay(click.X, click.Y, out int moreAt) && _moreShown && moreAt == _stripRows + 1 + _shown
                            && MenuPane.MoreStep(click.X, MenuPane.NoPointer, _first, _shown, _count) is int dir)
                        {
                            // The more row (2026-10-14, the user's ask): its ▲ a page up, its ▼ (or the count after it) a page down, as the keys.
                            first = Math.Clamp(_first + dir * Math.Max(1, _shown), 0, Math.Max(0, _count - _shown));
                        }
                        else if (click.Button == MouseButton.Left && _pane.TryHitOverlay(click.X, click.Y, out int at) && at < _firstStripRows
                            && TabAt(label, StripTitles(shown, toggle, StripButtons(buttons)), _width, click.X, at) is int hit)
                        {
                            // The tabs come first (2026-12-06, the user's ask; the pane's buttons led from 2026-10-14 until then); the toggle's title is
                            // the one past the tabs' (2026-10-12), then the pane's buttons, then the tab's (2026-11-28; more than one since 2026-12-02). A
                            // title is a root's: its leaf, or the sub-tab a group shows (2026-11-28).
                            int past = hit - shown.Length;
                            int afterToggle = past - (toggle is null ? 0 : 1);
                            if (past < 0)
                            {
                                // A click on a group's title opens its first tab (2026-12-13, the user's ask: "simply jump back to the first
                                // tab in the group"); on the group on show it stays where it is. The keys still keep the group's tab (StepLeaf).
                                next = hit == _leafRoot[active] ? active : LeafOf(hit, 0);
                            }
                            else if (past == 0 && toggle is not null)
                            {
                                flip = true;
                            }
                            else if (afterToggle < _actions.Count)
                            {
                                Pressed = _actions[afterToggle];
                                return;
                            }
                            else if (afterToggle - _actions.Count is int pressedAt && pressedAt < StripButtons(buttons).Count)
                            {
                                press = StripButtons(buttons)[pressedAt];
                            }
                        }
                        else if (click.Button == MouseButton.Left && _pane.TryHitOverlay(click.X, click.Y, out int subAt) && subAt >= _firstStripRows && subAt < _stripRows
                            && _roots[_leafRoot[active]].SubTabs is { } subs
                            && SubTabAt(StripLabel(label, StripTitles(shown, toggle, StripButtons(buttons)), _width), Titles(subs), _width, click.X, subAt - _firstStripRows) is int subHit)
                        {
                            // The second strip (2026-11-28, the review: its rows read with its own layout and the label the first strip cut).
                            next = LeafOf(_leafRoot[active], subHit);
                        }
                    }
                }
                else if (input is InputEvent.Drag or InputEvent.Release)
                {
                    // A jiggle between the two presses of a double-click keeps the pair, as does the release between them.
                    continue;
                }
                else if (input is InputEvent.Wheel wheel)
                {
                    // A notch away from the user scrolls up, like ↑ three times; clamped like the keys.
                    _clicks.Reset();
                    first = Math.Clamp(_first - wheel.Notches * WheelLines, 0, Math.Max(0, _count - _shown));
                }
                else if (input is InputEvent.Paste onFilter && FilterOf(tabs, active) is { } pasteFilter)
                {
                    // Onto a tab's filter (2026-12-04), its first line, the filter's cap.
                    _clicks.Reset();
                    if (MenuFilter.Pasted(pasteFilter.Get(), onFilter.Text) is not { } onto)
                    {
                        continue;
                    }

                    SetFilter(pasteFilter, onto);
                    redraw = true;
                }
                else if (input is InputEvent.Paste paste)
                {
                    // Into the find (2026-10-14, the user's call: dropped until then): its first line, the typed find's cap.
                    _clicks.Reset();
                    if (_noFind || MenuFilter.Pasted(_find, paste.Text) is not { } pasted)
                    {
                        continue;
                    }

                    _find = pasted;
                    _findMoved = true;
                    redraw = true;
                }
                else if (input is not InputEvent.Key { Info: var k })
                {
                    _clicks.Reset();
                    continue;
                }
                else if (Keys.IsCancel(k) && FilterOf(tabs, active) is { } escFilter && escFilter.Get().Length > 0)
                {
                    // The first ESC clears a tab's filter (2026-12-04), the menus' way; the next one closes.
                    _clicks.Reset();
                    SetFilter(escFilter, "");
                    redraw = true;
                }
                else if (Keys.IsCancel(k) && _find.Length > 0)
                {
                    // The first ESC clears a find (2026-10-07), the view staying where the find took it; the next one closes.
                    _clicks.Reset();
                    _find = "";
                    redraw = true;
                }
                else if (Keys.IsCancel(k) || Keys.IsInterrupt(k))
                {
                    // ESC, and Ctrl+C the same (2026-09-17): the pane backs out.
                    return;
                }
                else if (TabStep(k) is int step)
                {
                    _clicks.Reset();
                    next = StepFrom(active, step, whole: k.Key == ConsoleKey.Tab);
                }
                else if (FilterOf(tabs, active) is { } typedFilter && FilterEdit(typedFilter.Get(), k) is { } edited)
                {
                    // A tab's filter (2026-12-04): Backspace trims a typed one (never a stop's delete), a character goes on it (a space never first,
                    // so a bare Space still reaches the stop), the keys already waiting with it; a Backspace that empties it holds Backspace off the
                    // stops until another key, as an erased find does.
                    _clicks.Reset();
                    while (k.Key != ConsoleKey.Backspace
                        && _keys.TakeQueued(e => e is InputEvent.Key { Info: var q } && q.Key != ConsoleKey.Backspace && FilterEdit(edited, q) is not null) is InputEvent.Key { Info: var more })
                    {
                        edited = FilterEdit(edited, more)!;
                    }

                    _findErased = k.Key == ConsoleKey.Backspace && edited.Length == 0;
                    SetFilter(typedFilter, edited);
                    redraw = true;
                }
                else if (ButtonChar(k, typing) is char key && _actions.FirstOrDefault(a => char.ToLowerInvariant(a.Key) == char.ToLowerInvariant(key)) is { } action)
                {
                    // A button's key (2026-10-14): the pane closes and says which. Alt+letter on a pane that finds, whatever is typed (2026-12-09,
                    // Item #11, the user's call: the bare letter while no find was typed and Shift+letter for a find from 2026-10-15 until then);
                    // the bare letter where the find is off.
                    Pressed = action;
                    return;
                }
                else if (leaf.Toggle is { } keyed && ButtonChar(k, typing) is char pressed
                    && char.ToLowerInvariant(pressed) == char.ToLowerInvariant(keyed.Key))
                {
                    // The toggle's key wins while no find is typed (2026-10-12), as a menu button's does; once one is, it goes on the find.
                    _clicks.Reset();
                    flip = true;
                }
                else if (buttons.FirstOrDefault(b => b.Key.Char is not null ? (typing || _find.Length == 0) && b.Key.Matches(k, alt: typing) : _find.Length == 0 && b.Key.Matches(k)) is { } keyedButton
                    && !(_findErased && k.Key == ConsoleKey.Backspace))
                {
                    // A tab button's key (2026-11-28) while no find is typed, beside the toggle's and before the stops' (so Shift+Del reaches the
                    // button and a plain Del the stop).
                    _clicks.Reset();
                    press = keyedButton;
                }
                else if (_find.Length == 0 && StopInView(tabs, active) && (k.Key == ConsoleKey.Delete || (k.Key == ConsoleKey.Backspace && !_findErased))
                    && (k.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift)) == 0)
                {
                    // Del on the cursor's stop (2026-11-28, the Bench tab's delete), Backspace too while no find is typed (a Mac's delete key
                    // sends it); with a find typed Backspace trims it below.
                    _clicks.Reset();
                    if (await PressStopAsync(tabs, active, InfoStopKey.Delete).ConfigureAwait(false))
                    {
                        return;
                    }

                    redraw = true;
                }
                else if (_find.Length == 0 && StopInView(tabs, active) && (k.KeyChar == ' ' || k.Key == ConsoleKey.Enter)
                    && (k.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift)) == 0)
                {
                    // The row cursor's keys (2026-11-27) while no find is typed and its stop is in view; else Enter steps a find and Space starts one.
                    // Space by its character, as the menus read it: a scripted key carries the one without ConsoleKey.Spacebar.
                    _clicks.Reset();
                    if (await PressStopAsync(tabs, active, k.KeyChar == ' ' ? InfoStopKey.Space : InfoStopKey.Enter).ConfigureAwait(false))
                    {
                        return;
                    }

                    redraw = true;
                }
                else if (FindStep(k) is int along)
                {
                    // Enter or F3 the next match, with Shift the one before, wrapping; nothing until something is found.
                    _clicks.Reset();
                    if (_hits.Count > 0)
                    {
                        _hit = (_hit + along + _hits.Count) % _hits.Count;
                        _seek = true;
                        redraw = true;
                    }
                }
                else if (k.Key == ConsoleKey.Backspace)
                {
                    _clicks.Reset();
                    if (_find.Length > 0)
                    {
                        _find = _find[..^1];
                        _findErased = _find.Length == 0;
                        _findMoved = true;
                        redraw = true;
                    }
                }
                else if (!_noFind && FilterOf(tabs, active) is null && FindChar(k) is char typed)
                {
                    // Typed: the find grows (2026-10-07; every other key was swallowed before), the keys already waiting with it.
                    _clicks.Reset();
                    var find = new System.Text.StringBuilder(_find).Append(typed);
                    while (_keys.TakeQueued(e => e is InputEvent.Key { Info: var q } && FindChar(q) is not null) is InputEvent.Key { Info: var more })
                    {
                        find.Append(more.KeyChar);
                    }

                    string grown = find.ToString();
                    _find = grown.Length > FindMaxLength ? TextCut.Safe(grown, FindMaxLength) : grown;
                    _findMoved = true;
                    redraw = true;
                }
                else if (k.Modifiers == 0 && k.Key is ConsoleKey.DownArrow or ConsoleKey.UpArrow && StopInView(tabs, active)
                    && _stop + (k.Key == ConsoleKey.DownArrow ? 1 : -1) is int target && target >= 0 && target < _stopLines.Count)
                {
                    // The cursor to the next or previous stop (2026-11-27), the view following it; past the last or the first the line scroll takes over.
                    _clicks.Reset();
                    _stop = target;
                    int line = _stopLines[target];
                    first = line < _first ? line : line >= _first + _shown ? line - _shown + 1 : _first;
                    redraw = true;
                }
                else
                {
                    _clicks.Reset();
                    first = k.Key switch
                    {
                        ConsoleKey.End => int.MaxValue,
                        ConsoleKey.Home => 0,
                        _ => _first + (ScrollStep(k) ?? 0),
                    };
                    first = Math.Clamp(first, 0, Math.Max(0, _count - _shown));

                    // A held arrow's queued presses (2026-10-03, the user's ask): folded into this one move and drawn once, so
                    // the pane stops where the key was let go instead of working off a backlog of redraws. Only bare keys are
                    // taken: a chord stays for the pane read, which knows the command chords. Not on a tab with stops (2026-11-27): an
                    // arrow there may bring a row back under the cursor, so each press is its own.
                    if (ScrollStep(k) is not null && !StopsShown(tabs, active))
                    {
                        while (_keys.TakeQueued(e => e is InputEvent.Key { Info: var q } && q.Modifiers == 0 && ScrollStep(q) is not null) is InputEvent.Key { Info: var more })
                        {
                            first = Math.Clamp(first + ScrollStep(more)!.Value, 0, Math.Max(0, _count - _shown));
                        }
                    }
                }

                if (press is not null && Apply(press.Press(_stopLines.Count > 0 ? _stop : -1), active, -1, InfoStopKey.Button))
                {
                    // A tab button (2026-11-28): a close names it in ChosenStop (stop -1); a stay or a cursor move rebuilds below.
                    return;
                }

                if (press is not null)
                {
                    redraw = true;
                }

                if (_jumpTab >= 0)
                {
                    // A stop's or a button's ShowTab (2026-11-28): that leaf next, scrolled where it said once its content is built.
                    next = Math.Clamp(_jumpTab, 0, tabs.Count - 1);
                    _jumpTab = -1;
                    redraw = true;
                }

                if (flip)
                {
                    // The toggle swaps the tab's content (2026-10-12): from the top, as a tab switch.
                    if (!_toggled.Remove(active))
                    {
                        _toggled.Add(active);
                    }

                    _first = 0;
                    _findMoved = _find.Length > 0;
                }
                else if (next != active)
                {
                    active = next;
                    Keep(active);
                    LastTab = active;
                    _stop = -1;   // the new tab's own start (2026-11-27)
                    _stopSeeded = true;
                    _first = 0;
                    _findMoved = _find.Length > 0;
                }
                else if (first != _first)
                {
                    _first = first;
                }
                else if (!redraw)
                {
                    continue;
                }

                Show(label, tabs, active);
            }
        }
        catch (InvalidOperationException)
        {
            // No keyboard: the read ran dry, the pane closes.
        }
        finally
        {
            live?.Dispose();
            LastStop = _stopLines.Count > 0 ? _stop : -1;
            LastFirst = _first;
            _visitTabs = null;
            _visitLabel = null;
            _status = null;
            _pane.RestoreOverlay(under);
            _mouse?.Invoke(false);
        }
    }

    /// <summary>Whether the last visit ended with its read canceled (2026-12-18), not by the user (Esc, the ×, a click off it, a chord, a button).</summary>
    public bool CutShort { get; private set; }

    /// <summary>The open visit's label, for the Web UI's "close Help there" (2026-12-18, read off a request's thread); null with none open.</summary>
    public string? OpenTitle => Volatile.Read(ref _visitLabel);

    /// <summary>Whether the shown tab has a row cursor now: stops, a key handler, and not toggled to other content.</summary>
    private bool StopsShown(IReadOnlyList<InfoTab> tabs, int active) =>
        _stopLines.Count > 0 && tabs[active].StopKey is not null && !_toggled.Contains(active);

    /// <summary>Whether the cursor's stop is in the view: its keys answer only then.</summary>
    private bool StopInView(IReadOnlyList<InfoTab> tabs, int active) =>
        StopsShown(tabs, active) && _stop >= 0 && _stop < _stopLines.Count && _stopLines[_stop] >= _first && _stopLines[_stop] < _first + _shown;

    /// <summary>The shown tab's filter (2026-12-04, <see cref="InfoTab.Filter"/>), null for a tab that finds, or one toggled to other content.</summary>
    private InfoFilter? FilterOf(IReadOnlyList<InfoTab> tabs, int active) => _toggled.Contains(active) ? null : tabs[active].Filter;

    /// <summary>
    /// A key's edit of a tab's filter (2026-12-04): <see cref="MenuFilter.Edit"/> with Space a character, for a printable key typed bare, with
    /// Shift or as AltGr (<see cref="FindChar"/>), or Backspace; null for any other key, and for a Backspace on an empty filter.
    /// </summary>
    private static string? FilterEdit(string filter, ConsoleKeyInfo key) =>
        key.Key == ConsoleKey.Backspace ? (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt)) == 0 ? MenuFilter.Edit(filter, key, spaceToggles: false) : null
            : FindChar(key) is not null ? MenuFilter.Edit(filter, key, spaceToggles: false)
            : null;

    /// <summary>A tab's filter set (2026-12-04): the content built again at the first stop, the view at the top.</summary>
    private void SetFilter(InfoFilter filter, string text)
    {
        filter.Set(text);
        _content = null;
        _stop = 0;
        _stopSeeded = true;
        _first = 0;
    }

    /// <summary>
    /// Space or Enter on the cursor's stop: the tab's handler. True when it closed the pane (<see cref="ChosenStop"/> set); a stay rebuilds the
    /// content at the next draw, every tab measured again, the cursor kept.
    /// </summary>
    private async Task<bool> PressStopAsync(IReadOnlyList<InfoTab> tabs, int active, InfoStopKey key)
    {
        if (tabs[active].StopKey is not { } onStop || _stop < 0)
        {
            return false;
        }

        int stop = _stop;
        return Apply(await onStop(stop, key).ConfigureAwait(false), active, stop, key);
    }

    /// <summary>
    /// What a stop's key or a tab button did (2026-11-28, <see cref="InfoStopResult"/>): a close names the tab, stop and key in
    /// <see cref="ChosenStop"/> and answers true; a cursor move seeds the stop (the view follows it), a tab switch is left for the loop; every
    /// stay rebuilds the content at the next draw, every tab measured again.
    /// </summary>
    private bool Apply(InfoStopResult result, int active, int stop, InfoStopKey key)
    {
        switch (result.Kind)
        {
            case InfoStopKind.Close:
                ChosenStop = (active, stop, key);
                return true;
            case InfoStopKind.StayAt:
                _stop = result.Stop;
                _stopSeeded = true;
                break;
            case InfoStopKind.ShowTab:
                _jumpTab = result.Tab;
                _scrollTo = result.ScrollTo;
                break;
            case InfoStopKind.Ignored:
                return false;
        }

        _content = null;
        _tallestWidth = -1;
        return false;
    }

    /// <summary>The leaves of <paramref name="roots"/> (2026-11-28): each group's sub-tabs in its place; the maps from leaf to root and sub-tab kept for the visit.</summary>
    private List<InfoTab> Flatten(IReadOnlyList<InfoTab> roots, bool keepSubTabs = false)
    {
        bool sameShape = keepSubTabs && _roots.Count == roots.Count && _kept.Length == roots.Count
            && Enumerable.Range(0, roots.Count).All(r => (_roots[r].SubTabs?.Count ?? 0) == (roots[r].SubTabs?.Count ?? 0));
        var kept = _kept;
        var leaves = new List<InfoTab>(roots.Count);
        var root = new List<int>(roots.Count);
        var sub = new List<int>(roots.Count);
        for (int r = 0; r < roots.Count; r++)
        {
            if (roots[r].SubTabs is { Count: > 0 } subs)
            {
                for (int s = 0; s < subs.Count; s++)
                {
                    leaves.Add(subs[s]);
                    root.Add(r);
                    sub.Add(s);
                }
            }
            else
            {
                leaves.Add(roots[r]);
                root.Add(r);
                sub.Add(-1);
            }
        }

        _roots = roots;
        _leafRoot = [.. root];
        _leafSub = [.. sub];
        _kept = sameShape ? kept : new int[roots.Count];
        return leaves;
    }

    /// <summary>The leaf of root <paramref name="root"/> and its sub-tab <paramref name="sub"/> (ignored for a root of its own), clamped.</summary>
    private int LeafOf(int root, int sub)
    {
        int firstLeaf = Array.IndexOf(_leafRoot, root);
        if (firstLeaf < 0)
        {
            return 0;
        }

        return _leafSub[firstLeaf] < 0 ? firstLeaf : firstLeaf + Math.Clamp(sub, 0, (_roots[root].SubTabs?.Count ?? 1) - 1);
    }

    /// <summary>Keeps <paramref name="leaf"/>'s sub-tab as its group's on show (2026-11-28), for a return to the group.</summary>
    private void Keep(int leaf)
    {
        if (leaf >= 0 && leaf < _leafSub.Length && _leafSub[leaf] >= 0)
        {
            _kept[_leafRoot[leaf]] = _leafSub[leaf];
        }
    }

    /// <summary>
    /// Where a tab key goes from <paramref name="leaf"/> (2026-11-28): with groups, <see cref="MenuPane.StepLeaf(IReadOnlyList{int}, IReadOnlyList{int}, int, int, bool)"/>
    /// over the roots (←/→ through every sub-tab, Tab a whole tab, the group's sub-tab kept); without, the next leaf, wrapping, as before.
    /// </summary>
    private int StepFrom(int leaf, int step, bool whole)
    {
        if (_leafSub.All(s => s < 0))
        {
            return (leaf + step + _leafRoot.Length) % _leafRoot.Length;
        }

        var counts = _roots.Select(r => r.SubTabs?.Count ?? 0).ToArray();
        var (tab, sub) = MenuPane.StepLeaf(counts, _kept, _leafRoot[leaf], step, whole);
        return LeafOf(tab, sub ?? _kept[tab]);
    }

    /// <summary>The tab's buttons the strip draws: all but the <see cref="InfoButton.InContent"/> ones (2026-12-09, Item #10).</summary>
    private static List<InfoButton> StripButtons(IReadOnlyList<InfoButton> buttons) => [.. buttons.Where(b => !b.InContent)];

    /// <summary>The strip's titles in order (2026-12-06, the user's ask): the tabs, a tab's toggle, the pane's actions, the tab's buttons.</summary>
    private string[] StripTitles(string[] shown, InfoToggle? toggle, IReadOnlyList<InfoButton> buttons) =>
        [.. shown, .. toggle is null ? Array.Empty<string>() : [toggle.Title], .. _actions.Select(a => a.Title), .. buttons.Select(b => b.Title)];

    /// <summary>
    /// The cursor's row as drawn (2026-11-27): <see cref="StopPointer"/> in the margin, over the row's indent, and the row on the cursor's
    /// background as a menu's cursor row is, each segment keeping its color. Since 2026-11-28 (Item #4 of the /usage cleanup: the band
    /// stopped short of the note) the band runs on in spaces to <paramref name="width"/>, the pane's, as a menu's
    /// cursor row does (one cell short of it until 2026-12-20); a row already that wide gets no pad.
    /// </summary>
    internal static List<Segment> Pointed(IReadOnlyList<Segment> line, int width = 0)
    {
        var result = PointedRow(line);
        int room = width - FittedMarkup.RowCells(result);
        if (room > 0)
        {
            result.Add(new Segment(new string(' ', room), new Style(background: Theme.MenuHighlight.Background)));
        }

        return result;
    }

    private static List<Segment> PointedRow(IReadOnlyList<Segment> line)
    {
        var background = Theme.MenuHighlight.Background;
        var result = new List<Segment>(line.Count + 1) { new(StopPointer, Theme.MenuHighlight) };
        int skip = TextCells.Width(StopPointer);
        foreach (var segment in line)
        {
            if (segment.IsLineBreak || segment.IsControlCode)
            {
                result.Add(segment);
                continue;
            }

            string text = segment.Text;
            while (skip > 0 && text.Length > 0 && text[0] == ' ')
            {
                text = text[1..];
                skip--;
            }

            if (text.Length > 0)
            {
                skip = 0;
                result.Add(new Segment(text, new Style(segment.Style.Foreground, background, segment.Style.Decoration)));
            }
        }

        return result;
    }

    /// <summary>A letter typed with Shift: always the find's, never a button's (2026-10-15, the menus' rule, MenuPane's shiftedLetter).</summary>
    internal static bool ShiftedLetter(ConsoleKeyInfo key) => (key.Modifiers & ConsoleModifiers.Shift) != 0 && char.IsLetter(key.KeyChar);

    /// <summary>The lines ↑, ↓, PgUp and PgDn move the view; null for every other key.</summary>
    private int? ScrollStep(ConsoleKeyInfo key) => key.Key switch
    {
        ConsoleKey.DownArrow => 1,
        ConsoleKey.UpArrow => -1,
        ConsoleKey.PageDown => Math.Max(1, _shown),
        ConsoleKey.PageUp => -Math.Max(1, _shown),
        _ => null,
    };

    /// <summary>
    /// The key the finds' hints name for a step back (<see cref="FindHint"/>, <see cref="TranscriptFind.Hint"/>): Shift+Enter,
    /// but a Mac terminal sends Shift+Enter as a plain CR, so there it is Shift+F3, which <see cref="FindStep"/> reads too
    /// (2026-10-07, the user's pick after the docs pass; no new key). Pure, so both spellings are pinned on any OS.
    /// </summary>
    internal static string FindBackKey(bool mac) => mac ? "Shift+F3" : "Shift+Enter";

    /// <summary><see cref="FindBackKey"/> for this machine.</summary>
    internal static string FindBack => FindBackKey(OperatingSystem.IsMacOS());

    /// <summary>The find's step: +1 for Enter or F3, −1 with Shift; null for every other key (Ctrl+Enter, a line break elsewhere, among them).</summary>
    internal static int? FindStep(ConsoleKeyInfo key) =>
        (key.Key is ConsoleKey.Enter or ConsoleKey.F3) && (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt)) == 0
            ? (key.Modifiers & ConsoleModifiers.Shift) != 0 ? -1 : 1
            : null;

    /// <summary>
    /// The character a key adds to the find: a printable one, typed bare or with Shift (Ctrl+Alt too, which is AltGr on some
    /// keyboards); null for a chord and for the keys with jobs of their own (Tab, Enter, Backspace).
    /// </summary>
    internal static char? FindChar(ConsoleKeyInfo key) => MenuFilter.TypedChar(key);

    /// <summary>
    /// The character a key presses a button with (2026-12-09, Item #11): on a pane that finds or filters (<paramref name="typing"/>) its letter typed
    /// with Alt alone (<see cref="MenuFilter.AltChar"/>), else the character typed bare (Shift+letter never: it was the find's since 2026-10-15).
    /// </summary>
    private char? ButtonChar(ConsoleKeyInfo key, bool typing) =>
        typing ? MenuFilter.AltChar(key) : _find.Length == 0 && !ShiftedLetter(key) ? FindChar(key) : null;

    private static string[] Titles(IReadOnlyList<InfoTab> tabs)
    {
        var titles = new string[tabs.Count];
        for (int i = 0; i < tabs.Count; i++)
        {
            titles[i] = tabs[i].Title;
        }

        return titles;
    }

    /// <summary>The titles the strip draws: none for a pane of one tab, whose label says it all (2026-10-04).</summary>
    private static string[] Shown(IReadOnlyList<InfoTab> tabs) => tabs.Count == 1 ? [] : Titles(tabs);

    /// <summary>
    /// The cursor after a draw's viewport (2026-11-27): a tab's own start when it has none, clamped to the stops; off the view, the stop in view
    /// nearest its line takes it (so ↑ from below lands on the last row); with none in view it waits where it was. A stop just seeded (the
    /// open's or a tab change's, 2026-11-27, the last-3 review's #26: a return to a row below the first page) brings the view to it instead,
    /// as ↑/↓ do, at <paramref name="capacity"/>.
    /// </summary>
    private void SettleStop(InfoTab tab, int capacity)
    {
        if (_stopLines.Count == 0)
        {
            return;
        }

        bool seeded = _stopSeeded;
        _stopSeeded = false;
        if (_stop < 0 || _stop >= _stopLines.Count)
        {
            _stop = Math.Clamp(_stop < 0 ? tab.InitialStop?.Invoke() ?? 0 : _stop, 0, _stopLines.Count - 1);
        }

        int line = _stopLines[_stop];
        if (line >= _first && line < _first + _shown)
        {
            return;
        }

        if (seeded)
        {
            (_first, _shown) = Viewport(_count, capacity, line < _first ? line : line - _shown + 1);
            if (line >= _first && line < _first + _shown)
            {
                return;
            }
        }

        int best = -1;
        for (int i = 0; i < _stopLines.Count; i++)
        {
            if (_stopLines[i] >= _first && _stopLines[i] < _first + _shown && (best < 0 || Math.Abs(_stopLines[i] - line) < Math.Abs(_stopLines[best] - line)))
            {
                best = i;
            }
        }

        if (best >= 0)
        {
            _stop = best;
        }
    }

    private void Show(string label, IReadOnlyList<InfoTab> tabs, int active)
    {
        _visitActive = active;
        var leaf = tabs[active];
        int root = _leafRoot.Length > active ? _leafRoot[active] : active;
        var titles = Shown(_roots.Count > 0 ? _roots : tabs);
        int width = Math.Max(1, _pane.Profile.Width);
        int height = _pane.Profile.Height > 0 ? _pane.LayoutHeight : DefaultHeight;   // less the toolbar's row (2026-09-21)
        var toggle = leaf.Toggle;
        bool toggled = toggle is not null && _toggled.Contains(active);
        var buttons = StripButtons(leaf.ShownButtons());   // the in-content ones drawn by the tab (2026-12-09)
        string[] all = StripTitles(titles, toggle, buttons);
        var strip = TabStripRows(label, all, Set(titles.Length == 0 ? -1 : root), Theme.TabActive, width, null,
            toggle: toggle is null ? null : toggled, actions: _actions, buttons: buttons.Count, litButtons: [.. buttons.Select(b => b.Lit?.Invoke() == true)]);
        _width = width;

        // The second strip (2026-11-28, InfoTab.SubTabs) under the first while a group is on show, its label the one the first strip cut;
        // its rows kept on every tab (the content padded by them elsewhere), so the pane keeps its height.
        string cut = StripLabel(label, all, width);
        var subs = _roots.Count > root ? _roots[root].SubTabs : null;
        IReadOnlyList<string> second = subs is { Count: > 0 } && titles.Length > 0 ? SubStripRows(cut, Titles(subs), _leafSub[active], width) : [];
        int reserve = _roots.Where(r => r.SubTabs is { Count: > 0 }).Select(r => SubStripLayout(cut, Titles(r.SubTabs!), width).Rows).DefaultIfEmpty(0).Max();

        // A strip with something to click is drawn one row per layout row (2026-11-07, the code review), its label cut to fit
        // (StripLabel), so the clicks' rows are the drawn ones. One with nothing to click (one tab, no buttons, no toggle) wraps its label and
        // is counted as drawn: the capacity reads this.
        bool clickable = _actions.Count > 0 || titles.Length > 0 || toggle is not null || buttons.Count > 0;
        var stripLines = strip.Select(row => clickable ? new FittedMarkup(row) : (IRenderable)new Markup(row).Overflow(Overflow.Ellipsis)).ToList();
        _firstStripRows = clickable ? stripLines.Count : ScreenPane.MeasureRows(new Rows(stripLines), _pane, width);
        stripLines.AddRange(second.Select(row => new FittedMarkup(row)));
        _stripRows = _firstStripRows + second.Count;
        int capacity = _pane.MenuContentRows(height, 0) - HeaderRows - (_firstStripRows - 1) - reserve;
        // A tab's footer band (2026-12-04, InfoTab.Footer) comes out of the content's rows: the view, the cursor and the more row use the rest.
        int band = leaf.Footer is not null && !toggled ? FooterBandRows : 0;
        int whole = capacity;
        capacity = Math.Max(1, capacity - band);
        if (_content is null || _contentTab != active || _contentWidth != width || _contentToggled != toggled)
        {
            _content = ScreenPane.RenderLines(toggled ? toggle!.Content() : leaf.Content(), _pane, width);
            _stopLines = toggled || leaf.Stops is not { } stops ? [] : [.. stops()];   // read after the content: the same build's
            _contentTab = active;
            _contentWidth = width;
            _contentToggled = toggled;
        }

        var content = _content;
        _count = content.Count;
        if (_scrollTo is { } scrollTo)
        {
            // A ShowTab's line (2026-11-28): the first whose text, its indent off, is it or starts with it and a space; none leaves the top.
            _scrollTo = null;
            int at = content.FindIndex(line => TextFind.LineText(line).TrimStart() is var text
                && (text == scrollTo || text.StartsWith(scrollTo + " ", StringComparison.Ordinal)));
            if (at >= 0)
            {
                _first = at;
                _stopSeeded = false;   // the scroll stands (2026-11-29): the cursor settles to a stop in view, never pulls the view back
            }
        }

        (_first, _shown) = Viewport(_count, capacity, _first);
        SettleStop(leaf, capacity);
        if (_find.Length == 0)
        {
            _hits = [];
        }
        else if (_findMoved || _hitsFind != _find || _hitsTab != active || _hitsWidth != width)
        {
            // A new text or tab starts at the first match from the view's top down (the first of all when none is below);
            // a new width keeps the match it was on as near as the count allows.
            _hits = TextFind.Matches(content, _find);
            if (_findMoved)
            {
                int below = _hits.FindIndex(hit => hit.Line >= _first);
                _hit = below >= 0 ? below : 0;
                _seek = true;
            }
            else
            {
                _hit = Math.Clamp(_hit, 0, Math.Max(0, _hits.Count - 1));
            }

            (_hitsFind, _hitsTab, _hitsWidth) = (_find, active, width);
        }

        _findMoved = false;
        if (_seek && _hits.Count > 0 && (_hits[_hit].Line < _first || _hits[_hit].Line >= _first + _shown))
        {
            // Into view a third of the way down, so the lines before it read as its context.
            (_first, _shown) = Viewport(_count, capacity, _hits[_hit].Line - _shown / 3);
        }

        _seek = false;
        if (_tallestWidth != width)
        {
            // Every other tab built and laid out once a visit (the shown one is above), and again only when the width
            // moves: the scroll keys redraw on every press. A group's own content is never built: its sub-tabs are leaves (2026-11-28).
            _tallest = _count + band;
            for (int i = 0; i < tabs.Count; i++)
            {
                if (i != active)
                {
                    _tallest = Math.Max(_tallest, ScreenPane.RenderLines(tabs[i].Content(), _pane, width).Count + (tabs[i].Footer is not null ? FooterBandRows : 0));
                }
            }

            _tallestWidth = width;
        }

        bool more = _shown < _count;
        _moreShown = more;
        int pad = Math.Min(Math.Max(_tallest, _count + band), Math.Max(0, whole)) - (_shown + (more ? 1 : 0) + band) + (reserve - second.Count);

        // The spacer is a space, not an empty Text: Rows adds a line break only after a child that
        // rendered something, so an empty one would collapse the blank line. It holds the status line while one shows (2026-11-28),
        // one row cut to fit, so the click geometry under it holds.
        var lines = new List<IRenderable>(HeaderRows + _stripRows + _shown + Math.Max(0, pad));
        lines.AddRange(stripLines);
        // A tab's filter caption (2026-12-04) under a message too long for the rule, back once the next key clears it.
        var onRule = _status is { } said ? _pane.FitsRule(said.Kind, said.Text) : null;
        lines.Add(onRule is null && _status is { } status ? new FittedMarkup(MenuPane.StatusMarkup(status.Kind, status.Text))
            : FilterOf(tabs, active)?.Caption() is { } caption ? new FittedMarkup(Theme.DimMarkup(caption))
            : new Text(" "));
        int h = _hits.FindIndex(hit => hit.Line >= _first);
        int cursorLine = StopInView(tabs, active) ? _stopLines[_stop] : -1;
        for (int i = 0; i < _shown; i++)
        {
            int at = _first + i;
            var starts = new List<int>();
            int current = -1;
            for (; h >= 0 && h < _hits.Count && _hits[h].Line == at; h++)
            {
                starts.Add(_hits[h].Start);
                if (h == _hit)
                {
                    current = _hits[h].Start;
                }
            }

            IReadOnlyList<Segment> drawn = starts.Count == 0 ? content[at] : TextFind.Mark(content[at], starts, _find.Length, current);
            lines.Add(new SegmentLines(cursorLine == at ? Pointed(drawn, width) : drawn));
        }

        if (more)
        {
            lines.Add(new Markup(Theme.DimMarkup(MenuPane.NoPointer + MenuPane.MoreHint(_first, _shown, content.Count))));
        }

        // Over the band (2026-12-20), so it keeps its place from tab to tab.
        for (int i = 0; i < pad; i++)
        {
            lines.Add(new Text(" "));
        }

        if (band > 0 && _stopLines.Count == 0)
        {
            // Nothing to describe (2026-12-20): the band's rows blank, so the pane keeps its height.
            for (int i = 0; i < band; i++)
            {
                lines.Add(new Text(" "));
            }
        }
        else if (band > 0)
        {
            // The cursor's stop described under the content (2026-12-04, the menus' footer band): a rule, then the slab, a row with nothing to say
            // too, so the shape holds as the cursor moves; the cursor's stop, in view or not. A click there lands on no stop.
            var footer = _stopLines.Count > 0 && _stop >= 0 && _stop < _stopLines.Count ? leaf.Footer!(_stop) : null;
            var rows = footer is null ? [] : MenuPane.FooterLines(footer, MenuPane.BandTextWidth(width));
            lines.Add(new Markup(Theme.StyleMarkup(Theme.PaneRule, new string(ScreenPane.RuleGlyph, width))).Overflow(Overflow.Crop));
            for (int i = 0; i < MenuPane.FooterRows; i++)
            {
                lines.Add(new Markup(MenuPane.FooterSlabMarkup(i < rows.Count ? rows[i] : "", width)).Overflow(Overflow.Ellipsis));
            }
        }

        bool many = tabs.Count > 1;
        string hint = FilterOf(tabs, active) is { } filter ? FilterHint(cursorLine >= 0 && leaf.StopKeys is { } filterKeys ? filterKeys(_stop) : leaf.HintPart ?? "", filter.Get(), cursorLine >= 0, many)
            : _find.Length > 0 ? FindHint(_find, _hit, _hits.Count)
            : cursorLine >= 0 ? (leaf.StopKeys is { } keys ? StopsHint(keys(_stop), many, width - 1) : StopsHintText)   // only while the cursor's row is in view (2026-11-27): else the scroll hint
            : _actions.Count > 0 ? ButtonsHint([.. toggle is null ? Array.Empty<(char, string)>() : [(toggle.Key, toggle.Word)], .. _actions.Select(a => (a.Key, a.Word))], tabs: many, cells: width - 1, find: !_noFind, part: leaf.HintPart)
            : toggle is not null ? ToggleHint(toggle.Key, toggle.Word, tabs: many, cells: width - 1, part: leaf.HintPart)
            : PlainHint(many, leaf.HintPart);
        // Only a tab whose lines do something on a click has targets (the same test as the click's), so a plain text page shows no slab (2026-11-07).
        OverlayAim? aim = null;
        if (LinesAct(tabs, active))
        {
            var targets = new List<OverlayTarget>(_shown);
            for (int i = 0; i < _shown; i++)
            {
                string text = TextFind.LineText(content[_first + i]);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    targets.Add(new OverlayTarget(_stripRows + 1 + i, 0, width - 1, text));
                }
            }

            aim = new OverlayAim(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{label}\n{active}\n{_stripRows}"), targets);
        }

        _pane.ShowOverlay(new Rows(lines), hint, close: true, aim: aim, message: onRule);
    }
}

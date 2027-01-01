using NeonSidekick.Files;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>Where a menu's notices go: the transcript, or the status line of an open <see cref="MenuPane"/>.</summary>
public interface INoticeSink
{
    void Notice(string text);

    void Warning(string text);

    void Error(string text);
}

/// <summary>
/// One tab of a tabbed <see cref="MenuPage"/>: its strip title and its rows as markup (escaped by
/// the caller); with a <see cref="Caption"/> and a <see cref="Hint"/> of its own when the tabs
/// differ (the question pane: the question text and the keys of its kind), null for the page's.
/// </summary>
public sealed record MenuTab(string Title, IReadOnlyList<string> Rows)
{
    /// <summary>The tab's <see cref="MenuPage.Caption"/>; null for none.</summary>
    public string? Caption { get; init; }

    /// <summary>
    /// A few cells drawn right after the title in the strip (2026-10-07, the user's ask): a settings tab's count of rows that
    /// differ from the default (<c>SettingsMenu.ChangedBadge</c>); null for none.
    /// </summary>
    public string? Badge { get; init; }

    /// <summary>
    /// Its title drawn dim and italic on the strip (2026-10-16, the user's ask: <see cref="Theme.TabOff"/>, <see cref="Theme.TabActiveOff"/>
    /// while on it): a <c>/tools</c> menu whose switch is off (<c>ToolsText.MenuSwitchOn</c>), or a group whose menus all are. No marker and
    /// no width of its own, so the layout and the click spans are the same either way.
    /// </summary>
    public bool Off { get; init; }

    /// <summary>The tab's hint row; null for the page's.</summary>
    public string? Hint { get; init; }

    /// <summary>The tab's <see cref="MenuPage.Headings"/>; null for none.</summary>
    public IReadOnlySet<int>? Headings { get; init; }

    /// <summary>The tab's <see cref="MenuPage.Notes"/> (2026-12-20); null for none.</summary>
    public IReadOnlySet<int>? Notes { get; init; }

    /// <summary>The tab's <see cref="MenuPage.HeadingStops"/> (2026-11-29).</summary>
    public bool HeadingStops { get; init; }

    /// <summary>
    /// The row a switch to this tab (or sub-tab) lands on, through <see cref="MenuPage.StopFrom"/> (2026-11-30, Item #27: <c>/skills</c>' scope
    /// sub-tabs start on their first skill, past the <c>new skill…</c> row, as the open does); null keeps the page's <see cref="MenuPage.TabCursors"/>
    /// row, else the first stop.
    /// </summary>
    public int? StartRow { get; init; }

    /// <summary>The tab's <see cref="MenuPage.Filter"/>; null for a tab that does not filter.</summary>
    public string? Filter { get; init; }

    /// <summary>The tab's <see cref="MenuPage.Placeholder"/> (2026-11-07): its rows are an empty list's line, not picks.</summary>
    public bool Placeholder { get; init; }

    /// <summary>
    /// Space flips on this tab (2026-10-04: every settings tab, <see cref="App.SettingsMenu.FieldsTab"/>), whatever the page's
    /// <see cref="MenuPage.SpaceToggles"/> says (<see cref="MenuPage.SpaceFlips"/>); false leaves it to the page.
    /// </summary>
    public bool SpaceToggles { get; init; }

    /// <summary>
    /// The tabs this one holds (2026-10-10, the user's call: <c>/tools</c>' Database and Media, whose five menus each sat behind their
    /// switches on a page of their own): while it is the tab on show a second strip of their titles is drawn under the first
    /// (<see cref="InfoPane.SubStripRows"/>), and the rows, hint, caption, headings, filter and footer below are the shown one's
    /// (<see cref="Shown"/>); ←/→ walk them as tabs of the strip, Tab steps past them (<see cref="MenuPane.StepLeaf"/>). Its own
    /// <see cref="Rows"/> are not drawn. Null or empty for none (every other tab).
    /// </summary>
    public IReadOnlyList<MenuTab>? SubTabs { get; init; }

    /// <summary>
    /// The sub-tab on show (2026-10-10), an index into <see cref="SubTabs"/>, kept while the strip moves elsewhere so the keys coming back
    /// (Tab/Shift+Tab) find it; a click on the group's title opens its first instead (2026-12-13, the user's ask).
    /// </summary>
    public int Sub { get; init; }

    /// <summary>
    /// What the band under the list says for row r of this tab (2026-10-10: each of <see cref="SubTabs"/> describes its own rows),
    /// over the page's <see cref="MenuPage.Footer"/>, which still decides whether the band is drawn at all; null for the page's.
    /// </summary>
    public Func<int, MenuFooter?>? Footer { get; init; }

    /// <summary>The tab's <see cref="MenuPage.Marks"/>; null for none.</summary>
    public IReadOnlyDictionary<int, Style>? Marks { get; init; }

    /// <summary>The tab's <see cref="MenuPage.Moves"/> (2026-10-12): its rows are an order the move keys change.</summary>
    public bool Moves { get; init; }

    /// <summary>The tab's <see cref="MenuPage.Removes"/> (2026-10-16, the user's ask): Delete removes its cursor's row, with no move keys.</summary>
    public bool Removes { get; init; }

    /// <summary>
    /// The tab's <see cref="MenuPage.Sides"/> (later on 2026-10-13, the home bar's On the bar tab pinned left, center or right): Shift/Alt+←/→
    /// pin the cursor's row there, while the bare arrows still step the tabs.
    /// </summary>
    public bool Sides { get; init; }

    /// <summary>The tab whose rows show: the sub-tab on show, or this one when it holds none (2026-10-10).</summary>
    public MenuTab Shown => SubTabs is { Count: > 0 } subs ? subs[Math.Clamp(Sub, 0, subs.Count - 1)] : this;
}

/// <summary>
/// What a page's <see cref="MenuPage.Footer"/> says under the list for the cursor's row (2026-10-04): <paramref name="Text"/>
/// word-wrapped, then <paramref name="Last"/> (null for none) on the last row of its own, so a long text never cuts it.
/// </summary>
public sealed record MenuFooter(string Text, string? Last = null)
{
    /// <summary>
    /// <see cref="Text"/> is lines, one a row, each cut to the width, not one text to wrap (2026-10-10, <c>Advisor list</c>'s band: an
    /// advisor a line); more lines than rows end on <see cref="MenuPane.MoreLines"/>. Off for every other footer, whose texts (an MCP
    /// tool's description) may carry line breaks that were always read as spaces.
    /// </summary>
    public bool KeepLines { get; init; }

    /// <summary>
    /// The text laid out for the rows the slab really gives (2026-11-24, review #65: the theme editor's band was built for its full eight rows,
    /// so a short pane's cut kept the note and lost every failing pair); null reads <see cref="Text"/>. It is given the rows
    /// <see cref="MenuPane.FooterLines"/> leaves for the text.
    /// </summary>
    public Func<int, string>? Layout { get; init; }

    /// <summary>
    /// A line laid out before <see cref="Text"/>, wrapped on its own rows (2026-12-07, the user's ask: <c>/settings changed</c> cuts a long value
    /// in its row, and the band shows it whole above the brief); null for none. The text takes the rows it leaves.
    /// </summary>
    public string? First { get; init; }

    /// <summary>
    /// A line laid out after <see cref="First"/>, wrapped by cells on its own rows (2026-12-08, review #12: the changed page's whole
    /// <c>Default: …</c>, which rode at the end of <see cref="First"/> and was the part a long value's rows pushed out). Its rows are kept before
    /// <see cref="First"/> takes what is left, so it always shows; null for none.
    /// </summary>
    public string? Lead { get; init; }
}

/// <summary>
/// A button on a one-list page's title row (2026-09-21, the queue pane's <c>clear all</c>): drawn
/// dim after a bar (2026-12-20; as a tab nobody is on, after a dot, until then), the <see cref="FolderPane"/>'s shape; a click on it, or
/// <see cref="Key"/> typed (null for none), returns a <see cref="MenuPick"/> with
/// <see cref="MenuPick.Button"/> set. <paramref name="On"/> (later on 2026-09-29, the embedded model lists' filters) draws
/// it lit, with no tab's underline, so a button that is a switch shows its state; any number may be.
/// </summary>
public sealed record MenuButton(string Title, char? Key, bool On = false)
{
    /// <summary>
    /// A legend button that starts a group of its own (2026-12-07, <c>/hf</c>'s one-row legend, the user's ask): a caption button row draws
    /// <see cref="InfoPane.GroupSeparator"/> before it in place of the <c>·</c>. One cell either way, so a click's place is the same.
    /// </summary>
    public bool GroupStart { get; init; }

    /// <summary>
    /// A button that starts a row of its own on a page's <see cref="MenuPage.ButtonsAt"/> row (2026-12-09, Item #2: <c>/server</c>'s settings row over
    /// its filter row, the user's ask): the drawn buttons split at each, row k drawn at <c>ButtonsAt + k</c>, each from the pointer's column. A click
    /// on row k hits among that row's titles and returns the button's index in the whole list. The caller makes the block that many rows.
    /// On a <see cref="MenuPage.TabButtons"/> strip it starts a row of the strip under the tabs (2026-12-19, the user's ask: <c>/favorites</c>).
    /// </summary>
    public bool RowStart { get; init; }

    /// <summary>
    /// A key with no button drawn (2026-10-11, the <c>/shopping</c> pane's + and -: the title row ran out of room): the key still returns
    /// the button's pick, the strip neither draws nor clicks it. Hidden buttons go after the drawn ones, so a click's index is the same.
    /// </summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// The one tab of a tabbed page this button's key works on (2026-11-20, plan idempotent-mixing-ripple: <c>/mcp</c> › Servers' <c>a</c>,
    /// while an <c>a</c> on the Tools tab goes into its filter); null for every tab. A button with a tab is a key on a tabbed page even
    /// without <see cref="MenuPage.TabButtons"/>, whose strip would lose the tabs' badges, so it is never drawn or clicked there.
    /// </summary>
    public int? Tab { get; init; }

    /// <summary>
    /// The one sub-tab of <see cref="Tab"/> this button's key works on (2026-12-02, <c>/tools</c> › Core › Shell's <c>d</c> and <c>e</c>, the user's
    /// ask), for a group tab's menus; null for every sub-tab. Read only with <see cref="Tab"/> set.
    /// </summary>
    public int? Sub { get; init; }

    /// <summary>
    /// A named key that presses this button (2026-11-20, the memory-remember review's #19, #20, #37: <c>/theme</c>'s → edit, a page's
    /// <c>RightButton</c> until then): typed unmodified on a stop row of a page that is no <see cref="MenuPage.Placeholder"/>, it returns the
    /// button's pick as <see cref="Key"/> does, a tabbed page's by the same rule (<see cref="MenuButton.Tab"/>, <see cref="MenuPage.TabButtons"/>).
    /// A page that sets one gives that key to the button over its own job: the cursor's move, a nudge, a side, a tab step, a grid's move. A
    /// held key's queued presses go with it, so they never reach the next page. Null: none.
    /// 2026-11-29 (the favorites pane's Shift+Del = clear): typed with exactly <see cref="NamedModifiers"/>, unmodified by default.
    /// </summary>
    public ConsoleKey? NamedKey { get; init; }

    /// <summary>
    /// The modifiers <see cref="NamedKey"/> is typed with (2026-11-29, the favorites pane's Shift+Del = clear, the user's pick): exactly these
    /// of Shift, Ctrl and Alt, none by default. A Delete with a modifier is matched by Backspace with it too, as <see cref="InfoKey.Matches"/>
    /// does (Windows sends Shift+Backspace for Shift+Del's place on some keyboards); a plain Backspace never is, so it still erases a find.
    /// </summary>
    public ConsoleModifiers NamedModifiers { get; init; }

    /// <summary>
    /// <see cref="NamedKey"/> works on any page, an empty or <see cref="MenuPage.Placeholder"/> one too (2026-12-05, <c>/hf</c>'s F5: a refresh is
    /// wanted most on an error or "nothing found" page). False: only on a stop row of a page with rows, as before.
    /// </summary>
    public bool OnAnyPage { get; init; }
}

/// <summary>
/// One level of a menu in the pane: a title, the rows as markup (escaped by the caller), and the
/// hint row's text. A page built by <see cref="Tabbed"/> carries <see cref="Tabs"/>: the title row
/// becomes the <see cref="InfoPane.TabStripMarkup"/> strip and <see cref="Rows"/> are the active
/// tab's (<see cref="Tab"/>), so everything below the strip is the flat page's.
/// </summary>
public sealed record MenuPage(string Title, IReadOnlyList<string> Rows, string Hint)
{
    /// <summary>The tabs when the page has them; null for a one-list page.</summary>
    public IReadOnlyList<MenuTab>? Tabs { get; init; }

    /// <summary>
    /// The buttons on a one-list page's title row (2026-09-21), drawn after the title as the tab
    /// strip draws its titles, none active; null or empty for none (every page but the queue's).
    /// Ignored on a tabbed page: its strip is the tabs'.
    /// </summary>
    public IReadOnlyList<MenuButton>? Buttons { get; init; }

    /// <summary>
    /// The host sized <see cref="Rows"/> to the list's width (2026-12-19, <c>/favorites</c>' names cut in their middle): a resize comes back as a
    /// <see cref="MenuPick.Refresh"/> for it to build them again, as a <see cref="Nudges"/> page's does.
    /// </summary>
    public bool SizedRows { get; init; }

    /// <summary>The active tab's index into <see cref="Tabs"/>; 0 on a one-list page.</summary>
    public int Tab { get; init; }

    /// <summary>
    /// <see cref="Buttons"/> drawn and pressed on a tabbed page too (2026-10-15, <c>/eventlog</c>'s list: its log tabs and ⟳ refresh, more,
    /// computer on one title row): after the tabs on the strip, each behind a bar (2026-12-20), lit as a switch is, their keys pressing them while no filter is typed,
    /// a click on one a <see cref="MenuPick.Button"/>. Off (every other page): a tabbed page's buttons are ignored, as ever.
    /// </summary>
    public bool TabButtons { get; init; }

    /// <summary>
    /// With <see cref="TabButtons"/> and one tab: that tab's title left off the strip, so it reads as the title and the buttons (2026-12-06,
    /// <c>/hf</c>'s list, the user's ask: its one tab holds the sorts, which F6 or a click on <c>sorted by …</c> steps; ←/→ move in the search).
    /// No tab is lit then, and a click on the strip
    /// presses a button or nothing.
    /// </summary>
    public bool HideLoneTab { get; init; }

    /// <summary>
    /// Heard with the tab's index each time a key or a click switches tabs inside a pick (2026-10-20, the code review of the Mac's
    /// <c>/eventlog</c>: it read every tab before it drew, each up to 30 s). A host that reads a tab on its first open starts the read here
    /// and shows the page again through <see cref="MenuPane.PickAsync"/>'s <c>stale</c> once it is in. Null for none.
    /// </summary>
    public Action<int>? TabShown { get; init; }

    /// <summary>
    /// Plain text drawn under the title or the strip, above the status line (a question over its
    /// answers): escaped by the pane, word-wrapped to at most <see cref="MenuPane.CaptionMaxRows"/>
    /// rows with the last cut by an ellipsis, or the more <see cref="CaptionGrows"/> allows. Null for none (every page but the question pane).
    /// </summary>
    public string? Caption { get; init; }

    /// <summary>
    /// The <see cref="Caption"/> may take more than <see cref="MenuPane.CaptionMaxRows"/> rows (2026-10-10, the user's ask: a long
    /// <c>ask_user</c> question was cut by the ellipsis and could not be read whole): as many as the menu's room leaves over the
    /// strip, the status row, a footer and <see cref="MenuPane.CaptionKeepRows"/> list rows (<see cref="MenuPane.CaptionRoom"/>);
    /// the list scrolls under it as ever. False (every page but the question pane): three rows.
    /// </summary>
    public bool CaptionGrows { get; init; }

    /// <summary>
    /// A line break in the <see cref="Caption"/> starts a row of its own, each line wrapped by itself (2026-11-20, the user's ask: the
    /// embedded models' two-line legend), as <see cref="MenuFooter.KeepLines"/> keeps a footer's; unlike the footer's, a line too long
    /// for the row wraps rather than being cut. False (every other page): any whitespace, a line break too, reads as one space.
    /// </summary>
    public bool CaptionKeepLines { get; init; }

    /// <summary>
    /// Under <see cref="CaptionKeepLines"/>, a line with a run of two or more spaces after its indent is columns (2026-12-29, the user's asks:
    /// <c>/downloads</c>' drive row and <c>/sampling</c>'s lines): drawn as written on one row, cut with an ellipsis when it doesn't fit. A line without
    /// one wraps as ever. False (every other page): runs of spaces read as one.
    /// </summary>
    public bool CaptionColumns { get; init; }

    /// <summary>
    /// The lit cells of the <see cref="LedMeter"/> in the caption (2026-12-29, <c>/downloads</c>' drive row): its first run of LEDs is drawn in the
    /// theme's gradient, the rest dim. Null (every other page): none.
    /// </summary>
    public int? CaptionMeter { get; init; }

    /// <summary>
    /// A dim line before the <see cref="Caption"/>, wrapped the same way (2026-11-20, the user's pick: the fit marks' estimate with their
    /// legend; over it since later that day, the user's call). The first cut when the rows run out (<see cref="MenuPane.CaptionLines"/>).
    /// A blank row sits over it, apart from the title (2026-11-27, the user's ask), outside the caption's room. Null for none.
    /// </summary>
    public string? CaptionNote { get; init; }

    /// <summary>
    /// Buttons drawn in place of <see cref="CaptionNote"/>'s lines (2026-12-06, <c>/hf</c>'s legend, the user's ask: each item a filter), one entry
    /// per line of the note: a list makes that line a row of buttons (one row, never wrapped, cut by the list's width; lit as the strip's are),
    /// null keeps it a dim line. A click presses one: <see cref="MenuPick.Button"/> past <see cref="Buttons"/>, the legend's buttons in order.
    /// They have no keys. Null (every other page): none.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<MenuButton>?>? CaptionButtons { get; init; }

    /// <summary>
    /// The auto-complete's ghost (2026-12-05, <c>/hf</c>'s search): dim text drawn right after the caption row's <see cref="MenuPane.GhostCaret"/>
    /// (<see cref="MenuPane.GhostAt"/>), and while it is set Tab returns <see cref="MenuPick.Complete"/> ahead of the tab step (Shift+Tab still
    /// steps). The host works the offer out on each rebuild and takes the ghost in itself. Null (every other page): none.
    /// </summary>
    public string? CaptionGhost { get; init; }

    /// <summary>
    /// The longest <see cref="Filter"/> typing or a paste may make (2026-12-05: <c>/hf</c>'s search takes 120, a query with keywords outruns 40);
    /// <see cref="MenuFilter.MaxLength"/> for every other list.
    /// </summary>
    public int FilterMaxLength { get; init; } = MenuFilter.MaxLength;

    /// <summary>
    /// A blank row over the <see cref="Caption"/>, apart from the title (2026-12-04, the user's ask: the embedded models' legend), outside the
    /// caption's room as the note's blank is; one blank either way when a <see cref="CaptionNote"/> is drawn too. False for none.
    /// </summary>
    public bool CaptionGap { get; init; }

    /// <summary>A mark drawn in <see cref="Theme.GoodText"/> where a caption row opens with it (2026-12-24, the user's ask: the isolation hosts' ✓); null for none.</summary>
    public string? CaptionGoodMark { get; init; }

    /// <summary>
    /// Under <see cref="CaptionKeepLines"/>, the caption's blank lines draw as rules (2026-12-06, the user's ask: <c>/hf</c>'s search line, easy to
    /// lose under three legend rows): a row of <see cref="ScreenPane.RuleGlyph"/> across the list in <see cref="Theme.PaneRule"/>, no row added. A
    /// short room that drops the blanks drops the rules with them; the note's leading blank stays a blank. False (every other page): blanks.
    /// </summary>
    public bool CaptionBlanksRuled { get; init; }

    /// <summary>
    /// A span of a plain caption row that a click presses as button <c>Button</c> (2026-12-06, the user's ask: <c>/hf</c>'s <c>sorted by …</c>
    /// steps the sort), drawn in <see cref="Theme.TabIdle"/> as an unlit button. It is found in the caption's last line (never a note row, a
    /// legend's or a rule), searched forward from that line's first row (2026-12-07, reviews #62 and #63: <c>/hf</c>'s counts lead that line,
    /// and its reading's word echo after them, or a Search: row above, took it), so a search typed with the same words never does, on a short
    /// pane too; <c>Button</c> is a page button's index (a hidden one). A row cut too short to hold it has no link. Null (every other page): none.
    /// </summary>
    public (string Text, int Button)? CaptionLink { get; init; }

    /// <summary>
    /// A clear button on the caption's search row (2026-12-10, the user's ask: as the draft row's ✕ clears the draft): <see cref="ScreenPane.ClearGlyph"/>
    /// at the right end of the row holding <see cref="MenuPane.GhostCaret"/>, one blank after it, while <see cref="Filter"/> has text and the row leaves
    /// it room; a click on it or the cell either side clears the filter as Esc's first press does (<see cref="MenuPick.Filter"/> empty). False: none.
    /// </summary>
    public bool CaptionClear { get; init; }

    /// <summary>
    /// A caret in the <see cref="Filter"/> (2026-12-06, the user's ask: <c>/hf</c>'s ←/→ move in its search): its index in the text, on for this
    /// page. ←/→ (no modifiers) come back as <see cref="MenuPick.FilterCaret"/> with no <see cref="MenuPick.Filter"/>; typing, Backspace, Del and a
    /// paste act at it (<see cref="MenuFilter.EditAt"/>, <see cref="MenuFilter.PastedAt"/>) and come back with both. The host draws it. Null
    /// (every other page): the filter appends and takes off its end, and the arrows are the tabs'.
    /// </summary>
    public int? FilterCaret { get; init; }

    /// <summary>
    /// Space returns the cursor's row as a <see cref="MenuPick"/> with <see cref="MenuPick.Toggle"/>
    /// set, the status cleared as Enter clears it (a checkbox list); false (every other page):
    /// Space is swallowed.
    /// </summary>
    public bool SpaceToggles { get; init; }

    /// <summary>Whether Space flips here: the page's <see cref="SpaceToggles"/>, or the shown tab's own (<see cref="MenuTab.SpaceToggles"/>, 2026-10-04).</summary>
    public bool SpaceFlips => SpaceToggles || (Tabs is { } tabs && Tab >= 0 && Tab < tabs.Count && (tabs[Tab].SpaceToggles || tabs[Tab].Shown.SpaceToggles));

    /// <summary>The sub-tab on show on the active tab (2026-10-10, <see cref="MenuTab.SubTabs"/>); −1 when it holds none.</summary>
    public int Sub => Tabs is { } tabs && Tab >= 0 && Tab < tabs.Count && tabs[Tab].SubTabs is { Count: > 0 } subs ? Math.Clamp(tabs[Tab].Sub, 0, subs.Count - 1) : -1;

    /// <summary>
    /// The row the cursor lands on after a switch to each tab, by tab index (clamped to the tab's
    /// rows); null (every page but the question pane): the first row.
    /// </summary>
    public IReadOnlyList<int>? TabCursors { get; init; }

    /// <summary>
    /// Typed characters (lowercase) that move the cursor to a row of <see cref="Rows"/>, exactly as
    /// the arrows would — Enter still picks; null for none (every page but the yes/no one).
    /// </summary>
    public IReadOnlyDictionary<char, int>? Hotkeys { get; init; }

    /// <summary>
    /// The page is a question (2026-12-26, the last-10 review's #12): a MIDI button's Esc or command never answers it (<see cref="ScreenPane.SuppressPedal"/>).
    /// Set by the pages that ask; the shared yes/no page is one by its keys (<see cref="Asks"/>).
    /// </summary>
    public bool Question { get; init; }

    /// <summary>Whether the page asks: <see cref="Question"/>, or the shared yes/no page.</summary>
    public bool Asks => Question || ReferenceEquals(Hotkeys, App.SettingsMenu.ConfirmHotkeys);

    /// <summary>
    /// The name each row of <see cref="Rows"/> jumps by (2026-10-03, the user's ask: the theme pickers): a typed letter or digit
    /// moves the cursor to the next stop after it whose name starts with that character, case folded, wrapping at the end
    /// (<see cref="TypeAhead"/>, the folder picker's type-ahead), so a second press goes on to the next. Enter still picks; a
    /// character no other row starts with does nothing. Null for none (every page but the themes').
    /// </summary>
    public IReadOnlyList<string>? JumpNames { get; init; }

    /// <summary>
    /// The row Backspace moves the cursor to, exactly as the arrows would — Enter still picks; the
    /// <c>(none)</c> row of a picker that has one. Null for none (every other page).
    /// </summary>
    public int? BackspaceRow { get; init; }

    /// <summary>The hint a tab without one of its own shows, set by <see cref="Tabbed"/>; null on a one-list page (<see cref="Hint"/> is the one).</summary>
    public string? BaseHint { get; init; }

    /// <summary>
    /// A column drawn to the right of the list (2026-10-02, the user's ask: the theme pickers' preview, <see cref="ThemePreview"/>),
    /// asked for afresh at every draw as (the cursor's row, the column's width, its rows): one renderable per row, each drawn one
    /// row high at that width, from the row under the title down. The pane draws it only while the window leaves the list
    /// <see cref="MenuPane.SideMinListWidth"/> cells and the column <see cref="MenuPane.SideMinWidth"/> (<see cref="MenuPane.SideWidth"/>);
    /// narrower, the page is drawn as one without. A click on it does nothing but where <see cref="SideHit"/> says. Null for none (every page
    /// but the themes' and the pictures').
    /// </summary>
    public Func<int, int, int, IReadOnlyList<IRenderable>>? Side { get; init; }

    /// <summary>
    /// Whether a cell of the <see cref="Side"/> column, as (its column, its row under the strip), takes a double-click (2026-12-20, the user's ask: the
    /// picture beside <c>/favorites</c>' list opens in the viewer): two clicks on such cells are a <see cref="MenuPick.OnSide"/>. Null (the theme
    /// pages): the column takes no click.
    /// </summary>
    public Func<int, int, bool>? SideHit { get; init; }

    /// <summary>
    /// The rows of <see cref="Rows"/> that are section headings (2026-10-03, the user's call: <c>/tools</c>' Offered
    /// tab and <c>/mcp</c>'s Tools tab): each one's markup is a <see cref="SectionRule.Markup(string, string?, string?)"/>,
    /// drawn as a <see cref="SectionRule"/> to the list's edge with no pointer, and never a cursor stop — nor is an empty
    /// row (<c>""</c>, the gap before a heading) on such a page (<see cref="IsStop"/>). Null for none: every row a stop,
    /// an empty one too, as every page was before.
    /// </summary>
    public IReadOnlySet<int>? Headings { get; init; }

    /// <summary>
    /// Whether the cursor may rest on a <see cref="Headings"/> row (2026-11-29, the user's ask: <c>/tools</c> › Offered's headings switch
    /// their group): the arrows, Home/End, the page keys, the wheel and a click land on it as on a row (a gap stays no stop), and on the
    /// cursor it draws with the pointer before the rule. False keeps the headings no stop, as every other page has them.
    /// </summary>
    public bool HeadingStops { get; init; }

    /// <summary>
    /// Rows drawn as plain text with no pointer that the cursor, the arrows, a click and Enter pass by (2026-12-06, the user's ask: <c>/server</c>'s
    /// Embedded section leads with its filter buttons and the legend, and blank rows set its sections apart). Unlike a <see cref="Headings"/> row,
    /// no rule is drawn. On a page with them an empty row is no stop either (<see cref="IsStop"/>). Null for none.
    /// </summary>
    public IReadOnlySet<int>? Notes { get; init; }

    /// <summary>
    /// The list row <see cref="Buttons"/> are drawn on, in place of the title row (2026-12-06, the user's ask: <c>/server</c>'s filters only touch
    /// the embedded rows, so they sit under the Embedded heading): one row from the pointer's column, lit as on the title, cut with an ellipsis
    /// when narrow (<see cref="InfoPane.ButtonRowMarkup"/>); one click on a button presses it, and the keys press them wherever the cursor is.
    /// The row should be one of <see cref="Notes"/>, so it is never a stop; its own text is not drawn. Null: the title row's, as before.
    /// </summary>
    public int? ButtonsAt { get; init; }

    /// <summary>
    /// The list's first rows that hold still (2026-12-12, the user's ask: Settings › Embedded models' KV and filter rows scrolled off with the models): drawn at
    /// the top on every scroll position, the scrolled window the rows under them, the more line counting those alone. They are notes, never a stop; a
    /// click on <see cref="ButtonsAt"/>' row among them still presses. A one-list page only; a room too short for them and three rows draws as with none. 0 for none.
    /// </summary>
    public int PinnedRows { get; init; }

    /// <summary>
    /// The rows the side column asks for under the title, the footer band included (2026-11-24, the <c>/theme edit</c> pane: the preview fills the
    /// pane); 0 for <see cref="MenuPane.SideMinRows"/>. A short list is padded beside it, within the cap, so <c>Menus max height</c> still holds.
    /// </summary>
    public int SideRows { get; init; }

    /// <summary>
    /// Whether the <see cref="Side"/> column starts at the list's first row (2026-12-20, the user's ask: the picture's top in line with the first file's), under
    /// the title, the caption's rows and the one blank row, and not right under the title; its rows are the ones left from there, and
    /// <see cref="SideHit"/>'s row counts from there too. A one-line status takes the blank row's place and a longer one takes the list's rows, so the
    /// column neither moves nor changes size for one. False (the theme pages): from under the title, as before.
    /// </summary>
    public bool SideAtList { get; init; }

    /// <summary>The footer band's slab rows (2026-11-24, the <c>/theme edit</c> pane's taller band); 0 for <see cref="MenuPane.FooterRows"/>.</summary>
    public int FooterRows { get; init; }

    /// <summary><see cref="FooterRows"/>, or the pane's default.</summary>
    internal int FooterSlabRows => FooterRows > 0 ? FooterRows : MenuPane.FooterRows;

    /// <summary>
    /// The text under the list for the cursor's row, as (tab, row) → text (2026-10-04, the UI review: <c>/settings</c> said nothing
    /// about a row, while <c>neon_help</c> had every one's description): drawn dim, word-wrapped to <see cref="MenuPane.FooterRows"/>
    /// rows, and those rows kept whatever the row returns (null for nothing), so the pane holds its height as the cursor moves.
    /// Null for none: no rows kept.
    /// </summary>
    public Func<int, int, MenuFooter?>? Footer { get; init; }

    /// <summary>
    /// The hint for the cursor's row (2026-12-04, the user's ask: the police jurisdiction's locked rows don't say <c>Enter / Space = on or
    /// off</c>), drawn in place of <see cref="Hint"/>; null from it, or none set, keeps <see cref="Hint"/>.
    /// </summary>
    public Func<int, string?>? HintAt { get; init; }

    /// <summary>
    /// The text typed to filter the rows (2026-10-03, the user's ask: <c>/tools</c>' and <c>/skills</c>' Offered tabs and
    /// <c>/mcp</c>'s Tools tab, <see cref="MenuFilter"/>): a character that types, and Backspace while there is text, return a
    /// <see cref="MenuPick"/> with the new text as <see cref="MenuPick.Filter"/> for the menu to rebuild the rows by; ESC with
    /// text returns <c>""</c>, so the first ESC clears the filter and the next closes. Null for a page that does not filter
    /// (every page but those three tabs): the keys are what they were. Taken from the tab on a tabbed page.
    /// </summary>
    public string? Filter { get; init; }

    /// <summary>
    /// Whether the rows stand in for a list that is empty (2026-11-07, the second code review: guessed from the one row being all dim, which a real
    /// row can be, an ended process in <c>/process</c>): the host's line saying so, no target under the pointer. Taken from the tab on a tabbed page.
    /// </summary>
    public bool Placeholder { get; init; }

    /// <summary>
    /// The rows are cells of a grid (2026-10-10, the avatar picker's emoji, <see cref="MenuGrid"/>): laid out left to right in lines of
    /// the width, a heading or a gap a line of its own; ←/→ and ↑/↓ move in two dimensions, so on a tabbed grid page only Tab and
    /// Shift+Tab step tabs; the cursor's cell alone is highlighted, a click lands on a cell. Null for a list (every other page).
    /// </summary>
    public MenuGrid? Grid { get; init; }

    /// <summary>
    /// Rows drawn on a slab of their own style when the cursor is elsewhere (2026-10-10, the avatar picker: the profile's avatar and
    /// the ones other profiles use); a grid page's only (a list row has room for words). Taken from the tab on a tabbed page. Null for none.
    /// </summary>
    public IReadOnlyDictionary<int, Style>? Marks { get; init; }

    /// <summary>
    /// The rows are an order the user changes (2026-10-12, the user's ask: the home bar's chips, "change the order of items"):
    /// Shift+↑/↓ and Alt+↑/↓ return a <see cref="MenuPick"/> with <see cref="MenuPick.Move"/> −1 or +1 for the cursor's row,
    /// Alt+Home/End (and Shift+Home/End) <see cref="int.MinValue"/> or <see cref="int.MaxValue"/> (to the top, to the bottom),
    /// Delete one with <see cref="MenuPick.Remove"/>. Shift is there beside Alt because Windows Terminal binds Alt+arrows to
    /// moving between panes and Terminal.app sends Option+↑ as a bare ESC first. Taken from the tab on a tabbed page. False (every
    /// other page): the keys are what they were. A page that removes rows but keeps no order sets <see cref="Removes"/> instead.
    /// </summary>
    public bool Moves { get; init; }

    /// <summary>
    /// Delete removes the cursor's row (2026-10-16, the user's ask: the queue pane first, then every list that removes one): Delete returns a
    /// <see cref="MenuPick"/> with <see cref="MenuPick.Remove"/>, as on a <see cref="Moves"/> page, while Shift/Alt+arrows stay what they were;
    /// the host does what its own remove does, asking where that asks, and skips a row that is no item. Before the filter's edit, which reads
    /// Backspace alone, so Delete never edits a typed filter. Taken from the tab on a tabbed page. False: Delete is what it was.
    /// </summary>
    public bool Removes { get; init; }

    /// <summary>
    /// The rows are an order in two groups, pinned left and pinned right (2026-10-13, the user's ask: the hint bar's and the tool
    /// bar's items on either side): Shift+←/→ and Alt+←/→ return a <see cref="MenuPick"/> with <see cref="MenuPick.Side"/> −1 or +1
    /// for the cursor's row (<see cref="MenuPane.SideOf"/>). On an untabbed page, and since later on 2026-10-13 on a tab that asks
    /// (<see cref="MenuTab.Sides"/>, taken from it), where the bare ←/→ still walk the tabs. False: the keys are what they were.
    /// </summary>
    public bool Sides { get; init; }

    /// <summary>
    /// ←/→ step a value of the cursor's row (2026-11-16, plan sharded-hugging-puppy #54, <c>/theme edit</c>'s lightness and its color
    /// picker's bars): on a page without tabs they return a <see cref="MenuPick"/> with <see cref="MenuPick.Nudge"/> −1 or +1, Shift
    /// making it −5 or +5, a held arrow's queued presses summed into one pick, so a long hold redraws once. Never with <see cref="Sides"/>,
    /// which takes Shift+←/→ itself (<see cref="MenuPane.PickAsync"/> refuses the pair). False: the keys are what they were.
    /// </summary>
    public bool Nudges { get; init; }

    /// <summary>
    /// A page over <paramref name="tabs"/> showing <paramref name="tab"/>: the strip labelled
    /// <paramref name="title"/>, that tab's rows, its caption, and its hint when it has one else
    /// <paramref name="hint"/> (kept as <see cref="BaseHint"/> for the tabs without); a tab with sub-tabs gives its shown one's
    /// (<see cref="MenuTab.Shown"/>, 2026-10-10).
    /// </summary>
    public static MenuPage Tabbed(string title, IReadOnlyList<MenuTab> tabs, int tab, string hint)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        if (tabs.Count == 0)
        {
            throw new ArgumentException("A tabbed page needs at least one tab.", nameof(tabs));
        }

        tab = Math.Clamp(tab, 0, tabs.Count - 1);
        var shown = tabs[tab].Shown;
        return new MenuPage(title, shown.Rows, shown.Hint ?? hint) { Tabs = tabs, Tab = tab, Caption = shown.Caption, BaseHint = hint, Headings = shown.Headings, Notes = shown.Notes, HeadingStops = shown.HeadingStops, Filter = shown.Filter, Placeholder = shown.Placeholder, Marks = shown.Marks, Moves = shown.Moves, Removes = shown.Removes, Sides = shown.Sides };
    }

    /// <summary>
    /// Whether the cursor may rest on <paramref name="row"/>: any row of a page without <see cref="Headings"/> or <see cref="Notes"/>; on one with
    /// either, a row that is neither empty, nor a note, nor a heading. Pure.
    /// </summary>
    /// <remarks>A heading is a stop too on a page with <see cref="HeadingStops"/> (2026-11-29); a gap or a note (2026-12-06) never.</remarks>
    public bool IsStop(int row) =>
        (Headings is null && Notes is null)
        || (row >= 0 && row < Rows.Count && Rows[row].Length > 0 && Notes?.Contains(row) != true && (HeadingStops || Headings?.Contains(row) != true));

    /// <summary>
    /// The first stop (<see cref="IsStop"/>) from <paramref name="row"/> on in <paramref name="step"/>'s direction (+1 down,
    /// −1 up), <paramref name="row"/> itself included, wrapping past the ends when <paramref name="wrap"/>, else the first
    /// stop the other way; <paramref name="row"/> clamped when the page has none. Pure.
    /// </summary>
    public int StopFrom(int row, int step, bool wrap = false)
    {
        int count = Rows.Count;
        if (count == 0)
        {
            return 0;
        }

        step = step < 0 ? -1 : 1;
        row = wrap ? ((row % count) + count) % count : Math.Clamp(row, 0, count - 1);
        for (int i = 0, r = row; i < count; i++)
        {
            if (IsStop(r))
            {
                return r;
            }

            r += step;
            if (r < 0 || r >= count)
            {
                if (!wrap)
                {
                    break;
                }

                r = (r + count) % count;
            }
        }

        if (!wrap)
        {
            for (int r = row - step; r >= 0 && r < count; r -= step)
            {
                if (IsStop(r))
                {
                    return r;
                }
            }
        }

        return row;
    }

    /// <summary>
    /// The row a view showing <paramref name="cursor"/> should start at or above: the first of the rows directly over it
    /// that are no stop — the gap and the heading of its section — so reaching the top of a section shows its heading
    /// (2026-10-03), and its <see cref="Notes"/> rows too (2026-12-06). <paramref name="cursor"/> itself on a page without either. Pure.
    /// </summary>
    public int LeadRow(int cursor)
    {
        int top = cursor;
        while ((Headings is not null || Notes is not null) && top > 0 && top - 1 < Rows.Count && !IsStop(top - 1))
        {
            top--;
        }

        return top;
    }

    /// <summary>
    /// The page's last row when no stop follows <paramref name="cursor"/> and the rows after it are <see cref="Notes"/> (2026-12-10: the catalog's legend
    /// under its rows), so a view on the last stop shows them; <paramref name="cursor"/> itself otherwise (a stop below it, or a heading). Pure.
    /// </summary>
    public int TailRow(int cursor)
    {
        if (Notes is null || cursor < 0 || cursor >= Rows.Count - 1)
        {
            return cursor;
        }

        for (int r = cursor + 1; r < Rows.Count; r++)
        {
            if (IsStop(r) || !Notes.Contains(r))
            {
                return cursor;
            }
        }

        return Rows.Count - 1;
    }
}

/// <summary>
/// What <see cref="MenuPane.PickAsync"/> returns on Enter — or on Space over a page whose
/// <see cref="MenuPage.SpaceToggles"/> (<see cref="Toggle"/> true): the tab shown (0 on a one-list
/// page) and the cursor's row within it. A press on one of the page's <see cref="MenuPage.Buttons"/>
/// (2026-09-21) is <see cref="Button"/> at its index, the row still the cursor's; −1 otherwise. A key that edits the page's
/// <see cref="MenuPage.Filter"/> (2026-10-03) is <see cref="Filter"/>, the text it leaves; null otherwise. <see cref="Sub"/> is the sub-tab
/// on show on a tab that holds them (2026-10-10, <see cref="MenuTab.SubTabs"/>), −1 on one that does not. <see cref="Refresh"/>
/// (2026-10-12): nothing picked — the page's facts changed under it (<see cref="MenuPane.PickAsync"/>'s <c>stale</c>), so the host builds it
/// again and shows it with the same tab, sub-tab and cursor. <see cref="Side"/> (2026-10-13, <see cref="MenuPage.Sides"/>): −1 to pin the
/// cursor's row left, +1 right, 0 for anything else.
/// </summary>
/// <see cref="Complete"/> (2026-12-05): Tab on a page with a <see cref="MenuPage.CaptionGhost"/>, for the host to take the ghost in.
/// <see cref="OnSide"/> (2026-12-20, <see cref="MenuPage.SideHit"/>): a double-click on what the side column shows, the row still the cursor's.
public readonly record struct MenuPick(int Tab, int Row, bool Toggle = false, int Button = -1, string? Filter = null, int Sub = -1, int Move = 0, bool Remove = false, bool Refresh = false, int Side = 0, int Nudge = 0, bool Complete = false, int? FilterCaret = null, bool OnSide = false);

/// <summary>
/// A menu in the bottom pane: the <see cref="InfoPane"/> shape for a list — a title, a status line
/// for what the last action did, the rows with the cursor's one highlighted, a hint row — over the
/// <see cref="ScreenPane"/> overlay, the keys through the <see cref="KeySource"/>. <see cref="PickAsync"/>
/// reads a level and returns the pick (the tab and the row within it; null for ESC) with the pane still open, so a
/// caller can show the next level or the same one again; <see cref="EditAsync"/> shows a page with
/// the input row under it (an overlay with a slot) and runs the <see cref="InputLine"/> there;
/// <see cref="Close"/> ends the visit. As an <see cref="INoticeSink"/> it puts a menu's notices on
/// the status line while it is open — drawn with the next page, which always follows (the settings
/// loop shows the list again, a typed fallback its slot), so a save never shows on a stale row.
///
/// <para>The wheel over the list moves the cursor a row a notch (never wrapping); over the transcript
/// above the pane it scrolls the transcript (2026-09-26), the cursor left where it was.</para>
///
/// <para>Keys: Up/Down move (wrapping), Home/End, PageUp/PageDown by a page, Enter picks (and
/// clears the status — the action's result fills it), ESC backs out; on a tabbed page ←/→ and
/// Tab/Shift+Tab switch tabs (wrapping, the cursor back on the first row, the status dropped —
/// a switch ends the action that wrote it, 2026-09-20, the user's ask) exactly as the info pane's do; a character in the page's <see cref="MenuPage.Hotkeys"/> moves the cursor
/// to its row as the arrows would (Enter still picks; the yes/no pane's <c>y</c> / <c>n</c>), and
/// Backspace to the page's <see cref="MenuPage.BackspaceRow"/> the same way (a picker's <c>(none)</c> row);
/// on a page whose <see cref="MenuPage.SpaceToggles"/>, Space returns the row like Enter with
/// <see cref="MenuPick.Toggle"/> set (a checkbox list); a switch to a tab lands on its
/// <see cref="MenuPage.TabCursors"/> row when the page has them, and a tab's own caption and hint
/// (<see cref="MenuTab.Caption"/>, <see cref="MenuTab.Hint"/>) follow it;
/// every other key is swallowed. On a page with <see cref="MenuPage.Headings"/> (2026-10-03) every move lands on a
/// stop (<see cref="MenuPage.StopFrom"/>): the arrows step past a heading and its gap, Home / End and the page keys
/// and the wheel take the nearest stop the way they went, a click on a heading or a gap is a miss, and reaching the
/// top of a section brings its heading into view.
/// A left click on a row moves the cursor there, exactly as the arrows would, and a second on the
/// same row within <see cref="DoubleClick.Interval"/> picks it exactly as Enter would (2026-09-18);
/// one on a tab's title switches to that tab exactly as the tab keys would, a double-click there
/// switching once; one on a one-list page's button (<see cref="MenuPage.Buttons"/>, 2026-09-21) is
/// the button's pick, as its key is (the status cleared as Enter clears it: the press's result
/// fills it); one on the <see cref="ScreenPane.CloseGlyph"/> at the first row's right edge is
/// ESC (null); one on a title of the second strip (<see cref="MenuTab.SubTabs"/>, 2026-10-10) switches to that sub-tab; two left clicks off the pane — the transcript, a rule, the hint row — within the
/// interval close every level at once (<see cref="ScreenPane.Dismiss"/>, later on 2026-09-18: the
/// hosts above find <see cref="ScreenPane.Dismissed"/> and back out without a draw), where the × is
/// one level back; a single click there, a right click and a drag do nothing. The pane takes the mouse for the
/// list (the injected hook, the same one the input line uses for a draft) on every
/// <see cref="PickAsync"/> and hands it back in <see cref="Close"/>, so the terminal's own
/// selection needs Shift while a menu is open, as it does over a draft.
/// A row longer than the width is cut at the edge with an ellipsis, never wrapped
/// (<see cref="FittedMarkup"/>, 2026-09-18), so the viewport's count holds. A list longer than the
/// room the window leaves scrolls behind a viewport, the last row saying so
/// (<see cref="MoreHint"/>); the room is the <c>Menus max height</c> share of the window
/// (<see cref="ScreenPane.MenuContentRows"/>, 2026-10-01), and a tabbed page keeps its tallest
/// tab's height on every tab (<see cref="TabBodyRows"/>, the same day; a second strip counted in, 2026-10-10). Without the pane (no geometry) there is nothing to draw: the callers
/// branch to a Spectre prompt, and a call here throws.</para>
/// </summary>
public sealed class MenuPane : INoticeSink
{
    /// <summary>
    /// The dim last row when the list is cut by the window: where the view is and how much there is, <c>▲▼ 13–25 of 58</c>, each
    /// arrow only while there is more that way, a space in its place otherwise (2026-10-04, the UI review: <c>↑/↓ for more</c>
    /// until then said neither). <paramref name="first"/> is the first row shown (from 0), <paramref name="shown"/> how many. Pinned.
    /// </summary>
    public static string MoreHint(int first, int shown, int count) =>
        string.Concat(first > 0 ? "▲" : " ", first + shown < count ? "▼" : " ", " ",
            (first + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), "–",
            (first + shown).ToString(System.Globalization.CultureInfo.InvariantCulture), " of ",
            count.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// Which way a click on a <see cref="MoreHint"/> row pages (2026-10-14, the user's ask: the row took no click), drawn at column 0
    /// after <paramref name="lead"/>: −1 left of the <c>▼</c>'s column while the <c>▲</c> is drawn (the lead and the <c>▲</c>), +1 on
    /// the <c>▼</c> or the count after it while the <c>▼</c> is drawn, null otherwise — the arrows touch, so each one's target is its cell
    /// and its outer side. The menus, the folder pane, the info panes and the input line's completion list share it. Pure.
    /// </summary>
    public static int? MoreStep(int x, string lead, int first, int shown, int count)
    {
        ArgumentNullException.ThrowIfNull(lead);
        bool up = first > 0;
        bool down = first + shown < count;
        int downAt = TextCells.Width(lead) + TextCells.Width(up ? "▲" : " ");
        return x < downAt ? (up && x >= 0 ? -1 : null) : down ? +1 : null;
    }

    /// <summary>
    /// A <see cref="MenuFooter"/> laid out for <paramref name="width"/> cells: its text wrapped (<see cref="CaptionRows"/>) to the
    /// <see cref="FooterRows"/> its last line leaves, then that line cut to the width. Pure.
    /// </summary>
    public static IReadOnlyList<string> FooterLines(MenuFooter footer, int width, int slabRows = FooterRows)
    {
        ArgumentNullException.ThrowIfNull(footer);
        int room = footer.Last is null ? slabRows : slabRows - 1;
        var rows = new List<string>();
        // The lead's rows kept first (2026-12-08, review #12), leaving the brief a row at least, so a long First can't push it out.
        var leadRows = footer.Lead is { } lead && room > 1 ? CellRows(lead, width, room - 1) : [];
        if (footer.First is { } first && room - leadRows.Count > 1)
        {
            // The whole value first (2026-12-07), leaving the brief a row at least: none at all when the slab has no row to spare (2026-12-08,
            // review fix #15: at one row it pushed the brief out, at none it left the text a negative count). Wrapped by cells, never by words, so
            // a value's own spacing shows as it is (review fix #86: the word wrap read runs of blanks as one).
            rows.AddRange(CellRows(first, width, room - 1 - leadRows.Count));
        }

        rows.AddRange(leadRows);
        room -= rows.Count;

        string text = footer.Layout?.Invoke(room) ?? footer.Text;
        rows.AddRange(footer.KeepLines ? KeptLines(text, width, room) : CaptionRows(text, width, room));
        if (footer.Last is { } last && width > 0)
        {
            rows.AddRange(CaptionRows(last, width, 1));
        }

        return rows;
    }

    /// <summary>The last of a <see cref="MenuFooter.KeepLines"/> footer's rows when its lines are more than it has (2026-10-10). Pinned.</summary>
    public static string MoreLines(int count) => "+" + count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " more";

    /// <summary><paramref name="text"/>'s lines, each cut to <paramref name="width"/>, at most <paramref name="maxRows"/>, the last saying how many more. Pure.</summary>
    private static List<string> KeptLines(string text, int width, int maxRows)
    {
        var rows = new List<string>();
        if (width <= 0 || maxRows <= 0)
        {
            return rows;
        }

        var lines = text.ReplaceLineEndings("\n").Split('\n');
        int shown = lines.Length <= maxRows ? lines.Length : maxRows - 1;
        rows.AddRange(lines.Take(shown).Select(line => ScreenPane.Fit(line, width)));
        if (shown < lines.Length)
        {
            rows.Add(ScreenPane.Fit(MoreLines(lines.Length - shown), width));
        }

        return rows;
    }

    /// <summary>
    /// The rows a page's <see cref="MenuPage.Footer"/> text takes, kept whether or not the row under the cursor has a text (2026-10-04).
    /// Four since 2026-10-07 (the user's ask, with <c>/memory</c>'s footer: four rows of the list's width hold a whole 300-character
    /// memory down to about 80 columns, and the longer tool and setting descriptions stopped being cut); three until then. Five
    /// since 2026-10-10 (the user's ask: a footer with a last line, <c>Default: …</c>, left its text three rows, and the longer
    /// setting descriptions, Botchat's <c>Multi-embedded</c>, were cut again). Pinned.
    /// </summary>
    public const int FooterRows = 5;

    /// <summary>
    /// The rule over a page's <see cref="MenuPage.Footer"/> (2026-10-05, the user's ask: with a short list the description read as
    /// more of its rows): one row of <see cref="ScreenPane.RuleGlyph"/> in <see cref="Theme.PaneRule"/>, the text's rows on the
    /// <see cref="Theme.MenuFooter"/> slab under it. Pinned.
    /// </summary>
    public const int FooterRuleRows = 1;

    /// <summary>What the cursor's row starts with; every other row gets the same width of spaces. Pinned.</summary>
    public const string Pointer = "▸ ";
    public const string NoPointer = "  ";

    /// <summary>
    /// The lead of a page's own button rows (<see cref="MenuPage.ButtonsAt"/>): one cell, since each title carries a space before it, so the first
    /// glyph starts in the rows' first column (2026-12-10, the user's ask: <c>/server</c>'s 🎚️ sat a cell right of the names under it).
    /// </summary>
    public const string ButtonRowLead = " ";

    /// <summary>The <see cref="DoubleClick"/> key of a click off the pane (2026-09-18): no list row, and never the pairing's own −1.</summary>
    public const int OutsideRow = -2;

    /// <summary>The most rows a page's <see cref="MenuPage.Caption"/> takes; the last is cut with an ellipsis. Pinned.</summary>
    public const int CaptionMaxRows = 3;

    /// <summary>The list rows a <see cref="MenuPage.CaptionGrows"/> caption leaves under it (2026-10-10): three rows and the more row. Pinned.</summary>
    public const int CaptionKeepRows = 4;

    /// <summary>
    /// The footer band's slab rows on a pane of <paramref name="content"/> rows under a <paramref name="header"/> (2026-11-24, the last-7 review's
    /// #55): the page's own count, cut so the list keeps its rows up to <see cref="CaptionKeepRows"/> (three and the more row), never under one
    /// slab row. The text is cut to the rows given (<see cref="FooterLines"/>); a footer with a <see cref="MenuFooter.Layout"/> (the theme editor's
    /// worst-first band) is laid out for them instead, so it drops its least. Pure.
    /// </summary>
    internal static int SlabRows(MenuPage page, int content, int header)
    {
        ArgumentNullException.ThrowIfNull(page);
        int keep = Math.Min(Math.Max(1, page.Rows.Count), CaptionKeepRows);
        return Math.Min(page.FooterSlabRows, Math.Max(1, content - header - FooterRuleRows - keep));
    }

    /// <summary>
    /// The most rows a <see cref="MenuPage.CaptionGrows"/> caption takes (2026-10-10): the menu's <paramref name="contentRows"/> less the
    /// strip's, the status's and the footer's rows and the list's, up to <see cref="CaptionKeepRows"/> of them; never fewer than
    /// <see cref="CaptionMaxRows"/>. Pure.
    /// </summary>
    public static int CaptionRoom(int contentRows, int stripRows, int statusRows, int footerRows, int listRows) =>
        Math.Max(CaptionMaxRows, contentRows - stripRows - statusRows - footerRows - Math.Min(Math.Max(0, listRows), CaptionKeepRows));

    /// <summary>The window height assumed when the console reports none (the mention list sizes by it too).</summary>
    public const int DefaultHeight = 24;

    /// <summary>The fewest cells the list keeps beside a <see cref="MenuPage.Side"/> column (2026-10-02).</summary>
    public const int SideMinListWidth = 36;

    /// <summary>The blank cells between the list and a <see cref="MenuPage.Side"/> column.</summary>
    public const int SideGap = 2;

    /// <summary>The double-click's key for the side column (2026-12-20): clear of the rows (from 0) and of <see cref="ScreenPane.OutsideKey"/>'s.</summary>
    private const int SideRow = int.MinValue;

    /// <summary>The narrowest <see cref="MenuPage.Side"/> column drawn; a window that leaves less draws the page without it.</summary>
    public const int SideMinWidth = 40;

    /// <summary>The widest <see cref="MenuPage.Side"/> column: past it the list takes the room (the Theme Atlas's screen is 66 cells and its margins).</summary>
    public const int SideMaxWidth = 72;

    /// <summary>The fewest rows a <see cref="MenuPage.Side"/> column gets under the title: a short list is padded to it, within the pane's cap.</summary>
    public const int SideMinRows = 8;

    private readonly ScreenPane _pane;
    private readonly KeySource _keys;
    private readonly Action<bool>? _mouse;
    private readonly Func<string?>? _clipboard;
    private readonly DoubleClick _clicks;
    private readonly List<(NoticeKind Kind, string Text)> _status = new();

    /// <summary>
    /// The page the last pick returned a <see cref="MenuPick.Refresh"/> for (2026-12-05, <c>/process</c>'s live list): its title, tab and sub-tab.
    /// The next pick of the same page is a re-show, not an open: it keeps the double-click under way (a rebuild each second would often land
    /// between a double-click's two clicks), and neither raises <see cref="Opening"/> nor re-sends the mouse mode.
    /// </summary>
    private (string Title, int Tab, int Sub)? _refreshed;
    private MenuPage? _page;
    private int _cursor;
    private int _first;

    // The page's pinned rows as this draw kept them (2026-12-12, MenuPage.PinnedRows): 0 for none or a room too short; then a view row i is row i while
    // i < _pinned, else row _first + i - _pinned (RowAt), and _first is never above _pinned.
    private int _pinned;

    /// <summary>The page row drawn on view row <paramref name="i"/>: the pinned rows first, then the scrolled window (<see cref="_pinned"/>).</summary>
    private int RowAt(int i) => i < _pinned ? i : _first + i - _pinned;

    // The viewport of a page another one took over (2026-11-20, #26): its title, tab, sub-tab and first row, until it comes back or the pane closes.
    private (string Title, int Tab, int Sub, int First)? _stash;
    private int _shown;
    // Whether the last draw put the more row under the shown rows (2026-10-14: a click on it pages).
    private bool _moreShown;
    private int _captionRows;

    /// <summary>The caption's rows as last drawn (2026-12-06), after the short window's cut: a click on a legend button reads its row here.</summary>
    private IReadOnlyList<CaptionRow> _captionLayout = [];

    // The caption's clear button as last drawn (2026-12-10, MenuPage.CaptionClear): its caption row (-1 for none) and its column.
    private int _clearRow = -1;
    private int _clearColumn;
    private int _stripRows = 1;

    // The status lines' rows as drawn with the blanks round them, or the spacer's one (2026-11-07): a status added or cleared since the last draw moves
    // no click.
    private int _statusRows = 1;

    // The row a click put the cursor on (2026-11-07), -1 none: a click never scrolls the list, so while the cursor stays there Show brings no heading in.
    private int _clickedRow = -1;
    private int _subRows;
    private int _inputRows;
    private int _sideWidth;

    // The side column's first row under the strip (MenuPage.SideAtList, 2026-12-20): the caption's rows and the blank row (or the status's) over the list, else 0.
    private int _sideTop;
    private int _listWidth;
    private bool _open;

    // A grid page's lines as last drawn (2026-10-10, MenuGrid): the viewport (_first, _shown) counts these, not rows, and the
    // arrows and clicks find cells by them.
    private IReadOnlyList<MenuGridLine> _lines = [];

    /// <param name="mouse">Takes (true) or hands back (false) the console's mouse; null when the screen has none to take.</param>
    /// <param name="clipboard">The clipboard's text a right-click pastes into a page's filter (2026-10-14, the user's call: Ctrl+V's paste already
    /// landed there); null = a right-click is nothing.</param>
    public MenuPane(ScreenPane pane, KeySource keys, Action<bool>? mouse = null, Func<string?>? clipboard = null)
    {
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));
        _mouse = mouse;
        _clipboard = clipboard;
        _clicks = new DoubleClick(pane.Time);
    }

    /// <summary>The kinds of line the status shows, in the transcript's colours.</summary>
    public enum NoticeKind
    {
        Notice,
        Warning,
        Error,
    }

    /// <summary>The pane can host a menu: the screen has the bottom pane.</summary>
    public bool Enabled => _pane.Enabled;

    /// <summary>
    /// Whether the last <see cref="PickAsync"/> came back null because the key read ran dry (no keyboard), not from the user's Esc
    /// (2026-11-24, the last-7 review's #3: <c>ask_user</c> told a dry read from a decline). Cleared at the start of every pick.
    /// </summary>
    public bool ReadDry { get; private set; }

    /// <summary>A visit is in progress: between the first <see cref="PickAsync"/> and <see cref="Close"/>.</summary>
    public bool IsOpen => _open;

    /// <summary>
    /// The title of the page on show while a visit is in progress, else null (2026-10-14, the Web UI's "waiting for an answer at the PC":
    /// a pane the page cannot answer, named). Plain text, as the page was given it; read from any thread.
    /// </summary>
    public string? OpenTitle => Volatile.Read(ref _open) ? Volatile.Read(ref _page)?.Title : null;

    /// <summary>Told each page's title as it is drawn (later on 2026-10-14: the screen watches for a pane a command from the Web UI opened with no ask on the page).</summary>
    public Action<string>? Opening { get; set; }

    /// <summary>The status lines shown under the title (tests).</summary>
    public IReadOnlyList<(NoticeKind Kind, string Text)> Status => _status;

    // ── Pinned statics ──────────────────────────────────────────────────────

    /// <summary>The title row: the label style, like the info pane's strip label. Escaped.</summary>
    public static string TitleMarkup(string title) =>
        $"[{Theme.Label.ToMarkup()}]{Markup.Escape(TextCells.Spaced(title))}[/]";

    /// <summary>A row: the pointer and the menu highlight on the cursor's row, an indent on the others. <paramref name="row"/> is markup already.</summary>
    public static string RowMarkup(string row, bool active) =>
        active ? $"[{Theme.MenuHighlight.ToMarkup()}]{Pointer}{row}[/]" : NoPointer + row;

    /// <summary>
    /// <see cref="RowMarkup"/> as a list draws it: one row, cut at the edge, the cursor's highlight to the edge (2026-12-20, the user's pick: one
    /// cursor in every list; it ended with the row's text until then).
    /// </summary>
    internal static IRenderable Row(string row, bool active) => new FittedMarkup(RowMarkup(row, active), active ? Theme.MenuHighlight : (Style?)null);

    /// <summary>
    /// The cells a band's text has on a slab of <paramref name="width"/> (2026-12-20): <see cref="NoPointer"/>'s margin at both ends, so the text
    /// doesn't run to the slab's edge. Every pane that lays a band's text out reads it here. Pure.
    /// </summary>
    public static int BandTextWidth(int width) => Math.Max(1, width - 2 * TextCells.Width(NoPointer));

    /// <summary>
    /// The width of a <see cref="MenuPage.Side"/> column in a window <paramref name="width"/> cells wide (2026-10-02): what the
    /// list's <see cref="SideMinListWidth"/>, the <see cref="SideGap"/> and the last column (never written, as the bars leave it)
    /// leave, up to <see cref="SideMaxWidth"/>; 0, no column, under <see cref="SideMinWidth"/>. Pure.
    /// </summary>
    public static int SideWidth(int width)
    {
        int side = Math.Min(SideMaxWidth, width - 1 - SideMinListWidth - SideGap);
        return side >= SideMinWidth ? side : 0;
    }

    /// <summary>The row ↓ (+1) or ↑ (−1) moves the cursor; 0 for every other key. Pure.</summary>
    private static int ArrowStep(ConsoleKeyInfo key) => key.Key switch
    {
        ConsoleKey.DownArrow => 1,
        ConsoleKey.UpArrow => -1,
        _ => 0,
    };

    /// <summary>
    /// Where a key takes a grid page's cursor from <paramref name="from"/> (2026-10-10, <see cref="MenuGrid"/>): ←/→ the cell before or
    /// after, on across lines and wrapping; ↑/↓ the same column a cell line up or down, wrapping; the page keys a view's lines,
    /// stopping at the ends. Null for any other key (Home, End and the rest are the list's).
    /// </summary>
    private int? GridStep(MenuPage page, int from, ConsoleKeyInfo key) => key.Key switch
    {
        ConsoleKey.LeftArrow => page.StopFrom(from - 1, -1, wrap: true),
        ConsoleKey.RightArrow => page.StopFrom(from + 1, +1, wrap: true),
        ConsoleKey.UpArrow => MenuGrid.Vertical(_lines, from, -1, wrap: true),
        ConsoleKey.DownArrow => MenuGrid.Vertical(_lines, from, +1, wrap: true),
        ConsoleKey.PageUp => PagedFrom(page, from, -1),
        ConsoleKey.PageDown => PagedFrom(page, from, +1),
        _ => null,
    };

    /// <summary>
    /// Where a page up (<paramref name="dir"/> −1) or down (+1) takes the cursor from <paramref name="from"/>: a grid's view of lines, the
    /// same column, stopping at the ends; a list's view of rows onto a stop the way it went. PgUp/PgDn and the more row's arrows (2026-10-14).
    /// </summary>
    private int PagedFrom(MenuPage page, int from, int dir) =>
        page.Grid is not null ? MenuGrid.Vertical(_lines, from, dir, wrap: false, Math.Max(1, _shown - 1))
        : dir > 0 ? page.StopFrom(Math.Min(Math.Max(0, page.Rows.Count - 1), from + Math.Max(1, _shown)), +1)
        : page.StopFrom(Math.Max(0, from - Math.Max(1, _shown)), -1);

    /// <summary>A status line: the transcript's glyph and colour for the kind. Escaped.</summary>
    public static string StatusMarkup(NoticeKind kind, string text) => kind switch
    {
        NoticeKind.Warning => TranscriptRenderer.WarningMarkup(text),
        NoticeKind.Error => TranscriptRenderer.ErrorMarkup(text),
        _ => TranscriptRenderer.NoticeMarkup(text),
    };

    /// <summary>
    /// Which rows to show: all of them when <paramref name="count"/> fits <paramref name="capacity"/>;
    /// otherwise one fewer than the capacity (the <see cref="MoreHint"/> row takes the last slot),
    /// starting at <paramref name="first"/> moved just far enough to keep <paramref name="cursor"/>
    /// in view. Pure.
    /// </summary>
    public static (int First, int Shown) Viewport(int count, int cursor, int capacity, int first)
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
        cursor = Math.Clamp(cursor, 0, count - 1);
        if (cursor < first)
        {
            first = cursor;
        }
        else if (cursor >= first + shown)
        {
            first = cursor - shown + 1;
        }

        return (Math.Clamp(first, 0, count - shown), shown);
    }

    /// <summary>The caret a host ends its caption's search row with, after which <see cref="MenuPage.CaptionGhost"/> is drawn (2026-12-05).</summary>
    public const string GhostCaret = "▏";

    /// <summary>
    /// A plain caption row's markup: escaped, its <see cref="CaptionRow.LinkStart"/> span (<paramref name="link"/>'s text) in
    /// <see cref="Theme.TabIdle"/>, as an unlit button (2026-12-06, <see cref="MenuPage.CaptionLink"/>), and a <paramref name="goodMark"/> it opens with
    /// (<see cref="MenuPage.CaptionGoodMark"/>) in <see cref="Theme.GoodText"/>; a row holding a <paramref name="meter"/>'s LEDs
    /// (<see cref="MenuPage.CaptionMeter"/>, 2026-12-29) has them in the theme's colors. Pure.
    /// </summary>
    public static string CaptionRowMarkup(CaptionRow row, string? link, string? goodMark = null, int? meter = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (meter is { } lit && LedMeter.Find(row.Text) is { } run)
        {
            return Markup.Escape(row.Text[..run.Start]) + LedMeter.Markup(lit, run.Cells) + Markup.Escape(row.Text[(run.Start + run.Cells)..]);
        }

        if (goodMark is { Length: > 0 } && row.LinkStart < 0 && row.Text.StartsWith(goodMark, StringComparison.Ordinal))
        {
            return Theme.StyleMarkup(Theme.GoodText, goodMark) + Markup.Escape(row.Text[goodMark.Length..]);
        }

        if (row.LinkStart < 0 || link is null || row.LinkStart + link.Length > row.Text.Length)
        {
            return Markup.Escape(row.Text);
        }

        int end = row.LinkStart + link.Length;
        return Markup.Escape(row.Text[..row.LinkStart]) + Theme.StyleMarkup(Theme.TabIdle, row.Text[row.LinkStart..end]) + Markup.Escape(row.Text[end..]);
    }

    /// <summary>
    /// Whether a click at column <paramref name="x"/> falls on <paramref name="row"/>'s link (<see cref="MenuPage.CaptionLink"/>, 2026-12-06): the
    /// cells from the link's start to its end, the caption drawn from column 0. Pure.
    /// </summary>
    public static bool OnLink(CaptionRow row, string link, int x)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(link);
        if (row.LinkStart < 0 || row.LinkStart + link.Length > row.Text.Length)
        {
            return false;
        }

        int start = TextCells.Width(row.Text[..row.LinkStart]);
        return x >= start && x < start + TextCells.Width(link);
    }

    /// <summary>
    /// Where <paramref name="ghost"/> goes among the caption's <paramref name="rows"/> (2026-12-05, <c>/hf</c>'s completion): the row holding the
    /// <see cref="GhostCaret"/>, wherever the note's lines and a wrap put it, and the ghost cut to the cells left after that row's text in
    /// <paramref name="width"/>; null with no caret, or no room. Pure.
    /// </summary>
    public static (int Row, string Ghost)? GhostAt(IReadOnlyList<(string Text, bool Dim)> rows, string ghost, int width)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(ghost);
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Text.EndsWith(GhostCaret, StringComparison.Ordinal))
            {
                int room = width - TextCells.Width(rows[i].Text);
                if (room <= 0 || ghost.Length == 0)
                {
                    return null;
                }

                string cut = ghost;
                while (cut.Length > 0 && TextCells.Width(cut) > room)
                {
                    cut = TextCut.Safe(cut, cut.Length - 1);
                }

                return cut.Length == 0 ? null : (i, cut);
            }
        }

        return null;
    }

    /// <summary>
    /// <paramref name="page"/>'s <see cref="MenuPage.Caption"/> and <see cref="MenuPage.CaptionNote"/> laid out for a row of
    /// <paramref name="width"/> cells, each row with whether it is drawn dim (2026-11-20, the embedded models' legend): the note first,
    /// dim, over the caption's rows (later on 2026-11-20, the user's call: the estimate above the legend), the caption's rows
    /// (<see cref="CaptionRows"/>, or each of its lines through it under <see cref="MenuPage.CaptionKeepLines"/>) still taking the room first, so
    /// the note is still the first cut. At most <paramref name="maxRows"/>, plus a blank row over a drawn note (2026-11-27, the user's ask: the
    /// estimate apart from the title), which goes with the note. A page with neither property gets <see cref="CaptionRows"/>' rows.
    /// Under <see cref="MenuPage.CaptionKeepLines"/> (2026-12-06, <c>/hf</c>'s caption, the user's layout): an empty line is a blank row, and the
    /// note keeps its line breaks, laid out line by line in the rows left, a line past them dropped whole. When the caption's rows, blanks
    /// included, won't all fit, the blanks go first (they're only spacing) and there is no note; then a line past the room joins the last row,
    /// cut with an ellipsis. So the rows shown never grow as the room shrinks. Pure.
    /// </summary>
    public static IReadOnlyList<(string Text, bool Dim)> CaptionLines(MenuPage page, int width, int maxRows) =>
        [.. CaptionLayout(page, width, maxRows).Select(row => (row.Text, row.Dim))];

    /// <summary>
    /// <see cref="CaptionLines"/> with each row's buttons (2026-12-06, <see cref="MenuPage.CaptionButtons"/>): a button row's text is its titles as
    /// <see cref="InfoPane.ButtonRowMarkup"/> lays them out, <see cref="CaptionRow.FirstButton"/> the index of its first among all the legend's.
    /// The one layout the draw, the height (<see cref="TabBodyRows"/>), the clicks and the ghost's row read. Pure.
    /// </summary>
    public static IReadOnlyList<CaptionRow> CaptionLayout(MenuPage page, int width, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.CaptionKeepLines)
        {
            return KeptLayout(page, width, maxRows);
        }

        var rows = new List<(string Text, bool Dim)>();
        if (page.Caption is { } caption)
        {
            rows.AddRange(CaptionRows(caption, width, maxRows).Select(row => (row, false)));
        }

        if (page.CaptionNote is { } note && maxRows - rows.Count > 0)
        {
            // The rows the caption left, drawn over it (2026-11-20, the user's call), a blank row over them (2026-11-27, the user's ask).
            return [new CaptionRow("", true), .. CaptionRows(note, width, maxRows - rows.Count).Select(row => new CaptionRow(row, true)), .. rows.Select(r => new CaptionRow(r.Text, r.Dim))];
        }

        // A blank row over the caption on its own (2026-12-04, CaptionGap), as over a note.
        var plain = rows.Select(r => new CaptionRow(r.Text, r.Dim)).ToList();
        return page.CaptionGap && plain.Count > 0 ? [new CaptionRow("", false), .. plain] : plain;
    }

    /// <summary>One row of a caption as laid out: its text, whether dim, and the buttons it holds (a legend row), the first's index among them all.</summary>
    /// <param name="Rule">A blank drawn as a rule (<see cref="MenuPage.CaptionBlanksRuled"/>, 2026-12-06); its text stays empty.</param>
    /// <param name="LinkStart">Where <see cref="MenuPage.CaptionLink"/>'s text starts in <paramref name="Text"/> on the row that holds it (2026-12-06); −1 for none.</param>
    public sealed record CaptionRow(string Text, bool Dim, IReadOnlyList<MenuButton>? Buttons = null, int FirstButton = 0, bool Rule = false, int LinkStart = -1);

    /// <summary>A row of buttons' plain text, as <see cref="InfoPane.ButtonRowMarkup"/> lays its titles out.</summary>
    public static string ButtonRowText(IReadOnlyList<MenuButton> buttons) =>
        string.Concat(buttons.Select((b, i) => (i == 0 ? "" : b.GroupStart ? InfoPane.GroupSeparator : InfoPane.TitleSeparator) + " " + TextCells.Spaced(b.Title) + " "));

    // A line of columns under MenuPage.CaptionColumns: two spaces or more between its words (2026-12-29).
    private static bool IsColumns(MenuPage page, string line) => page.CaptionColumns && line.Trim().Contains("  ", StringComparison.Ordinal);

    /// <summary><see cref="CaptionLayout"/> under <see cref="MenuPage.CaptionKeepLines"/> (2026-12-06).</summary>
    private static List<CaptionRow> KeptLayout(MenuPage page, int width, int maxRows)
    {
        var rows = new List<(string Text, bool Dim)>();
        int linkFrom = -1;   // the caption's last line's first row (reviews #62 and #63)
        if (page.Caption is { } caption)
        {
            var all = caption.ReplaceLineEndings("\n").Split('\n');
            int full = all.Sum(line => line.Trim().Length == 0 || IsColumns(page, line) ? 1 : CaptionRows(line, width, int.MaxValue).Count);
            bool spaced = full <= maxRows && width > 0;
            var lines = spaced ? all : [.. all.Where(line => line.Trim().Length > 0)];
            int lastLine = Array.FindLastIndex(lines, line => line.Trim().Length > 0);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0)
                {
                    rows.Add(("", false));
                    continue;
                }

                int left = maxRows - rows.Count;
                if (left <= 0)
                {
                    // No room for this line or the rest: they join the last row, cut with an ellipsis, as CaptionRows' overflow does.
                    if (rows.Count > 0 && width > 0)
                    {
                        string rest = string.Join(' ', lines.Skip(i).Where(line => line.Trim().Length > 0));
                        rows[^1] = (ScreenPane.Fit(rows[^1].Text + (rest.Length > 0 ? " " + rest : ""), width), false);
                        linkFrom = rows.Count - 1;   // the last line joined here: its link searched from this row, gone if the cut took it
                    }

                    break;
                }

                if (i == lastLine)
                {
                    linkFrom = rows.Count;
                }

                if (IsColumns(page, lines[i]))
                {
                    rows.Add((ScreenPane.Fit(lines[i].TrimEnd(), width), false));   // as written, on its one row (2026-12-29)
                    continue;
                }

                // A line's own indent is kept, its wrapped rows under it (2026-12-24, the isolation hosts' "Press c" under its ⚠ line).
                string indent = new(' ', Math.Min(lines[i].Length - lines[i].TrimStart(' ').Length, Math.Max(0, width - 1)));
                rows.AddRange(CaptionRows(lines[i], width - indent.Length, left).Select(row => (indent + row, false)));
            }

            if (!spaced)
            {
                // Blanks dropped for room: no note either, so the legends go before the spacing and never come back on a shorter room.
                return Linked([.. rows.Select(r => new CaptionRow(r.Text, r.Dim))]);
            }
        }

        var noted = new List<CaptionRow>();
        int room = maxRows - rows.Count;
        if (page.CaptionNote is { } note && room > 0)
        {
            var noteLines = note.ReplaceLineEndings("\n").Split('\n');
            int first = 0;
            for (int i = 0; i < noteLines.Length && room > 0; i++)
            {
                var buttons = page.CaptionButtons is { } all && i < all.Count ? all[i] : null;
                if (buttons is { Count: > 0 })
                {
                    noted.Add(new CaptionRow(ButtonRowText(buttons), true, buttons, first));
                    first += buttons.Count;
                    room--;
                    continue;
                }

                var wrapped = CaptionRows(noteLines[i], width, room);
                noted.AddRange(wrapped.Select(row => new CaptionRow(row, true)));
                room -= wrapped.Count;
            }
        }

        // A blank caption line is a rule on a page that asks (2026-12-06); the link goes in the caption's last line.
        var caption2 = Linked(rows.Select(r => new CaptionRow(r.Text, r.Dim, Rule: page.CaptionBlanksRuled && r.Text.Length == 0)).ToList());
        if (noted.Count > 0)
        {
            return [new CaptionRow("", true), .. noted, .. caption2];
        }

        return page.CaptionGap && caption2.Count > 0 ? [new CaptionRow("", false), .. caption2] : caption2;

        // The link's first match from the last line's first row on (reviews #62 and #63), never a rule.
        List<CaptionRow> Linked(List<CaptionRow> caption)
        {
            if (page.CaptionLink is { Text.Length: > 0 } link && linkFrom >= 0)
            {
                for (int i = linkFrom; i < caption.Count; i++)
                {
                    if (!caption[i].Rule && caption[i].Text.IndexOf(link.Text, StringComparison.Ordinal) is >= 0 and var start)
                    {
                        caption[i] = caption[i] with { LinkStart = start };
                        break;
                    }
                }
            }

            return caption;
        }
    }

    /// <summary>
    /// A <see cref="MenuPage.Caption"/> laid out for a row of <paramref name="width"/> cells: the
    /// words (any whitespace between them, a line break included, reads as one space) wrapped
    /// greedily by <see cref="TextCells"/>, a word wider than the row broken across rows (2026-10-20; cut with an ellipsis until then), and at
    /// most <paramref name="maxRows"/> rows — what would not fit joins the last row, cut with an
    /// ellipsis. Empty for a blank caption or no room. Pure.
    /// </summary>
    public static IReadOnlyList<string> CaptionRows(string caption, int width, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(caption);
        var rows = new List<string>();
        if (width <= 0 || maxRows <= 0)
        {
            return rows;
        }

        var line = new System.Text.StringBuilder();
        int used = 0;
        foreach (var word in caption.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            int cells = TextCells.Width(word);
            if (line.Length > 0 && used + 1 + cells <= width)
            {
                line.Append(' ').Append(word);
                used += 1 + cells;
                continue;
            }

            if (line.Length > 0)
            {
                rows.Add(line.ToString());
                line.Clear();
            }

            // A word wider than a row is broken across rows, never cut (2026-10-20, a review: a task's command line with no spaces lost its
            // tail in the approval's caption); the rows past the most still end on the ellipsis below.
            string rest = BreakByCells(word, width, rows);
            line.Append(rest);
            used = TextCells.Width(rest);
        }

        if (line.Length > 0)
        {
            rows.Add(line.ToString());
        }

        if (rows.Count > maxRows)
        {
            string rest = string.Join(' ', rows.Skip(maxRows - 1));
            rows.RemoveRange(maxRows - 1, rows.Count - (maxRows - 1));
            rows.Add(ScreenPane.Fit(rest, width));
        }

        return rows;
    }

    /// <summary>
    /// Adds <paramref name="text"/>'s leading rows of exactly what fits <paramref name="width"/> cells to <paramref name="rows"/> while it is wider,
    /// a wide character never split (one alone wider than the row still takes a row), and returns the rest, which fits. Since 2026-12-20 a path breaks after
    /// its last separator that fits, so a file's name stays whole; inside a name only when it alone is wider than a row. Pure but for the list.
    /// </summary>
    private static string BreakByCells(string text, int width, List<string> rows)
    {
        string rest = text;
        while (TextCells.Width(rest) > width)
        {
            int take = 0, taken = 0;
            while (take < rest.Length)
            {
                int w = TextCells.ElementWidth(rest, take, out int length);
                if (taken + w > width)
                {
                    break;
                }

                taken += w;
                take += length;
            }

            if (take == 0)
            {
                TextCells.ElementWidth(rest, 0, out int first);
                take = Math.Max(1, first);
            }

            int separator = rest.AsSpan(0, take).LastIndexOfAny('\\', '/');
            if (separator >= 0 && take < rest.Length)
            {
                // The name the row would cut: whole on the next one, unless no row holds it.
                int end = rest.AsSpan(separator + 1).IndexOfAny('\\', '/');
                string name = end < 0 ? rest[(separator + 1)..] : rest.Substring(separator + 1, end + 1);
                take = TextCells.Width(name) <= width ? separator + 1 : take;
            }

            rows.Add(rest[..take]);
            rest = rest[take..];
        }

        return rest;
    }

    /// <summary>
    /// <paramref name="text"/> wrapped by cells, not words (2026-12-08, review fix #86: <see cref="MenuFooter.First"/>, a setting's whole value, whose
    /// runs of blanks the word wrap read as one): each line on rows of its own, its spacing kept, at most <paramref name="maxRows"/> rows, the last
    /// ending on an ellipsis when more would follow. Empty for no room. Pure.
    /// </summary>
    public static IReadOnlyList<string> CellRows(string text, int width, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(text);
        var all = new List<string>();
        if (width <= 0 || maxRows <= 0)
        {
            return all;
        }

        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            all.Add(BreakByCells(line, width, all));
        }

        if (all.Count <= maxRows)
        {
            return all;
        }

        // The last row says more follows: its own text and an ellipsis, cut to the width.
        var rows = all.Take(maxRows - 1).ToList();
        rows.Add(ScreenPane.Fit(all[maxRows - 1] + "…", width));
        return rows;
    }

    // ── The visit ───────────────────────────────────────────────────────────

    /// <summary>
    /// Each tab's sub-tab on show as the last <see cref="PickAsync"/> returned (2026-10-10, <see cref="MenuTab.Sub"/>): ←/→ move them with no
    /// pick, so a host that builds the page again after one carries them over; 0 for a tab without, empty before any.
    /// </summary>
    public IReadOnlyList<int> ShownSubs => _page?.Tabs?.Select(t => t.Sub).ToList() ?? [];

    /// <summary>
    /// The tab, its sub-tab and the cursor's row on the page on show, while a visit is open (2026-12-01, the toolbar landing: a glyph
    /// double-clicked over <c>/tools</c> closes it when the cursor is already on the glyph's row); null otherwise. Read before
    /// <see cref="Close"/>, on the screen's thread.
    /// </summary>
    public (int Tab, int Sub, int Row)? CursorPlace =>
        _open && _page is { } page ? (page.Tab, page.Tabs is { } tabs && page.Tab < tabs.Count ? tabs[page.Tab].Sub : page.Sub, _cursor) : null;

    /// <summary>
    /// Shows <paramref name="page"/> with the cursor on row <paramref name="cursor"/> and reads
    /// keys until Enter (the tab shown and the row's index within it) or ESC, the token or no
    /// keyboard (null). The pane stays open either way: the caller shows the next page or calls
    /// <see cref="Close"/>. The mouse is taken here every time (an <see cref="EditAsync"/> in
    /// between hands it back with its line). <paramref name="highlighted"/>, when given, hears
    /// the cursor's new row after every move that changed it — the arrow, Home / End and page
    /// keys, a click on another shown row — never the opening row, Enter, ESC or a tab switch.
    /// <paramref name="stale"/> (2026-10-12, the user's ask: <c>/skills</c> › Offered › loaded keeping up with the skills a reply loads) makes
    /// the page a live one: when it fires before a pick, the read ends with no key lost and a <see cref="MenuPick.Refresh"/> comes back
    /// with the tab, sub-tab and cursor on show, for the host to build the page again and show it; the same tab keeps its viewport.
    /// </summary>
    public async Task<MenuPick?> PickAsync(MenuPage page, int cursor, CancellationToken cancellationToken, Action<int>? highlighted = null, CancellationToken stale = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.Nudges && page.Sides)
        {
            throw new ArgumentException("A page that nudges leaves Shift+Left/Right to the nudge; it cannot pin sides too.", nameof(page));
        }

        Require();
        ReadDry = false;
        using var pedal = page.Asks ? _pane.SuppressPedal() : null;
        if (_pane.Dismissed)
        {
            // A pane dismissed by a double-click off it: every host on the way up gets null without a draw, until the top one's Close clears it.
            return null;
        }

        if (_page is not null && _stash is null && !string.Equals(_page.Title, page.Title, StringComparison.Ordinal))
        {
            // A question or another page over a list (2026-11-20, the memory-remember review's #26): the list's viewport kept, given back when its
            // page comes back. Written only while empty, so a run of pages in between (→ edit's copy question, the editor's two pages) keeps the list's.
            _stash = (_page.Title, _page.Tab, _page.Sub, _first);
        }

        if (_page is null || _page.Tab != page.Tab || _page.Sub != page.Sub)
        {
            // Another tab (a host that moved on) starts at the top of its list; the same one re-shown keeps its viewport.
            _first = 0;
            _clickedRow = -1;
        }
        else if (!string.Equals(_page.Title, page.Title, StringComparison.Ordinal)
            || !string.Equals(_page.Filter, page.Filter, StringComparison.Ordinal))
        {
            // Other rows under the clicked index (2026-11-07, the code review: a filter typed after a click kept the heading hidden): the click
            // no longer holds them still. Not the rows' own text, nor their count (the second review): many hosts build them anew on every draw,
            // and a live row changing, or one added by another device, after a click mustn't bring a heading in under the pointer.
            _clickedRow = -1;
        }

        if (_stash is { } kept && string.Equals(kept.Title, page.Title, StringComparison.Ordinal) && kept.Tab == page.Tab && kept.Sub == page.Sub)
        {
            // The stashed page back (a tabbed host's remove question asked from another tab too): its viewport, the cursor kept in view by Viewport.
            _first = kept.First;
            _clickedRow = -1;
            _stash = null;
        }

        // The same page again after a refresh (2026-12-05): no open announced, the double-click kept.
        bool again = _open && _refreshed is { } last && string.Equals(last.Title, page.Title, StringComparison.Ordinal) && last.Tab == page.Tab && last.Sub == page.Sub;
        _refreshed = null;
        _page = page;
        _open = true;
        if (!again)
        {
            Opening?.Invoke(page.Title);
        }

        int count = page.Rows.Count;
        // On a heading or a gap (2026-10-03): the next stop down, else up.
        _cursor = count == 0 ? 0 : page.StopFrom(cursor, +1);
        _inputRows = 0;
        if (!again)
        {
            _clicks.Reset();
            _mouse?.Invoke(true);
        }

        Show();
        using var live = stale.CanBeCanceled ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stale) : null;
        try
        {
            while (true)
            {
                page = _page!;
                // A command chord (2026-10-01, the user's ask: as everywhere else) is done in place, ignored under a tool's
                // question, or every level backs out as on ESC and the screen runs it (KeySource.ReadPaneInputAsync).
                var input = await _keys.ReadPaneInputAsync(_pane, live?.Token ?? cancellationToken).ConfigureAwait(false);
                if (input is null && stale.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    // The page went stale (2026-10-12): the host shows it again, built afresh, where it stood.
                    _refreshed = (page.Title, page.Tab, page.Sub);
                    return new MenuPick(page.Tab, _cursor, Sub: page.Sub, Refresh: true);
                }

                if (input is InputEvent.Resize)
                {
                    if (page.Nudges || page.SizedRows)
                    {
                        // A nudging page's rows are sized to the list (2026-11-17, the admin-themes-render review's #114: the picker's bars):
                        // the host builds them again at the new width.
                        _refreshed = (page.Title, page.Tab, page.Sub);
                        return new MenuPick(page.Tab, _cursor, Sub: page.Sub, Refresh: true);
                    }

                    Show();   // laid out at the window's new size with no key (2026-11-02, review P7-3)
                    continue;
                }

                if (input is InputEvent.Click click)
                {
                    // A left click on a shown row is the arrow keys' move, a second on the same row
                    // within DoubleClick.Interval is Enter (2026-09-18), one on a tab's title the
                    // tab keys', one on the more row's ▲ or ▼ PgUp's or PgDn's (2026-10-14); the label, a gap in the strip, the status, a
                    // slot-less miss and a drag are nothing, and a right click is too but on a page with a filter, where it pastes the
                    // clipboard's text as Ctrl+V does (2026-10-14) — but two left clicks off the pane
                    // (the transcript, a rule, the hint row) within the interval dismiss every level.
                    if (click.Button != MouseButton.Left)
                    {
                        _clicks.Reset();
                        if (click.Button == MouseButton.Right && page.Filter is { } clipFilter && page.FilterCaret is int clipCaret && _clipboard?.Invoke() is { } clipAt
                            && MenuFilter.PastedAt(clipFilter, clipCaret, clipAt, page.FilterMaxLength) is { } clippedAt)
                        {
                            _status.Clear();
                            return new MenuPick(page.Tab, _cursor, Filter: clippedAt.Filter, Sub: page.Sub, FilterCaret: clippedAt.Caret);   // at the caret (2026-12-06)
                        }

                        if (click.Button == MouseButton.Right && page.FilterCaret is null && page.Filter is { } clipFilter2 && _clipboard?.Invoke() is { } clip
                            && MenuFilter.Pasted(clipFilter2, clip, page.FilterMaxLength) is { } clipped)
                        {
                            _status.Clear();
                            return new MenuPick(page.Tab, _cursor, Filter: clipped, Sub: page.Sub);
                        }

                        continue;
                    }

                    if (!_pane.TryHitOverlay(click.X, click.Y, out int at))
                    {
                        if (!_pane.TryHitOutside(click.X, click.Y))
                        {
                            _clicks.Reset();
                            continue;
                        }

                        if (_clicks.Second(_pane.OutsideKey(click.X, click.Y), click.At))
                        {
                            // The whole stack, not one level: the hosts above read ScreenPane.Dismissed.
                            // The click goes with it (later on 2026-09-21): the screen reads which
                            // toolbar glyph or hint-row part it was, and closes or switches panes.
                            _pane.Dismiss(click.X, click.Y);
                            return null;
                        }

                        continue;
                    }

                    if (_pane.TryHitClose(click.X, click.Y))
                    {
                        // The × at the corner is the ESC key (2026-09-18): nothing picked, one level back.
                        _clicks.Reset();
                        return null;
                    }

                    if (at < _stripRows)
                    {
                        // Any row of the strip (2026-09-27): a strip wider than the window takes more than one. The second strip's rows
                        // (2026-10-10) are the last ones, a click there the shown tab's sub-tab.
                        _clicks.Reset();
                        int main = _stripRows - _subRows;
                        if (at >= main && page.Tabs is { } held && held[page.Tab].SubTabs is { Count: > 0 } subs
                            && InfoPane.SubTabAt(StripLabel(page, Width), Titles(subs), Width, click.X, at - main, SubBadges(StripLabel(page, Width), subs, Width)) is int sub && sub != page.Sub)
                        {
                            count = SwitchTab(page, held, page.Tab, sub);
                        }
                        else if (at < main && page.Tabs is { } buttoned && page.TabButtons && page.Buttons is { Count: > 0 } stripButtons
                            && InfoPane.TabAt(page.Title, [.. StripTabTitles(page, buttoned), .. Titles(stripButtons)], Width, click.X, at, StripBadges(page, Width), StripRowStarts(page, buttoned, stripButtons)) is int struck)
                        {
                            // A tabbed page with buttons (2026-10-15): a tab's title switches, a button's presses it. A lone tab left off the
                            // strip (HideLoneTab, 2026-12-06) puts the buttons first.
                            int tabsShown = StripTabTitles(page, buttoned).Count;
                            if (struck >= tabsShown)
                            {
                                _status.Clear();
                                return new MenuPick(page.Tab, _cursor, Button: struck - tabsShown, Sub: page.Sub);
                            }

                            if (struck != page.Tab)
                            {
                                count = SwitchTab(page, buttoned, struck);
                            }
                        }
                        else if (at < main && page.Tabs is { Count: > 1 } strip && InfoPane.TabAt(page.Title, Titles(strip), Width, click.X, at, StripBadges(page, Width)) is int hit && hit != page.Tab)
                        {
                            // A click on a group's title opens its first tab (2026-12-13, the user's ask); the keys keep the group's (StepLeaf).
                            count = SwitchTab(page, strip, hit, sub: 0);
                        }
                        else if (page.Tabs is null && page.ButtonsAt is null && page.Buttons is { Count: > 0 } buttons && InfoPane.TabAt(page.Title, Titles(buttons), Width, click.X, at) is int button)
                        {
                            _status.Clear();
                            return new MenuPick(page.Tab, _cursor, Button: button, Sub: page.Sub);
                        }
                    }
                    else if (at >= _stripRows && at < _stripRows + _captionRows && at - _stripRows < _captionLayout.Count
                        && _captionLayout[at - _stripRows] is { Buttons: { } legend } legendRow)
                    {
                        // A legend's button (2026-12-06, MenuPage.CaptionButtons): the caption is drawn right under the strip from column 0, one
                        // row a line, so the click's row is the drawn row's; a press comes back past the title's buttons.
                        if (_pane.DropsStaleClick(click, at, _clicks))
                        {
                            continue;
                        }

                        _clicks.Reset();
                        if (InfoPane.ButtonRowAt(Titles(legend), click.X) is int legendPress)
                        {
                            _status.Clear();
                            return new MenuPick(page.Tab, _cursor, Button: (page.Buttons?.Count ?? 0) + legendRow.FirstButton + legendPress, Sub: page.Sub);
                        }
                    }
                    else if (page.CaptionClear && _clearRow >= 0 && at - _stripRows == _clearRow && at - _stripRows < _captionRows
                        && click.X >= _clearColumn - 1 && click.X <= _clearColumn + 1 && page.Filter is { Length: > 0 })
                    {
                        // The search row's ✕ (2026-12-10, MenuPage.CaptionClear): the filter cleared, as Esc's first press clears it.
                        if (_pane.DropsStaleClick(click, at, _clicks))
                        {
                            continue;
                        }

                        _clicks.Reset();
                        _status.Clear();
                        return new MenuPick(page.Tab, _cursor, Filter: "", Sub: page.Sub);
                    }
                    else if (at >= _stripRows && at < _stripRows + _captionRows && at - _stripRows < _captionLayout.Count
                        && _captionLayout[at - _stripRows] is { LinkStart: >= 0 } linkRow && page.CaptionLink is { } captionLink)
                    {
                        // A caption link (2026-12-06, MenuPage.CaptionLink: /hf's "sorted by …"): its cells press its button; the rest of the row is nothing.
                        if (_pane.DropsStaleClick(click, at, _clicks))
                        {
                            continue;
                        }

                        _clicks.Reset();
                        if (OnLink(linkRow, captionLink.Text, click.X))
                        {
                            _status.Clear();
                            return new MenuPick(page.Tab, _cursor, Button: captionLink.Button, Sub: page.Sub);
                        }
                    }
                    else if (_sideWidth > 0 && click.X >= _listWidth)
                    {
                        // The side column (2026-10-02): it shows, and picks nothing but by a double-click where the page says (2026-12-20, SideHit).
                        if (page.SideHit?.Invoke(click.X - _listWidth - SideGap, at - _stripRows - _sideTop) != true)
                        {
                            _clicks.Reset();
                            continue;
                        }

                        if (_pane.DropsStaleClick(click, at, _clicks))   // aimed at another row's picture: dropped, and the pair with it
                        {
                            continue;
                        }

                        if (_clicks.Second(SideRow, click.At))
                        {
                            _status.Clear();
                            return new MenuPick(page.Tab, _cursor, Sub: page.Sub, OnSide: true);
                        }
                    }
                    else if (_moreShown && count > 0 && at - Header == _shown)
                    {
                        // The more row (2026-10-14, the user's ask): its ▲ a page up, its ▼ (or the count after it) a page down, as the keys.
                        _clicks.Reset();
                        var (moreFirst, moreShown, moreCount) = page.Grid is not null ? MenuGrid.CellSpan(_lines, _first, _shown) : (_first - _pinned, _shown - _pinned, count - _pinned);
                        if (MoreStep(click.X, NoPointer, moreFirst, moreShown, moreCount) is int dir)
                        {
                            MoveTo(PagedFrom(page, _cursor, dir));
                        }
                    }
                    else if (page.Grid is null && page.ButtonsAt is int buttonsRow && page.Buttons is { Count: > 0 } rowButtons
                        && at - Header is int viewRow && viewRow >= 0 && viewRow < _shown && RowAt(viewRow) - buttonsRow is int buttonLine
                        && buttonLine >= 0 && buttonLine < ButtonRows(rowButtons).Count)
                    {
                        // The buttons' own row (2026-12-06, MenuPage.ButtonsAt): one click presses the button under it, as the title's did; a
                        // click between two is a miss. Its own branch: the row is no stop, so the rows' branch below would miss it.
                        if (_pane.DropsStaleClick(click, at, _clicks))   // aimed at the rows before a change: dropped, and the pair with it
                        {
                            continue;
                        }

                        _clicks.Reset();
                        // Row k of the buttons (MenuButton.RowStart, 2026-12-09): a hit among that row's titles, its index in the whole list.
                        var (rowFirst, rowOwn) = ButtonRows(rowButtons)[buttonLine];
                        if (InfoPane.ButtonRowAt(Titles(rowOwn), click.X - TextCells.Width(ButtonRowLead)) is int rowPress)
                        {
                            _status.Clear();
                            return new MenuPick(page.Tab, _cursor, Button: rowFirst + rowPress, Sub: page.Sub);
                        }
                    }
                    else if (page.Grid is { } grid)
                    {
                        // A grid (2026-10-10): the line under the click, the cell under its column; a heading, a gap or past
                        // the line's end is a miss.
                        if (at - Header is int g && g >= 0 && g < _shown && _first + g < _lines.Count
                            && grid.CellAt(_lines[_first + g], click.X) is int cell && page.IsStop(cell))
                        {
                            if (_pane.DropsStaleClick(click, at, _clicks))   // aimed at the rows before a change: dropped, and the pair with it
                            {
                                continue;
                            }

                            MoveTo(cell, clicked: true);
                            if (_clicks.Second(cell, click.At))
                            {
                                _status.Clear();
                                return new MenuPick(page.Tab, _cursor, Sub: page.Sub);
                            }
                        }
                        else
                        {
                            _clicks.Reset();
                        }
                    }
                    else if (at - Header is int i && i >= 0 && i < _shown && page.IsStop(RowAt(i)))
                    {
                        // A heading or a gap (2026-10-03) is no row to land on: the else below, as a miss.
                        if (_pane.DropsStaleClick(click, at, _clicks))   // aimed at the rows before a change: dropped, and the pair with it
                        {
                            continue;
                        }

                        int hitRow = RowAt(i);
                        MoveTo(hitRow, clicked: true);
                        if (count > 0 && _clicks.Second(hitRow, click.At))
                        {
                            _status.Clear();
                            return new MenuPick(page.Tab, _cursor, Sub: page.Sub);
                        }
                    }
                    else
                    {
                        _clicks.Reset();
                    }

                    continue;
                }

                if (input is InputEvent.Paste pasteAt && page.Filter is { } pasteAtFilter && page.FilterCaret is int pasteCaret
                    && MenuFilter.PastedAt(pasteAtFilter, pasteCaret, pasteAt.Text, page.FilterMaxLength) is { } pastedAt)
                {
                    // At the caret (2026-12-06, MenuPage.FilterCaret).
                    _clicks.Reset();
                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Filter: pastedAt.Filter, Sub: page.Sub, FilterCaret: pastedAt.Caret);
                }

                if (input is InputEvent.Paste paste && page.FilterCaret is null && page.Filter is { } pasteFilter && MenuFilter.Pasted(pasteFilter, paste.Text, page.FilterMaxLength) is { } pasted)
                {
                    // Into the filter (2026-10-10, the avatar picker: an emoji from Windows' emoji panel or the clipboard is a search).
                    _clicks.Reset();
                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Filter: pasted, Sub: page.Sub);
                }

                if (input is InputEvent.Drag or InputEvent.Release or InputEvent.Paste)
                {
                    // A drag is the line's business (a jiggle between the two presses of a
                    // double-click keeps the pair, as does the release between them — an event
                    // since 2026-09-28), a paste has no slot to land in here.
                    continue;
                }

                // Anything but a click or a drag ends a pair: the next click is a first again.
                _clicks.Reset();
                if (input is InputEvent.Wheel wheel)
                {
                    if (_pane.TryHitOutside(wheel.X, wheel.Y))
                    {
                        // Off the pane (2026-09-26, the user's ask: scroll back through the chat while the plan's
                        // approval waits): the transcript scrolls as it does at the idle line and under a reply;
                        // the list keeps its cursor.
                        _pane.ScrollWheel(wheel.Notches);
                        continue;
                    }

                    // On the pane (or where the console cannot say): the arrow key's move — a row per
                    // notch, away from the user is up — that never wraps: the list's end is where the wheel stops.
                    if (count > 0 && page.Grid is not null)
                    {
                        // A grid (2026-10-10): a line a notch.
                        MoveTo(MenuGrid.Vertical(_lines, _cursor, -Math.Sign(wheel.Notches), wrap: false, Math.Abs(wheel.Notches)));
                    }
                    else if (count > 0)
                    {
                        MoveTo(page.StopFrom(Math.Clamp(_cursor - wheel.Notches, 0, count - 1), -Math.Sign(wheel.Notches)));
                    }

                    continue;
                }

                if (input is InputEvent.Key { Info: var escape } && Keys.IsCancel(escape) && page.Filter is { Length: > 0 })
                {
                    // A filter typed (2026-10-03): the first ESC clears it, the next backs out.
                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Filter: "", Sub: page.Sub);
                }

                if ((input as InputEvent.Key)?.Info is not { } k || Keys.IsCancel(k) || Keys.IsInterrupt(k))
                {
                    // ESC, and Ctrl+C the same (2026-09-17): nothing picked, the menu backs out.
                    return null;
                }

                if (k.Key == ConsoleKey.Enter)
                {
                    if (count == 0)
                    {
                        continue;
                    }

                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Sub: page.Sub);
                }

                if (page.Buttons is { Count: > 0 } named && NamedButton(page, named, k.Key, k.Modifiers) is int namedPress
                    && ((count > 0 && !page.Placeholder && page.IsStop(_cursor)) || named[namedPress].OnAnyPage))
                {
                    // A button's named key (2026-11-20, MenuButton.NamedKey: /theme's → edit), ahead of every other job the key has here. A held
                    // key's presses already queued go with it, so none reaches the next page (the editor's colour nudges, after →). The
                    // modifiers must match (2026-11-29, MenuButton.NamedModifiers): an unmodified named key as before, Shift+Del as Shift+Del.
                    var held = k;
                    while (_keys.TakeQueued(e => e is InputEvent.Key { Info: var q } && q.Key == held.Key && q.Modifiers == held.Modifiers) is not null)
                    {
                    }

                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Button: namedPress, Sub: page.Sub);
                }

                if (page.SpaceFlips && k.KeyChar == ' ')
                {
                    // The character, not ConsoleKey.Spacebar: a scripted key carries the one without the other.
                    if (count == 0)
                    {
                        continue;
                    }

                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Toggle: true, Sub: page.Sub);
                }

                if (count > 0 && MoveOf(k) is { } move && (page.Moves || (page.Removes && move == 0)))
                {
                    // An order the user changes (2026-10-12, the home bar's picker): the host moves or removes the row and shows the page again.
                    // A Removes page (2026-10-16) takes Delete alone.
                    _status.Clear();
                    return move == 0
                        ? new MenuPick(page.Tab, _cursor, Sub: page.Sub, Remove: true)
                        : new MenuPick(page.Tab, _cursor, Sub: page.Sub, Move: move);
                }

                if (page.Nudges && page.Tabs is null && count > 0 && NudgeOf(k) is { } nudge)
                {
                    // A value stepped (2026-11-16, /theme edit): a held arrow's queued presses summed, so the host redraws once.
                    while (_keys.TakeQueued(e => e is InputEvent.Key { Info: var q } && NudgeOf(q) is not null) is InputEvent.Key { Info: var more })
                    {
                        nudge += NudgeOf(more)!.Value;
                    }

                    if (nudge == 0)
                    {
                        continue;   // presses that cancel out (2026-11-17, #89): nothing to step, and a 0 would read as Enter
                    }

                    _status.Clear();   // as a pin does (#37)
                    return new MenuPick(page.Tab, _cursor, Sub: page.Sub, Nudge: nudge);
                }

                if (page.Sides && count > 0 && SideOf(k) is { } side)
                {
                    // Pinned left or right (2026-10-13; a tab's too since later that day, ahead of the tab step): the host moves the row
                    // to that group and shows the page again.
                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Sub: page.Sub, Side: side);
                }

                if (page.CaptionGhost is { Length: > 0 } && k.Key == ConsoleKey.Tab && (k.Modifiers & ConsoleModifiers.Shift) == 0)
                {
                    // The completion's Tab (2026-12-05, /hf): the host takes the ghost in, and a second Tab cycles. Shift+Tab still steps the tab.
                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Sub: page.Sub, Complete: true);
                }

                if (page.FilterCaret is int caretNow && page.Filter is { } caretText && k.Modifiers == 0 && k.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow)
                {
                    // The filter's caret (2026-12-06, MenuPage.FilterCaret: /hf's search): ←/→ move it a text element, ahead of the tab step.
                    int moved = MenuFilter.CaretStep(caretText, caretNow, k.Key == ConsoleKey.LeftArrow ? -1 : 1);
                    if (moved != caretNow)
                    {
                        return new MenuPick(page.Tab, _cursor, Sub: page.Sub, FilterCaret: moved);
                    }

                    continue;
                }

                // Tab and Shift+Tab step whole tabs, so on a page of one tab they would "switch" to the same tab, a needless TabShown and
                // redraw (2026-12-06, /hf's one tab): swallowed there; the arrows still walk its sub-tabs.
                if (page.Tabs is { Count: 1 } && page.Sub >= 0 && k.Key == ConsoleKey.Tab && InfoPane.TabStep(k) is not null)
                {
                    continue;
                }

                if (page.Tabs is { } tabs && (tabs.Count > 1 || page.Sub >= 0) && (page.Grid is null || k.Key == ConsoleKey.Tab) && InfoPane.TabStep(k) is int step)
                {
                    // The arrows walk every sub-tab, Tab and Shift+Tab whole tabs (2026-10-10); the same on a strip without sub-tabs.
                    var (tab, sub) = StepLeaf(tabs, page.Tab, step, whole: k.Key == ConsoleKey.Tab);
                    count = SwitchTab(page, tabs, tab, sub);
                    continue;
                }

                // One rule for every pane (2026-12-09, the user's call; a button's bare letter while nothing was typed and Shift+letter for a
                // filter from 2026-10-07/13 until then, so "r" refreshed where "redis" was meant): on a page that filters, a button answers
                // Alt+letter alone, whatever is typed, and every plain or shifted letter types. A page without a filter keeps the bare letter, and
                // answers Alt+letter too (2026-12-19: only when the key came with its character until then, which Windows may not send under Alt).
                if (page.Buttons is { Count: > 0 } altOffered && MenuFilter.AltChar(k) is char altKey
                    && KeyedButton(page, altOffered, altKey) is int altPressed)
                {
                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Button: altPressed, Sub: page.Sub);
                }

                if (page.Filter is { } caretFilter && page.FilterCaret is int caretAt
                    && MenuFilter.EditAt(caretFilter, caretAt, k, page.SpaceFlips, page.FilterMaxLength) is { } edited)
                {
                    // At the caret (2026-12-06, MenuPage.FilterCaret): the keys already waiting go in at it too, one rebuild for a fast typist.
                    while (_keys.TakeQueued(e => e is InputEvent.Key { Info: var q } && !Keys.IsCancel(q)
                        && MenuFilter.EditAt(edited.Filter, edited.Caret, q, page.SpaceFlips, page.FilterMaxLength) is not null) is InputEvent.Key { Info: var more })
                    {
                        edited = MenuFilter.EditAt(edited.Filter, edited.Caret, more, page.SpaceFlips, page.FilterMaxLength)!.Value;
                    }

                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Filter: edited.Filter, Sub: page.Sub, FilterCaret: edited.Caret);
                }

                if (page.FilterCaret is null && page.Filter is { } filter && MenuFilter.Edit(filter, k, page.SpaceFlips, page.FilterMaxLength) is { } typed)
                {
                    // Typed into the filter (2026-10-03): the keys already waiting go on it too, so a fast typist's word is one rebuild.
                    while (_keys.TakeQueued(e => e is InputEvent.Key { Info: var q } && !Keys.IsCancel(q) && MenuFilter.Edit(typed, q, page.SpaceFlips, page.FilterMaxLength) is not null) is InputEvent.Key { Info: var more })
                    {
                        typed = MenuFilter.Edit(typed, more, page.SpaceFlips, page.FilterMaxLength)!;
                    }

                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Filter: typed, Sub: page.Sub);
                }

                if (page.Filter is null && page.Buttons is { Count: > 0 } keyed && k.KeyChar is not '\0' && !char.IsControl(k.KeyChar)
                    && KeyedButton(page, keyed, k.KeyChar) is int pressed)
                {
                    _status.Clear();
                    return new MenuPick(page.Tab, _cursor, Button: pressed, Sub: page.Sub);
                }

                int next = _cursor;
                if (page.Hotkeys is { } hotkeys && k.KeyChar is not '\0' && !char.IsControl(k.KeyChar)
                    && hotkeys.TryGetValue(char.ToLowerInvariant(k.KeyChar), out int row) && row >= 0 && row < count)
                {
                    next = row;
                }
                else if (page.JumpNames is { } names && char.IsLetterOrDigit(k.KeyChar)
                    && TypeAhead.Next(Math.Min(count, names.Count), i => page.IsStop(i) ? names[i] : "", _cursor, k.KeyChar) is int jump && jump >= 0)
                {
                    next = jump;
                }

                if (page.Grid is not null && count > 0 && GridStep(page, _cursor, k) is int gridNext)
                {
                    // A grid (2026-10-10): a held arrow's queued presses walked as the list's are, drawn once.
                    next = gridNext;
                    while (_keys.TakeQueued(e => e is InputEvent.Key { Info: var q } && q.Modifiers == 0 && q.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.UpArrow or ConsoleKey.DownArrow) is InputEvent.Key { Info: var more })
                    {
                        next = GridStep(page, next, more) ?? next;
                    }

                    MoveTo(next);
                    continue;
                }

                switch (k.Key)
                {
                    // Each move lands on a stop (2026-10-03): past a heading and its gap, the way it was going. A held arrow's
                    // queued presses (later that day, the user's ask) are walked here too and drawn once, at the row they end on.
                    case ConsoleKey.DownArrow or ConsoleKey.UpArrow when count > 0:
                        next = page.StopFrom(_cursor + ArrowStep(k), ArrowStep(k), wrap: true);
                        while (_keys.TakeQueued(e => e is InputEvent.Key { Info: var q } && q.Modifiers == 0 && ArrowStep(q) != 0) is InputEvent.Key { Info: var more })
                        {
                            next = page.StopFrom(next + ArrowStep(more), ArrowStep(more), wrap: true);
                        }

                        break;
                    case ConsoleKey.DownArrow or ConsoleKey.UpArrow: next = 0; break;
                    case ConsoleKey.Home: next = page.StopFrom(0, +1); break;
                    case ConsoleKey.End: next = page.StopFrom(count - 1, -1); break;
                    case ConsoleKey.PageDown: next = PagedFrom(page, _cursor, +1); break;
                    case ConsoleKey.PageUp: next = PagedFrom(page, _cursor, -1); break;
                    case ConsoleKey.Backspace when page.BackspaceRow is { } none && none >= 0 && none < count: next = none; break;
                }

                MoveTo(next);
            }
        }
        catch (InvalidOperationException)
        {
            // No keyboard: the read ran dry.
            ReadDry = true;
            return null;
        }

        // The cursor onto another row: redrawn and reported; the same row is nothing. A key or the wheel may bring a section's heading in; a click leaves the rows where they are.
        void MoveTo(int next, bool clicked = false)
        {
            _clickedRow = clicked ? next : -1;
            if (next == _cursor)
            {
                return;
            }

            _cursor = next;
            Show();
            highlighted?.Invoke(_cursor);
        }
    }

    /// <summary>
    /// Shows <paramref name="page"/> with row <paramref name="highlighted"/> marked and the input
    /// row under it, then reads a line there through <paramref name="input"/>: pre-filled with
    /// <paramref name="initial"/>, one ESC cancels (the caller keeps the saved value), nothing it
    /// submits reaches the transcript. The pane stays open with the slot emptied.
    /// What it submits comes back trimmed at both ends, a masked value too (2026-12-14, the user's call): every pane that takes a typed
    /// string and stores it stores it trimmed, so a field added later can't forget to. Inner line breaks are kept; the callers' own trims stay.
    /// </summary>
    public async Task<InputResult> EditAsync(MenuPage page, int highlighted, InputLine input, string initial, bool allowEmpty, CancellationToken cancellationToken, bool mask = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(initial);
        var result = await InSlotAsync(page, highlighted, initial,
            () => input.ReadAsync(initial, remember: false, allowEmpty: allowEmpty, cancellationToken: cancellationToken, escapeCancels: true, mask: mask)).ConfigureAwait(false);
        return result is InputResult.Submitted submitted ? submitted with { Text = submitted.Text.Trim() } : result;
    }

    /// <summary>
    /// <see cref="EditAsync"/> for a whole message (2027-01-01, the user's ask: a queued message edited before it is sent): several lines, its pastes
    /// and pictures as their labels, and the answer as the chat line gives it, its tokens kept; null when it was left. <paramref name="initial"/> is
    /// in the token form (<see cref="SubmittedLine.Draft"/>). With <paramref name="noAttachments"/> a picture or PDF pasted or dropped there lands
    /// nowhere, and those words are the status.
    /// </summary>
    public async Task<SubmittedLine?> EditMessageAsync(MenuPage page, int highlighted, InputLine input, string initial, string? noAttachments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(initial);
        SubmittedLine? line = null;
        Action? refuse = noAttachments is null ? null : () =>
        {
            ClearStatus();
            Error(noAttachments);
            Show();
        };
        var result = await InSlotAsync(page, highlighted, input.Pastes.Display(initial),
            () => input.ReadAsync(initial, remember: false, cancellationToken: cancellationToken, escapeCancels: true, multiline: true,
                take: sent =>
                {
                    line = sent;   // noted, not taken: the read ends as ever
                    return false;
                },
                refuseAttachment: refuse)).ConfigureAwait(false);
        ClearStatus();   // a refusal is the edit's, not the list's
        return result is InputResult.Submitted ? line : null;
    }

    /// <summary>The page with the input row under it while <paramref name="read"/> runs there; <paramref name="shown"/> is what stands on the row at first.</summary>
    private async Task<InputResult> InSlotAsync(MenuPage page, int highlighted, string shown, Func<Task<InputResult>> read)
    {
        Require();
        _page = page;
        _open = true;
        Opening?.Invoke(page.Title);
        _cursor = page.Rows.Count == 0 ? 0 : Math.Clamp(highlighted, 0, page.Rows.Count - 1);
        // The slot's rows for the pre-filled value, so the list leaves room for them from the start.
        _inputRows = Math.Clamp(InputLayout.Wrap(shown, shown.Length, InputLine.AvailableCells(Width)).Rows.Count, 1, ScreenPane.MaxInputRows(Height));
        Show();
        try
        {
            return await read().ConfigureAwait(false);
        }
        finally
        {
            _inputRows = 0;
        }
    }

    /// <summary>
    /// Where a tab key goes from <paramref name="tab"/> (2026-10-10, <see cref="MenuTab.SubTabs"/>): by <paramref name="step"/> (±1) through
    /// every sub-tab and on to the next tab, wrapping — a tab with sub-tabs entered at its first going right, its last going left — or,
    /// <paramref name="whole"/> (Tab, Shift+Tab), to the next tab, the one it holds on show kept. Returns the tab and the sub-tab to
    /// show, null to keep the tab's own <see cref="MenuTab.Sub"/>. On a strip without sub-tabs both are the next tab. Pure.
    /// </summary>
    public static (int Tab, int? Sub) StepLeaf(IReadOnlyList<MenuTab> tabs, int tab, int step, bool whole)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        return StepLeaf([.. tabs.Select(t => t.SubTabs?.Count ?? 0)], [.. tabs.Select(t => t.Sub)], tab, step, whole);
    }

    /// <summary>
    /// <see cref="StepLeaf(IReadOnlyList{MenuTab}, int, int, bool)"/> over each tab's sub-tab count (0 for none) and the sub-tab it shows
    /// (2026-11-28: shared with the <see cref="InfoPane"/>'s sub-tabs, <c>/usage</c>' System). Pure.
    /// </summary>
    public static (int Tab, int? Sub) StepLeaf(IReadOnlyList<int> subCounts, IReadOnlyList<int> kept, int tab, int step, bool whole)
    {
        ArgumentNullException.ThrowIfNull(subCounts);
        ArgumentNullException.ThrowIfNull(kept);
        step = step < 0 ? -1 : 1;
        if (!whole && subCounts[tab] > 0 && Math.Clamp(kept[tab], 0, subCounts[tab] - 1) + step is var within && within >= 0 && within < subCounts[tab])
        {
            return (tab, within);
        }

        int next = (tab + step + subCounts.Count) % subCounts.Count;
        return !whole && subCounts[next] > 0 ? (next, step > 0 ? 0 : subCounts[next] - 1) : (next, null);
    }

    /// <summary>
    /// A switch to <paramref name="tab"/>: the other tab's rows, caption and hint (the page's hint
    /// when the tab has none), the cursor on the page's <see cref="MenuPage.TabCursors"/> row for
    /// it else the first, the status dropped (what the last action did belongs to the tab it ran on)
    /// and every other page setting kept. <paramref name="sub"/> (2026-10-10) is the sub-tab to show on a tab that holds them,
    /// kept on it for the next visit; null keeps the one it had. Returns the row count shown.
    /// </summary>
    private int SwitchTab(MenuPage page, IReadOnlyList<MenuTab> tabs, int tab, int? sub = null)
    {
        if (sub is int s && tabs[tab].SubTabs is { Count: > 0 } subs)
        {
            var held = tabs.ToArray();
            held[tab] = held[tab] with { Sub = Math.Clamp(s, 0, subs.Count - 1) };
            tabs = held;
        }

        // A `with`, never Tabbed() again: the hotkeys, the toggle and the cursors would go with a rebuild.
        var shown = tabs[tab].Shown;
        _page = page with { Tabs = tabs, Rows = shown.Rows, Tab = tab, Caption = shown.Caption, Hint = shown.Hint ?? page.BaseHint ?? page.Hint, Headings = shown.Headings, Notes = tabs.Any(t => t.Notes is not null) ? shown.Notes : page.Notes, HeadingStops = shown.HeadingStops, Filter = shown.Filter, Placeholder = shown.Placeholder, Marks = shown.Marks, Moves = shown.Moves, Removes = shown.Removes, Sides = shown.Sides };
        int count = _page.Rows.Count;
        _cursor = _page.StopFrom(shown.StartRow is int start && count > 0 ? Math.Min(start, count - 1) : page.TabCursors is { } cursors && tab < cursors.Count && count > 0 ? cursors[tab] : 0, +1);
        _first = 0;
        _clickedRow = -1;
        _status.Clear();
        Show();
        _page.TabShown?.Invoke(tab);
        return count;
    }

    /// <summary>
    /// What a key does on a <see cref="MenuPage.Moves"/> page (2026-10-12): Shift/Alt+↑ −1, Shift/Alt+↓ +1, Shift/Alt+Home
    /// <see cref="int.MinValue"/>, Shift/Alt+End <see cref="int.MaxValue"/>, Delete 0 (remove); null for any other key. Pure.
    /// </summary>
    public static int? MoveOf(ConsoleKeyInfo key)
    {
        bool held = (key.Modifiers & (ConsoleModifiers.Shift | ConsoleModifiers.Alt)) != 0 && (key.Modifiers & ConsoleModifiers.Control) == 0;
        return key.Key switch
        {
            ConsoleKey.UpArrow when held => -1,
            ConsoleKey.DownArrow when held => 1,
            ConsoleKey.Home when held => int.MinValue,
            ConsoleKey.End when held => int.MaxValue,
            ConsoleKey.Delete when key.Modifiers == 0 => 0,
            _ => null,
        };
    }

    /// <summary>
    /// What a key does on a <see cref="MenuPage.Nudges"/> page (2026-11-16): ← −1, → +1, Shift making them −5 and +5; Ctrl and Alt not held;
    /// null for any other key. Pure.
    /// </summary>
    public static int? NudgeOf(ConsoleKeyInfo key)
    {
        if ((key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt)) != 0)
        {
            return null;
        }

        int size = (key.Modifiers & ConsoleModifiers.Shift) != 0 ? 5 : 1;
        return key.Key switch
        {
            ConsoleKey.LeftArrow => -size,
            ConsoleKey.RightArrow => size,
            _ => null,
        };
    }

    /// <summary>
    /// The cells a row of the list has (2026-11-16, <c>/theme edit</c>'s color bars): the window's, less a <see cref="MenuPage.Side"/>
    /// column's and its gap when the page has one (<paramref name="side"/>, 2026-11-17, #130) and the window holds it, and the last column,
    /// never written.
    /// </summary>
    public int ListWidth(bool side)
    {
        int column = side ? SideWidth(Width) : 0;
        return column > 0 ? Width - 1 - column - SideGap : Width - 1;
    }

    /// <summary><paramref name="what"/> laid out for this pane at <paramref name="width"/> cells, one renderable a row: a <see cref="MenuPage.Side"/> column's lines made ahead (2026-12-19). Any thread.</summary>
    internal IReadOnlyList<IRenderable> Lines(IRenderable what, int width) =>
        [.. ScreenPane.RenderLines(what, _pane, width).Select(row => (IRenderable)new SegmentLines(row))];

    /// <summary>Whether the pane was dismissed by a double-click off it (<see cref="ScreenPane.Dismissed"/>, 2026-11-17, #75): every pick returns null until it closes.</summary>
    public bool Dismissed => _pane.Dismissed;

    /// <summary>
    /// What a key does on a <see cref="MenuPage.Sides"/> page (2026-10-13): Shift/Alt+← −1 (pin left), Shift/Alt+→ +1 (pin right),
    /// Ctrl not held; null for any other key. Pure.
    /// </summary>
    public static int? SideOf(ConsoleKeyInfo key)
    {
        bool held = (key.Modifiers & (ConsoleModifiers.Shift | ConsoleModifiers.Alt)) != 0 && (key.Modifiers & ConsoleModifiers.Control) == 0;
        return key.Key switch
        {
            ConsoleKey.LeftArrow when held => -1,
            ConsoleKey.RightArrow when held => 1,
            _ => null,
        };
    }

    private static List<string> Titles(IReadOnlyList<MenuTab> tabs) => tabs.Select(t => t.Title).ToList();

    private static List<string> Titles(IReadOnlyList<MenuButton> buttons) => buttons.Where(b => !b.Hidden).Select(b => b.Title).ToList();

    /// <summary>
    /// The drawn buttons in their rows (<see cref="MenuButton.RowStart"/>, 2026-12-09): each row's first index among the drawn ones and its buttons;
    /// one row when none starts a row. Pure.
    /// </summary>
    internal static List<(int First, List<MenuButton> Buttons)> ButtonRows(IReadOnlyList<MenuButton> buttons)
    {
        var shown = buttons.Where(b => !b.Hidden).ToList();
        var rows = new List<(int First, List<MenuButton> Buttons)>();
        for (int i = 0; i < shown.Count; i++)
        {
            if (rows.Count == 0 || (shown[i].RowStart && rows[^1].Buttons.Count > 0))
            {
                rows.Add((i, []));
            }

            rows[^1].Buttons.Add(shown[i]);
        }

        return rows;
    }

    /// <summary>The markup of row <paramref name="k"/> of the page's button rows (<see cref="ButtonRows"/>), or null past the last.</summary>
    private static string? ButtonRowMarkupAt(IReadOnlyList<MenuButton> buttons, int k) =>
        ButtonRows(buttons) is var rows && k >= 0 && k < rows.Count ? InfoPane.ButtonRowMarkup(Titles(rows[k].Buttons), Lit(rows[k].Buttons), Breaks(rows[k].Buttons)) : null;   // │ before a group (2026-12-10, the fit panes' one control row)

    private static List<string?> Badges(IReadOnlyList<MenuTab> tabs) => tabs.Select(t => t.Badge).ToList();

    /// <summary>
    /// The first strip's badges at <paramref name="width"/>, one per title of <see cref="FirstStrip"/>; null for none to draw. They go all together when
    /// only that keeps the strip on one row (2026-12-20, <c>/settings</c> on a 90-column window: a wrapped strip for the counts' sake); a strip that
    /// wraps without them keeps them. Buttons that start a row of their own count as that row. Everything that draws or measures the strip reads it
    /// here, so they agree. Pure.
    /// </summary>
    private static List<string?>? StripBadges(MenuPage page, int width)
    {
        if (page.Tabs is not { } tabs)
        {
            return null;
        }

        var badges = page.TabButtons && page.HideLoneTab && tabs.Count == 1 ? [] : Badges(tabs);
        if (badges.TrueForAll(string.IsNullOrEmpty))
        {
            return null;
        }

        var titles = FirstStrip(page);
        var starts = page.TabButtons && page.Buttons is { } buttons ? StripRowStarts(page, tabs, buttons) : null;
        int least = 1 + (starts?.Count ?? 0);
        return InfoPane.TabStripLayout(page.Title, titles, width, badges, starts).Rows > least && InfoPane.TabStripLayout(page.Title, titles, width, null, starts).Rows <= least ? null : badges;
    }

    /// <summary><see cref="StripBadges"/> for a second strip of <paramref name="subs"/> under the first one's <paramref name="label"/>. Pure.</summary>
    private static List<string?>? SubBadges(string label, IReadOnlyList<MenuTab> subs, int width)
    {
        var badges = Badges(subs);
        return badges.TrueForAll(string.IsNullOrEmpty)
            || (InfoPane.SubStripLayout(label, Titles(subs), width, badges).Rows > 1 && InfoPane.SubStripLayout(label, Titles(subs), width).Rows == 1) ? null : badges;
    }

    /// <summary>The indices of the tabs that are <see cref="MenuTab.Off"/> (2026-10-16): the strip draws their titles dim and italic.</summary>
    private static HashSet<int> Offs(IReadOnlyList<MenuTab> tabs) => Enumerable.Range(0, tabs.Count).Where(i => tabs[i].Off).ToHashSet();

    /// <summary>
    /// The indices (among the drawn ones, as <see cref="Titles(IReadOnlyList{MenuButton})"/> counts them) of the buttons that are <see cref="MenuButton.On"/>:
    /// the strip draws them highlighted (later on 2026-09-29). Counted over the shown ones since 2026-12-08 (review fix #53): a hidden button
    /// before a lit one shifted the highlight onto its neighbor.
    /// </summary>
    private static HashSet<int> Lit(IReadOnlyList<MenuButton> buttons)
    {
        var shown = buttons.Where(b => !b.Hidden).ToList();
        return Enumerable.Range(0, shown.Count).Where(i => shown[i].On).ToHashSet();
    }

    /// <summary>The indices (among the drawn ones) of the buttons that start a group (<see cref="MenuButton.GroupStart"/>, 2026-12-07): a legend row draws │ before them.</summary>
    private static HashSet<int> Breaks(IReadOnlyList<MenuButton> buttons)
    {
        var shown = buttons.Where(b => !b.Hidden).ToList();
        return Enumerable.Range(0, shown.Count).Where(i => shown[i].GroupStart).ToHashSet();
    }

    /// <summary>The tab titles a <see cref="MenuPage.TabButtons"/> strip draws: none for a lone tab under <see cref="MenuPage.HideLoneTab"/>.</summary>
    private static List<string> StripTabTitles(MenuPage page, IReadOnlyList<MenuTab> tabs) => page.HideLoneTab && tabs.Count == 1 ? [] : Titles(tabs);

    /// <summary>The titles of a <see cref="MenuPage.TabButtons"/> strip that start a row (2026-12-19, <see cref="MenuButton.RowStart"/>), counted after the tabs'; null for none.</summary>
    private static HashSet<int>? StripRowStarts(MenuPage page, IReadOnlyList<MenuTab> tabs, IReadOnlyList<MenuButton> buttons)
    {
        int lead = StripTabTitles(page, tabs).Count;
        var starts = buttons.Where(b => !b.Hidden).Select((b, i) => b.RowStart ? lead + i : -1).Where(i => i >= 0).ToHashSet();
        return starts.Count > 0 ? starts : null;
    }

    /// <summary>The tab a <see cref="MenuPage.TabButtons"/> strip underlines: the one on show, or −1 with a lone one left off (<see cref="MenuPage.HideLoneTab"/>).</summary>
    private static int StripTab(MenuPage page, IReadOnlyList<MenuTab> tabs) => page.HideLoneTab && tabs.Count == 1 ? -1 : page.Tab;

    /// <summary>
    /// The button <paramref name="key"/> presses on <paramref name="page"/>: on a one-list page or one with <see cref="MenuPage.TabButtons"/>
    /// any of them (a tabbed one's by its tab too), else only one tied to the tab on show (<see cref="MenuButton.Tab"/>). Null for none.
    /// </summary>
    private static int? KeyedButton(MenuPage page, IReadOnlyList<MenuButton> buttons, char key) =>
        ButtonFor(buttons, key, page.Tabs is null ? null : page.Tab, page.Tabs is null ? null : page.Sub) is int i && KeysOn(page, buttons[i]) ? i : null;

    /// <summary>The button <paramref name="key"/> presses as its <see cref="MenuButton.NamedKey"/> on <paramref name="page"/>, by <see cref="KeyedButton"/>'s rule. Null for none.</summary>
    // Backspace stands in for Delete only with no filter text typed (review #4, 2026-11-29): with some, it erases a character.
    private static int? NamedButton(MenuPage page, IReadOnlyList<MenuButton> buttons, ConsoleKey key, ConsoleModifiers modifiers) =>
        NamedButtonFor(buttons, key, page.Tabs is null ? null : page.Tab, modifiers, backspaceIsDelete: page.Filter is not { Length: > 0 }) is int i
            && KeysOn(page, buttons[i]) ? i : null;

    /// <summary>Whether <paramref name="button"/>'s keys work on <paramref name="page"/>: any on a one-list page or one with <see cref="MenuPage.TabButtons"/>, else only one tied to a tab.</summary>
    private static bool KeysOn(MenuPage page, MenuButton button) => page.Tabs is null || page.TabButtons || button.Tab is not null;

    /// <summary>
    /// The first button whose <see cref="MenuButton.NamedKey"/> is <paramref name="key"/> on tab <paramref name="tab"/>, a button tied to another
    /// tab passed over as <see cref="ButtonFor(IReadOnlyList{MenuButton}, char, int?)"/> does (2026-11-20); null <paramref name="tab"/> (a one-list
    /// page) passes none over. Null for none. Pure. <paramref name="modifiers"/> (2026-11-29) must be the button's
    /// <see cref="MenuButton.NamedModifiers"/> exactly, of Shift, Ctrl and Alt; a modified Delete is matched by Backspace with the same, unless
    /// <paramref name="backspaceIsDelete"/> is false (filter text typed: Backspace erases it, review #4).
    /// </summary>
    public static int? NamedButtonFor(IReadOnlyList<MenuButton> buttons, ConsoleKey key, int? tab, ConsoleModifiers modifiers = 0, bool backspaceIsDelete = true)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        const ConsoleModifiers chords = ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift;
        var typed = modifiers & chords;
        for (int i = 0; i < buttons.Count; i++)
        {
            var b = buttons[i];
            bool sameKey = b.NamedKey == key || (backspaceIsDelete && b.NamedKey == ConsoleKey.Delete && key == ConsoleKey.Backspace && b.NamedModifiers != 0);
            if (sameKey && b.NamedModifiers == typed && (tab is null || b.Tab is null || b.Tab == tab))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>
    /// <see cref="ButtonFor(IReadOnlyList{MenuButton}, char)"/> on tab <paramref name="tab"/> of a tabbed page: a button tied to another tab is
    /// passed over (2026-11-20). Null <paramref name="tab"/> (a one-list page) passes none over. Pure.
    /// </summary>
    public static int? ButtonFor(IReadOnlyList<MenuButton> buttons, char key, int? tab, int? sub = null)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        for (int i = 0; i < buttons.Count; i++)
        {
            // A button tied to a sub-tab (2026-12-02) answers only there; with no sub given (a plain tab), as before.
            if (buttons[i].Key is { } k && char.ToLowerInvariant(k) == char.ToLowerInvariant(key) && (tab is null || buttons[i].Tab is null || buttons[i].Tab == tab)
                && (tab is null || buttons[i].Tab is null || buttons[i].Sub is null || sub is null || buttons[i].Sub == sub))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>The index of the button whose key is <paramref name="key"/> (ignoring case), null for none. Pure.</summary>
    public static int? ButtonFor(IReadOnlyList<MenuButton> buttons, char key)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        for (int i = 0; i < buttons.Count; i++)
        {
            if (buttons[i].Key is { } k && char.ToLowerInvariant(k) == char.ToLowerInvariant(key))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>The hint row of an empty list's pane (<see cref="ShowEmptyAsync"/>). Pinned.</summary>
    public const string EmptyKeys = "Esc = close";

    /// <summary>
    /// An empty list's pane (2026-10-07, the user's call in the consistency pass: <c>/sessions</c>, <c>/queue</c>, <c>/process</c> and
    /// <c>/youtube list</c> printed a line and never opened, while <c>/memory</c> opened on one dim row): <paramref name="title"/> over
    /// <paramref name="line"/> dim, until ESC; Enter on the row does nothing. The pane closes as it ends.
    /// </summary>
    public async Task ShowEmptyAsync(string title, string line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(line);
        try
        {
            var page = new MenuPage(title, [Theme.DimMarkup(line)], EmptyKeys) { Placeholder = true };
            while (await PickAsync(page, 0, cancellationToken).ConfigureAwait(false) is not null)
            {
                // Enter on the one row: nothing to do; the page again.
            }
        }
        finally
        {
            Close();
        }
    }

    /// <summary>
    /// A MIDI button's Esc and commands set aside for a whole ask (2026-12-27, the last-10 review's #3 and #17): a <see cref="MenuPage.Question"/>'s own
    /// scope ends with its page, so a press while a note was typed or a View stood open answered the question behind it.
    /// </summary>
    public IDisposable SuppressPedal() => _pane.SuppressPedal();

    /// <summary>The overlay closed and the status forgotten; nothing when no visit is open.</summary>
    public void Close()
    {
        if (!_open)
        {
            return;
        }

        _open = false;
        _page = null;
        _refreshed = null;
        _stash = null;
        _status.Clear();
        _first = 0;
        _clickedRow = -1;
        _captionRows = 0;
        _statusRows = 1;
        _inputRows = 0;
        _pane.CloseOverlay();
        _mouse?.Invoke(false);
    }

    // ── INoticeSink ─────────────────────────────────────────────────────────

    public void Notice(string text) => Add(NoticeKind.Notice, text);

    public void Warning(string text) => Add(NoticeKind.Warning, text);

    public void Error(string text) => Add(NoticeKind.Error, text);

    /// <summary>The status lines forgotten (2026-10-02, the camera pane: its one status line replaced at each step); drawn at the next show.</summary>
    public void ClearStatus() => _status.Clear();

    private void Add(NoticeKind kind, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _status.Add((kind, text));
    }

    // ── Drawing ─────────────────────────────────────────────────────────────

    private void Require()
    {
        if (!Enabled)
        {
            throw new InvalidOperationException("The menu pane needs the bottom pane; show a prompt instead.");
        }
    }

    private int Width => Math.Max(1, _pane.Profile.Width);

    /// <summary>The window less the toolbar's row (<see cref="ScreenPane.LayoutHeight"/>, 2026-09-21): what the pane's caps are counted over.</summary>
    private int Height => _pane.Profile.Height > 0 ? _pane.LayoutHeight : DefaultHeight;

    /// <summary>
    /// The overlay rows above the first list row, as last drawn: the title (or the tab strip's rows), the caption's rows, then the status lines (a
    /// blank over and under them) or the one spacer. Measured by <see cref="Show"/> since 2026-11-07: <c>Overflow.Ellipsis</c> still word-wraps a sentence, so a status or a
    /// title wider than the window took a row more than a count of lines says, and every click picked the row below the one aimed at.
    /// </summary>
    private int Header => _stripRows + _captionRows + _statusRows;

    /// <summary>The title row of <paramref name="page"/>: the tab strip on a tabbed page, the title with its buttons, a bar before each (2026-09-21; the bars 2026-12-20), else the title alone. Pinned.</summary>
    public static string TopMarkup(MenuPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Tabs is { } withButtons && page.TabButtons && page.Buttons is { Count: > 0 } tabButtons
                ? InfoPane.TabStripMarkup(page.Title, StripTabTitles(page, withButtons), StripTab(page, withButtons), Titles(tabButtons), Lit(tabButtons), StripBadges(page, int.MaxValue))
            : page.Tabs is { } tabs ? InfoPane.TabStripMarkup(page.Title, Titles(tabs), page.Tab, Badges(tabs))
            : page.Buttons is { Count: > 0 } buttons && page.ButtonsAt is null ? InfoPane.TabStripMarkup(page.Title, [], -1, Titles(buttons), Lit(buttons))
            : TitleMarkup(page.Title);
    }

    /// <summary>
    /// <see cref="TopMarkup"/> laid out for <paramref name="width"/> columns: a tab or button strip wider
    /// than the window takes more rows, each later one lined up under the first title
    /// (<see cref="InfoPane.TabStripLayout"/>, 2026-09-27); the title alone is one row.
    /// </summary>
    public static IReadOnlyList<string> TopRows(MenuPage page, int width)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Tabs is { } withButtons && page.TabButtons && page.Buttons is { Count: > 0 } tabButtons
                ? InfoPane.TabStripRows(page.Title, StripTabTitles(page, withButtons), StripTab(page, withButtons), Titles(tabButtons), Lit(tabButtons), width, StripRowStarts(page, withButtons, tabButtons), StripBadges(page, width))
            : page.Tabs is { } tabs ? [.. InfoPane.TabStripRows(page.Title, Titles(tabs), page.Tab, width, StripBadges(page, width), Offs(tabs)), .. SubStripRows(page, width)]
            : page.Buttons is { Count: > 0 } buttons && page.ButtonsAt is null ? InfoPane.TabStripRows(page.Title, [], -1, Titles(buttons), Lit(buttons), width)
            : [TitleMarkup(page.Title)];
    }

    /// <summary>
    /// The second strip's rows under <paramref name="page"/>'s first (2026-10-10, <see cref="MenuTab.SubTabs"/>): none when the tab on show holds no
    /// sub-tabs, and none under <see cref="MenuPage.TabButtons"/>, whose strip <see cref="TopRows"/> draws without them (2026-12-06: counted here
    /// all the same, the row that isn't there took /hf's ⟳ refresh click as a sort's). Pure.
    /// </summary>
    public static IReadOnlyList<string> SubStripRows(MenuPage page, int width)
    {
        ArgumentNullException.ThrowIfNull(page);
        return !page.TabButtons && page.Tabs is { } tabs && page.Tab >= 0 && page.Tab < tabs.Count && tabs[page.Tab].SubTabs is { Count: > 0 } subs
            ? InfoPane.SubStripRows(StripLabel(page, width), Titles(subs), page.Sub, width, SubBadges(StripLabel(page, width), subs, width), Offs(subs))
            : [];
    }

    /// <summary>
    /// <paramref name="page"/>'s title as its strips show it at <paramref name="width"/> (2026-11-07, <see cref="InfoPane.StripLabel"/> over the first
    /// strip's titles): the second strip, its clicks and the tabs' height indent by it, so they take it from here, never cutting it again. Pure.
    /// </summary>
    public static string StripLabel(MenuPage page, int width)
    {
        ArgumentNullException.ThrowIfNull(page);
        var titles = FirstStrip(page);
        var rowStarts = page.TabButtons && page.Tabs is { } tabs && page.Buttons is { } buttons ? StripRowStarts(page, tabs, buttons) : null;
        return InfoPane.StripLabel(page.Title, titles, width, StripBadges(page, width), rowStarts);
    }

    /// <summary>The titles of <paramref name="page"/>'s first strip, as <see cref="TopRows"/> draws them (their badges are <see cref="StripBadges"/>'); none on a title alone.</summary>
    private static List<string> FirstStrip(MenuPage page)
    {
        if (page.Tabs is { } withButtons && page.TabButtons && page.Buttons is { Count: > 0 } tabButtons)
        {
            return [.. StripTabTitles(page, withButtons), .. Titles(tabButtons)];
        }

        if (page.Tabs is { } tabs)
        {
            return Titles(tabs);
        }

        return page.Buttons is { Count: > 0 } buttons && page.ButtonsAt is null ? Titles(buttons) : [];   // on a row of their own since 2026-12-06 (ButtonsAt)
    }

    /// <summary>
    /// The rows under the strip of <paramref name="page"/>'s tallest tab laid out for <paramref name="width"/> cells: its
    /// caption's rows (<see cref="CaptionRows"/>) and its list rows; 0 on a one-list page. What every tab of the page is
    /// padded to (2026-10-01, the user's ask), so the pane keeps its height as one tabs through it. A tab with sub-tabs
    /// (2026-10-10) counts its second strip's rows and its tallest sub-tab's, so arriving on it moves nothing either. The captions
    /// are counted to <paramref name="captionMaxRows"/>, what <see cref="MenuPage.CaptionGrows"/> lets them take (later on 2026-10-10). Pure.
    /// </summary>
    public static int TabBodyRows(MenuPage page, int width, int captionMaxRows = CaptionMaxRows)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.Tabs is not { } tabs)
        {
            return 0;
        }

        int tallest = 0;
        string label = StripLabel(page, width);   // the page's, whichever tab is on show: worked out once (2026-11-07, the second code review)
        foreach (var tab in tabs)
        {
            if (tab.SubTabs is { Count: > 0 } subs)
            {
                // No second strip under TabButtons (SubStripRows), so no rows for it either (2026-12-06).
                int strip = page.TabButtons ? 0 : InfoPane.SubStripLayout(label, Titles(subs), width, SubBadges(label, subs, width)).Rows;
                tallest = Math.Max(tallest, strip + subs.Max(s => Body(s)));
                continue;
            }

            tallest = Math.Max(tallest, Body(tab));
        }

        return tallest;

        // A grid tab (2026-10-10) is as tall as its lines. A page that keeps its caption's lines (2026-12-06, /hf: blank rows and a note of two
        // lines) is measured as CaptionLayout draws it, the note and its blank too, so its height doesn't jump between sorts.
        int Body(MenuTab tab) => (tab.Caption is { } text
                ? page.CaptionKeepLines ? CaptionLayout(page with { Caption = text }, width, captionMaxRows).Count : CaptionRows(text, width, captionMaxRows).Count
                : 0)
            + (page.Grid is { } grid ? MenuGrid.Lay(tab.Rows.Count, tab.Headings, r => tab.Rows[r].Length == 0, grid.Columns(width)).Count : tab.Rows.Count);
    }

    /// <summary>
    /// The page laid out for the window: the title or the tab strip, the caption, the status (or a spacer row), the rows in
    /// view, the more row, and on a tabbed page blank rows to its tallest tab's height (<see cref="TabBodyRows"/>,
    /// 2026-10-01, the user's ask: the pane jumped up and down as one tabbed through <c>/settings</c>) — under the list, so
    /// it stays under the strip and the hint row stays put. All of it within <c>Menus max height</c>
    /// (<see cref="ScreenPane.MenuContentRows"/>, the same day): a tab taller than the cap scrolls, the others fill it.
    /// <para>The status (2026-12-30, the user's ask: it touched the tabs over it and the first heading under it): one line that fits goes on the pane's
    /// upper rule (<see cref="ScreenPane.FitsRule"/>) and the spacer stays blank; a longer one, or several, take rows here with a blank over and under,
    /// which go first where the room is short.</para>
    /// </summary>
    private void Show()
    {
        var page = _page!;
        _sideWidth = page.Side is not null && page.Rows.Count > 0 ? SideWidth(Width) : 0;
        _sideTop = 0;
        _listWidth = _sideWidth > 0 ? Width - 1 - _sideWidth - SideGap : Width;
        var top = TopRows(page, Width);
        // A strip with titles is drawn one row per layout row (2026-11-07, the code review), its label cut to fit (StripLabel), so the clicks'
        // rows are the drawn ones; a title alone, or a strip whose buttons are all hidden, wraps, with nothing to misclick.
        bool titled = FirstStrip(page).Count > 0;
        var topLines = Drawn(top.Select(row => titled ? new FittedMarkup(row) : (IRenderable)new Markup(row).Overflow(Overflow.Ellipsis)).ToList(), sided: false);
        var onRule = _status.Count == 1 ? _pane.FitsRule(_status[0].Kind, _status[0].Text) : null;
        var statusLines = onRule is not null ? [] : Drawn(_status.Select(status => (IRenderable)new Markup(StatusMarkup(status.Kind, status.Text)).Overflow(Overflow.Ellipsis)).ToList(), _sideWidth > 0);
        _stripRows = topLines.Count;
        _statusRows = Math.Max(1, statusLines.Count);   // the spacer's row, or the status's own
        _subRows = SubStripRows(page, Width).Count;
        int footer = page.Footer is null ? 0 : FooterRuleRows + page.FooterSlabRows;
        int content = _pane.MenuContentRows(Height, _inputRows);
        // A question's caption (2026-10-10, CaptionGrows) takes what the room leaves over a few list rows, not three.
        int captionMax = page.CaptionGrows ? CaptionRoom(content, _stripRows, _statusRows, footer, page.Rows.Count) : CaptionMaxRows;
        // The caption's rows, a note over them dim (2026-11-20, CaptionLines); a legend's buttons in their rows (2026-12-06, CaptionButtons).
        var layout = CaptionLayout(page, _listWidth, captionMax);
        _captionLayout = layout;
        var caption = layout.Select(row => (row.Text, row.Dim)).ToList();
        // A blank row is a space: Rows adds a line break only after a child that rendered something.
        // The search row's ✕ (2026-12-10, MenuPage.CaptionClear): the caret's row, while the filter has text and the row leaves room for it and a blank.
        _clearRow = -1;
        _clearColumn = _listWidth - 2;
        if (page.CaptionClear && page.Filter is { Length: > 0 } && _listWidth > 4)
        {
            int at = layout.ToList().FindIndex(row => row.Buttons is null && !row.Rule && row.Text.Contains(GhostCaret, StringComparison.Ordinal));
            if (at >= 0 && TextCells.Width(layout[at].Text) <= _listWidth - 4)
            {
                _clearRow = at;
            }
        }

        // The completion's ghost (2026-12-05, /hf): dim after the caret on its one row, every other row as ever; short of the ✕ when it is drawn.
        var ghost = page.CaptionGhost is { Length: > 0 } offered ? GhostAt(caption, offered, _clearRow >= 0 ? _listWidth - 4 : _listWidth) : null;
        string ClearEnd(int at, string drawn) => at != _clearRow ? ""
            : new string(' ', Math.Max(0, _clearColumn - TextCells.Width(drawn))) + Theme.StyleMarkup(Theme.Hint, ScreenPane.ClearGlyph);
        var captionLines = Drawn(layout.Select((row, at) => row.Buttons is { } legend
            ? new FittedMarkup(InfoPane.ButtonRowMarkup(Titles(legend), Lit(legend), Breaks(legend)))
            : row.Rule
            ? new Markup(Theme.StyleMarkup(Theme.PaneRule, new string(ScreenPane.RuleGlyph, Math.Max(1, _listWidth)))).Overflow(Overflow.Crop)   // 2026-12-06
            : (IRenderable)new Markup(
                row.Text.Length == 0 ? " " : CaptionRowMarkup(row, page.CaptionLink?.Text, page.CaptionGoodMark, page.CaptionMeter) + (ghost is { } g && g.Row == at ? Theme.DimMarkup(g.Ghost) : "")
                    + ClearEnd(at, row.Text + (ghost is { } h && h.Row == at ? h.Ghost : "")),
                row.Dim ? Theme.DimText : Theme.Body).Overflow(Overflow.Ellipsis)).ToList(), _sideWidth > 0);
        _captionRows = captionLines.Count;
        // The blanks round the status's own rows (2026-12-30), where the band keeps its rows and the list CaptionKeepRows of its own.
        bool statusSpaced = statusLines.Count > 0
            && content - Header - 2 - (footer > 0 && HasBand(page) ? footer : 0) - (_inputRows > 0 ? 1 : 0) >= Math.Min(Math.Max(1, page.Rows.Count), CaptionKeepRows);
        if (statusSpaced)
        {
            statusLines = [new Text(" "), .. statusLines, new Text(" ")];
            _statusRows = statusLines.Count;
        }

        int header = Header;
        // The band gives way to the list on a short window (2026-11-24, the last-7 review's #55: a 5-row band on a 6-row pane left no list).
        int slab = page.Footer is null ? 0 : SlabRows(page, content, header);
        footer = page.Footer is null ? 0 : FooterRuleRows + slab;
        // A blank row over a typed edit's slot (2026-12-09, Item #2, the user's ask): the slot never sits flush under the band or the list, one
        // look in every menu pane; counted in the room, so the list gives up a row and the pane doesn't grow past its cap.
        bool slotGap = _inputRows > 0;
        // A tab none of whose rows has a text draws no band (2026-12-20): an empty slab says nothing. The list gets its rows, as padding where it
        // doesn't fill them, so a page of several tabs keeps its height; a filter typed keeps the band, or it would come and go with each letter.
        bool banded = footer > 0 && HasBand(page);
        int bandRoom = banded ? 0 : page.Tabs is { Count: > 1 } || page.Sub >= 0 ? footer : 0;
        if (!banded)
        {
            footer = 0;
            slab = 0;
        }

        int capacity = content - header - footer - (slotGap ? 1 : 0);
        bool more;
        if (page.Grid is { } grid)
        {
            // A grid (2026-10-10): the viewport counts lines; the cursor's line at the top of a section brings its heading too.
            _pinned = 0;   // a grid pins nothing
            _lines = MenuGrid.Lay(page.Rows.Count, page.Headings, r => page.Rows[r].Length == 0, grid.Columns(_listWidth));
            int line = MenuGrid.LineOf(_lines, _cursor);
            int leadLine = line;
            while (leadLine > 0 && !_lines[leadLine - 1].IsCells)
            {
                leadLine--;
            }

            if (_cursor != _clickedRow && leadLine < _first && line - leadLine < capacity - 1)
            {
                _first = leadLine;
            }

            (_first, _shown) = Viewport(_lines.Count, line, capacity, _first);
            more = _shown < _lines.Count;
        }
        else
        {
            _lines = [];
            // Pinned rows (2026-12-12): the window is the rows under them, its room the less by them; a room too short for them and three rows pins none.
            _pinned = page.PinnedRows > 0 && page.PinnedRows < page.Rows.Count && capacity >= page.PinnedRows + 3 ? page.PinnedRows : 0;
            int room = capacity - _pinned;
            int first = Math.Max(0, _first - _pinned);
            int cursorAt = Math.Max(0, _cursor - _pinned);
            if (_cursor != _clickedRow && Math.Max(_pinned, page.LeadRow(_cursor)) - _pinned is int lead && lead < first && cursorAt - lead < room - 1)
            {
                // The cursor at the top of a section (2026-10-03): its heading and gap come into view with it (never the pinned rows a second time).
                first = lead;
            }
            else if (_cursor != _clickedRow && page.TailRow(_cursor) - _pinned is int tail && tail > cursorAt && tail - cursorAt < room - 2
                && tail >= first + room - 1)
            {
                // The cursor on the last stop (2026-12-10): the notes under it, the catalog's legend, come into view with it.
                first = tail - (room - 1) + 1;
            }

            (first, _shown) = Viewport(page.Rows.Count - _pinned, cursorAt, room, first);
            more = _shown < page.Rows.Count - _pinned;
            _first = first + _pinned;
            _shown += _pinned;
        }
        _moreShown = more;
        // The second strip (2026-10-10) is drawn in the header but counts in the tab's body height: the padding is the less by it.
        int pad = Math.Min(TabBodyRows(page, Width, captionMax) - _subRows + bandRoom, _captionRows + Math.Max(0, capacity))
            - (_captionRows + _shown + (more ? 1 : 0));
        if (_sideWidth > 0)
        {
            // The side column's rows under the title, at least SideMinRows within the cap: a short list is padded to them. A page's own SideRows
            // (2026-11-24) counts the footer band, which sits outside body and room, so the band is taken off it.
            int body = header - _stripRows + _shown + (more ? 1 : 0) + Math.Max(0, pad);
            int room = header - _stripRows + Math.Max(0, capacity);
            int want = Math.Max(SideMinRows, page.SideRows - footer);
            pad = Math.Max(0, pad) + Math.Clamp(want - body, 0, Math.Max(0, room - body));
        }

        if (slotGap && pad > 0)
        {
            pad--;   // the blank over the slot, under the band, is one of the padding's rows when there are any
        }

        var lines = new List<IRenderable>(header + _shown + 1 + Math.Max(0, pad));
        lines.AddRange(topLines);
        lines.AddRange(captionLines);
        if (statusLines.Count == 0)
        {
            // A space, not an empty Text: Rows adds a line break only after a child that rendered something.
            lines.Add(new Text(" "));
        }
        else
        {
            lines.AddRange(statusLines);
        }

        // A heading with no row of its section in view under it is drawn blank at the bottom of a cut list (2026-12-20): it names rows nobody
        // sees yet. Its row keeps its place, so the viewport, the paging and the clicks are the same.
        int lastRow = more && (page.Grid is not null ? _first + _shown < _lines.Count : RowAt(_shown) < page.Rows.Count) ? LastRowInView(page) : _shown;
        for (int i = 0; i < _shown; i++)
        {
            int r = page.Grid is null ? RowAt(i) : _first + i;
            if (page.Grid is { } cells)
            {
                // A grid's line (2026-10-10): a heading's rule, a gap, or a run of cells, the cursor's highlighted.
                var line = _lines[r];
                lines.Add(line.Heading >= 0 ? i > lastRow ? new Text(" ") : new SectionRule(page.Rows[line.Heading])
                    : line.Gap ? new Text(" ")
                    : new FittedMarkup(cells.LineMarkup(line, page.Rows, _cursor, page.Marks)));
                continue;
            }

            // One line per row whatever its length (FittedMarkup, 2026-09-18): the viewport's count holds. A heading
            // (2026-10-03) is a rule to the list's edge with no pointer: the cursor never rests there.
            // A heading on the cursor (2026-11-29, a page with HeadingStops) draws the pointer over its rule's lead (2026-12-20; before it, the
            // label shifted two cells, until then).
            // The buttons' own row (2026-12-06, MenuPage.ButtonsAt) draws them where its text would be.
            bool onHeading = r == _cursor && page.HeadingStops;
            lines.Add(page.Headings is { } headings && headings.Contains(r)
                ? i > lastRow && !onHeading ? new Text(" ") : new SectionRule(page.Rows[r], onHeading)
                : page.ButtonsAt is int buttonsAt && page.Buttons is { Count: > 0 } rowButtons && ButtonRowMarkupAt(rowButtons, r - buttonsAt) is { } buttonRow
                    ? new FittedMarkup(ButtonRowLead + buttonRow)
                : Row(page.Rows[r], r == _cursor));
        }

        if (more && page.Grid is not null)
        {
            // Counted in cells, the grid's rows (2026-10-10).
            var (before, inView, total) = MenuGrid.CellSpan(_lines, _first, _shown);
            lines.Add(new Markup(Theme.DimMarkup(NoPointer + MoreHint(before, inView, total))));
        }
        else if (more)
        {
            lines.Add(new Markup(Theme.DimMarkup(NoPointer + MoreHint(_first - _pinned, _shown - _pinned, page.Rows.Count - _pinned))));   // the scrolled rows alone (2026-12-12)
        }

        for (int i = 0; i < pad; i++)
        {
            // A space, as the spacer: an empty Text would collapse. A click here lands on no row and does nothing.
            lines.Add(new Text(" "));
        }

        if (banded)
        {
            // The cursor's row described under the list (2026-10-04), its rows kept; a click there lands on no row. Since 2026-10-05 a rule over
            // it and the text on a slab to the list's edge, a row with nothing to say too, so the shape holds as the cursor moves. Since
            // 2026-12-20 (the user's pick) the padding to the tallest tab goes over it, so it keeps its place from tab to tab.
            var text = page.Rows.Count > 0 ? FooterFor(page, _cursor) : null;
            var rows = text is null ? [] : FooterLines(text, BandTextWidth(_listWidth), slab);
            lines.Add(new Markup(Theme.StyleMarkup(Theme.PaneRule, new string(ScreenPane.RuleGlyph, Math.Max(1, _listWidth)))).Overflow(Overflow.Crop));
            for (int i = 0; i < slab; i++)
            {
                lines.Add(new Markup(FooterSlabMarkup(i < rows.Count ? rows[i] : "", _listWidth)).Overflow(Overflow.Ellipsis));
            }
        }

        if (slotGap)
        {
            lines.Add(new Text(" "));   // the blank over the slot (2026-12-09)
        }

        if (_sideWidth > 0)
        {
            // Under the title, each row is the list's part, the gap and the side's line (2026-10-02); the title row keeps
            // the window's width, so the × keeps its corner. Under SideAtList (2026-12-20) the column's lines start at the list's first row.
            int rows = lines.Count - topLines.Count;
            _sideTop = page.SideAtList ? Math.Min(_captionRows + _statusRows, rows) : 0;
            var side = page.Side!(_cursor, _sideWidth, rows - _sideTop);
            for (int i = 0; i < rows; i++)
            {
                int at = i - _sideTop;
                lines[topLines.Count + i] = new SideBySide(lines[topLines.Count + i], _listWidth, SideGap, at >= 0 && at < side.Count ? side[at] : null, _sideWidth);
            }
        }

        // No targets under an edit (2026-11-07, the code review): the rows take no click while the input slot is open, so none lights up.
        _pane.ShowOverlay(new Rows(lines), page.HintAt?.Invoke(_cursor) ?? page.Hint, input: _inputRows > 0, close: true, aim: _inputRows > 0 ? null : Aim(page, header), message: onRule);
    }

    /// <summary>
    /// <paramref name="lines"/> as drawn, one entry per row, so the count is the rows they take. Rendered here once, across the window, and drawn
    /// as rendered (2026-11-07, the code review: they were rendered once to count and again to draw). Under a side column (<paramref name="sided"/>),
    /// across the list's width: they wrap there as they do elsewhere (2026-11-20, the memory-remember review's #40: one row each until then, cut
    /// at the list's width), the side column's page drawing each row beside its line.
    /// </summary>
    private List<IRenderable> Drawn(List<IRenderable> lines, bool sided) =>
        lines.Count == 0 ? lines : [.. ScreenPane.RenderLines(new Rows(lines), _pane, sided ? _listWidth : Width).Select(row => (IRenderable)new SegmentLines(row))];

    /// <summary>
    /// What this draw has on show (2026-11-07): the list's rows across the list's width, so never the side column, or a grid's cells across
    /// their own columns, each with the text the host gave. Headings and gaps are no target.
    /// </summary>
    private OverlayAim Aim(MenuPage page, int header)
    {
        var targets = new List<OverlayTarget>(_shown);
        for (int i = 0; i < _shown; i++)
        {
            int r = page.Grid is null ? RowAt(i) : _first + i;
            if (page.Grid is { } grid)
            {
                var line = _lines[r];
                for (int c = 0; line.IsCells && c < line.Count; c++)
                {
                    int cell = line.First + c;
                    int first = TextCells.Width(NoPointer) + c * grid.CellWidth;
                    if (page.IsStop(cell))
                    {
                        targets.Add(new OverlayTarget(header + i, first, first + grid.CellWidth - 1, page.Rows[cell], cell == _cursor));
                    }
                }
            }
            else if (page.IsStop(r) && !IsPlaceholder(page, r))
            {
                targets.Add(new OverlayTarget(header + i, 0, _listWidth - 1, page.Rows[r], r == _cursor));
            }
        }

        return new OverlayAim(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{page.Title}\n{page.Tab}\n{page.Sub}\n{header}"), targets);
    }

    /// <summary>
    /// Whether <paramref name="row"/> stands in for rows the page doesn't have (2026-11-07, the code review: they lit up under the pointer): every
    /// row of a page its host marks <see cref="MenuPage.Placeholder"/> (an empty list's line; the second review: no longer guessed from the row
    /// being all dim), or the filter's no-match row (<see cref="MenuFilter.NoMatchRow"/>, <see cref="MenuFilter.NoMatchNameRow"/>), under other
    /// rows too. A dim row is otherwise a real one: <c>/mcp</c> draws a tool that's off all dim, <c>/process</c> an ended process. Pure.
    /// </summary>
    private static bool IsPlaceholder(MenuPage page, int row) =>
        page.Placeholder
        || (page.Filter is { Length: > 0 } filter
            && (string.Equals(page.Rows[row], MenuFilter.NoMatchRow(filter), StringComparison.Ordinal)
                || string.Equals(page.Rows[row], MenuFilter.NoMatchNameRow(filter), StringComparison.Ordinal)));

    /// <summary>
    /// Whether the band is drawn on the tab on show (2026-12-20): a row of it has a text, or a filter is typed. The cursor's row is asked first,
    /// so a page whose rows all have one asks one.
    /// </summary>
    private bool HasBand(MenuPage page)
    {
        if (page.Filter is { Length: > 0 })
        {
            return true;
        }

        bool Says(int r) => r >= 0 && r < page.Rows.Count && page.IsStop(r) && FooterFor(page, r) is { } said
            && (said.Text.Length > 0 || said.Layout is not null || said.First is not null || said.Lead is not null || said.Last is not null);
        return Says(_cursor) || Enumerable.Range(0, page.Rows.Count).Any(Says);
    }

    /// <summary>The last view row that holds a row of the list, neither a heading nor a gap; −1 when the view holds none.</summary>
    private int LastRowInView(MenuPage page)
    {
        for (int i = _shown - 1; i >= 0; i--)
        {
            if (page.Grid is not null ? _lines[_first + i].IsCells : page.Rows[RowAt(i)].Length > 0 && page.Headings?.Contains(RowAt(i)) != true)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>What the band says for <paramref name="row"/>: the shown tab's own footer (2026-10-10, <see cref="MenuTab.Footer"/>), else the page's.</summary>
    private static MenuFooter? FooterFor(MenuPage page, int row) =>
        page.Tabs is { } tabs && page.Tab >= 0 && page.Tab < tabs.Count && tabs[page.Tab].Shown.Footer is { } own ? own(row) : page.Footer?.Invoke(page.Tab, row);

    /// <summary>
    /// One footer row on its slab (2026-10-05): <see cref="NoPointer"/> and <paramref name="text"/> (already cut to the width by
    /// <see cref="FooterLines"/>) padded with blanks to <paramref name="width"/> cells, all in <see cref="Theme.MenuFooter"/>. Pure.
    /// </summary>
    public static string FooterSlabMarkup(string text, int width)
    {
        ArgumentNullException.ThrowIfNull(text);
        string row = NoPointer + text;
        return Theme.StyleMarkup(Theme.MenuFooter, row + new string(' ', Math.Max(0, width - TextCells.Width(row))));
    }

    /// <summary>
    /// One overlay row with a <see cref="MenuPage.Side"/> column (2026-10-02): <paramref name="left"/>'s first row cut to
    /// <paramref name="leftWidth"/> and padded to it, <paramref name="gap"/> blanks, then <paramref name="right"/>'s first row
    /// cut to <paramref name="rightWidth"/>.
    /// </summary>
    private sealed class SideBySide(IRenderable left, int leftWidth, int gap, IRenderable? right, int rightWidth) : IRenderable
    {
        public Measurement Measure(RenderOptions options, int maxWidth) => new(Math.Min(maxWidth, leftWidth + gap + rightWidth), maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
        {
            // Measured as FittedMarkup measures (2026-11-07): a glyph Spectre counts short must not push the side column past the edge.
            var row = FittedMarkup.Fit(FirstRow(left, options, leftWidth), leftWidth);
            int cells = FittedMarkup.RowCells(row);
            if (right is not null)
            {
                row.Add(new Segment(new string(' ', Math.Max(0, leftWidth - cells) + gap)));
                row.AddRange(FittedMarkup.Fit(FirstRow(right, options, rightWidth), rightWidth));
            }

            return row;
        }

        private static List<Segment> FirstRow(IRenderable renderable, RenderOptions options, int width)
        {
            var lines = Segment.SplitLines(renderable.Render(options, width), width);
            return lines.Count > 0 ? [.. lines[0]] : [];
        }
    }
}

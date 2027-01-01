using NeonSidekick.Diagnostics;
using NeonSidekick.UI.Markdown;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>
/// The pane's spinner as <see cref="ScreenPane.BusyNow"/> reads it (2026-10-15): the label the busy row shows, the time since the spinner started
/// and since its label last changed, and the two starts as timestamps (stable while nothing changes, so a reader can tell a new step from a tick).
/// </summary>
public readonly record struct BusyReading(string Label, TimeSpan Elapsed, TimeSpan Step, long Since, long StageSince);

/// <summary>
/// The screen's bottom rows: a rule, the input rows, a second rule and a hint line, kept on the last
/// rows of the window while the transcript flows above them — the Claude Code shape. An <see cref="IAnsiConsole"/>
/// the chat screen writes through: every write is a <em>flow</em> write (the transcript), and the
/// pane lifts itself out of the way first, writes, and redraws itself below.
///
/// <para>The screen runs in the terminal's <em>alternate buffer</em> (<see cref="Open"/> enters it,
/// <see cref="Close"/> leaves it: the shell's screen and scrollback come back untouched). Spectre
/// has no layout manager, no fixed region and no resize event, so the drawing is done the way Ink
/// does it: the transcript is ordinary scrolling output; the pane is drawn under it with
/// <em>padding rows</em> in between while the transcript is shorter than the window; before a flow
/// write the cursor moves back up over the pane and the padding and erases to the end of the
/// screen; after it the pane is drawn again. Once the transcript reaches the pane the padding is
/// zero and the buffer scrolls at its last row exactly as the main one did. Every compound step is
/// wrapped in synchronized output (DEC 2026, honoured by Windows Terminal, ignored elsewhere) with
/// the cursor hidden, so a redraw per streamed token does not flicker.</para>
///
/// <para>The alternate buffer keeps no scrollback, so the pane keeps its own: every flow write is
/// retained in a <see cref="Scrollback"/> (the one place is <c>Track</c>), and <see cref="ScrollPage"/>
/// (PgUp/PgDn on the input line, and the key watcher during a turn) paints a window of it in the
/// transcript region while the pane stays on the last rows — <see cref="Scrolled"/>, the rows-below
/// count on a row of its own over the upper rule (<see cref="ScrolledRow"/>; on the hint row until 2026-10-01), the anchor a store row so rows arriving below never
/// move what is read. Flow writes meanwhile go to the store alone. Paging back to the bottom,
/// Ctrl+End (<see cref="ScrollToEnd"/>, 2026-09-17), a resize (the buffer is not reflowed by the
/// terminal), a sent line and a pane that shrinks after flow rows went off the top (a tall menu
/// closed, 2026-10-09) write the store's tail back as the flow and draw the pane as before.
/// The wheel scrolls it too, <see cref="WheelRows"/> a notch (<see cref="ScrollWheel"/>).</para>
///
/// <para>Where the transcript ends is <em>counted</em> from the segments Spectre emits (line breaks
/// and cell widths with the terminal's deferred-wrap rule: a row is left only when the next character
/// does not fit — the store wraps by the same rule) and <em>corrected</em> from <see cref="ScreenGeometry"/>
/// on every redraw at the bottom when the console can say where its cursor is. Relative cursor moves
/// only: padding rows are empty and no input row ever fills the width.</para>
///
/// <para>The input area holds the whole draft, word-wrapped (<see cref="InputLayout"/>) over as many
/// rows as it needs up to <see cref="MaxInputRows"/>, the pane growing upward (and beyond the cap a
/// vertical viewport keeps the cursor's row on the screen); a key that keeps the row count rewrites
/// the rows in place, one that changes it lifts and draws the pane again. The pane remembers the
/// draft and lays it out afresh on every draw, so a resize re-wraps it.</para>
///
/// <para>An <em>overlay</em> (<see cref="ShowOverlay"/>, the info pane, the menus) takes the input rows' place:
/// the rules stay above and below it (the upper one keeps its title), its own hint under the lower rule, the pane grows upward to
/// fit and the cursor is hidden until <see cref="CloseOverlay"/>. The same lift and draw, with more rows.
/// An overlay <em>with an input slot</em> (a typed settings edit) keeps the input rows under its
/// content, the cursor on them, so the input line works there unchanged; what it submits stays
/// out of the flow.</para>
///
/// <para>Disabled (no geometry, or a console without menus) the pane is a pass-through: every
/// call degenerates to the plain write the screen made before the pane existed, which is what
/// the tests over <c>TestConsole</c> see unless they build a geometry. One lock serialises the
/// screen thread (flow writes, the input line), the key watcher's preview and the pane's own
/// tick (spinner frames, a size change, a changed hint).</para>
/// </summary>
public sealed partial class ScreenPane : IAnsiConsole, IDisposable
{
    /// <summary>Rule (the session's name at its right edge, <see cref="RuleTitle"/>), one input row, rule, hint: the pane at its smallest (a longer draft or an overlay adds rows).</summary>
    public const int PaneRows = 4;
    public const char RuleGlyph = '─';

    /// <summary>
    /// The close glyph at the right edge of an overlay's first row (2026-09-18): the ESC key under
    /// the mouse — a menu backs out one level, an info pane closes. Drawn for an overlay shown with
    /// <c>close</c> (until 2026-09-21 only while the <c>Mouse in menus</c> setting let the pane keep
    /// the mouse; the pane always does now), in column <c>Width − 2</c> — the last column left
    /// empty as the hint row leaves it. Pinned.
    /// </summary>
    public const string CloseGlyph = "×";

    /// <summary>
    /// The upper rule's fold button (2026-09-29, the user's glyph, in place of the ↘️ ↖️ pair of 2026-09-28): one click is
    /// Ctrl+O — everything unfolded when anything is folded, else everything folded (<see cref="ToggleToolGroups"/>). One
    /// cell, a plain arrow with no emoji selector, so it takes a space either side like the rule's title.
    /// </summary>
    public const string FoldGlyph = "⤡";
    public const string Category = "Screen";

    /// <summary>The tick that advances the spinner and polls the window size.</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);

    private static readonly ControlCode SyncBegin = new("\e[?2026h");
    private static readonly ControlCode SyncEnd = new("\e[?2026l");
    private static readonly ControlCode EraseDown = new("\e[J");
    private static readonly ControlCode EraseLineEnd = new("\e[K");
    // The alternate screen buffer (the shell's screen comes back on leaving it), with Windows
    // Terminal's alternate scroll mode off while it is up: on, a wheel notch there arrives as ↑/↓
    // key records — history on the line — and the wheel is the terminal's anyway.
    private static readonly ControlCode EnterAlternate = new("\e[?1049h\e[?1007l");
    private static readonly ControlCode LeaveAlternate = new("\e[?1007h\e[?1049l");
    // The terminal profile's default background back (OSC 111), written before the buffer is left when PageBackground set one.
    private static readonly ControlCode PageBackgroundReset = new(PageBackgroundResetSequence);
    // The profile's text and cursor colours back (OSC 110, 112), written before the background's when PageText set them.
    private static readonly ControlCode PageTextReset = new(PageTextResetSequence);

    private readonly IAnsiConsole _inner;
    private readonly ScreenGeometry? _geometry;
    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly ITimer? _timer;
    private readonly Scrollback _store = new();

    // The flow cursor: where the transcript's next character goes (screen rows, 0 = top).
    private int _row;
    private int _col;
    private bool _lineFull;
    private bool _drawn;
    private int _pad;
    private int _lastWidth;
    private int _lastHeight;

    // The size the transcript was last written at from the top (2026-10-29, the user's report: after a resize the banner and the
    // transcript stayed as the terminal left them while the pane came back clean): set where the screen is built afresh — the
    // constructor, Open, Clear and the tick's resize branch. The tick compares the window with this, not with _lastWidth/_lastHeight:
    // every Draw sets those, so a draw at the new size before the tick (a flow write, a reply's commit, a key that grows the input)
    // hid the change and the transcript was never rebuilt. _lastWidth/_lastHeight keep saying where the last draw put the pane.
    private int _builtWidth;
    private int _builtHeight;
    private bool _inAlternate;

    // The scroll: the store row at the top of the transcript region while the user has paged up,
    // −1 at the bottom (the live state, the flow on the screen). _drawnScrolled is the shape the
    // last Draw put on the screen (Lift steps up from it, like the drawn overlay). _blank: the
    // flow is not on the screen — a scrolled draw or a resize erased it — and the next draw at
    // the bottom writes the store's tail back first (RestoreFlow). _liveCount: the live block's
    // rows not yet committed, for the rows-below count while scrolled. Leaving the bottom takes a mark of the rows written so far and the
    // live rows (2026-11-01, new rows while scrolled up; an explicit MarkLeftBottomLocked since 2026-11-02, the review), so the scroll row
    // can count what came since (FreshRowsLocked).
    private int _top = -1;

    // The store's Scrollback.RowsWritten and the live block's unclipped rows when the view left the bottom (2026-11-01); a commit of live
    // rows moves what it took from the second to the first (2026-11-02), a dropped slot zeroes the second.
    private long _writtenMark;
    private int _liveMark;
    private int _liveMarkWidth;   // the width _liveMark counts at (2026-11-02, review P6-2)

    // A reply's start is owed (2026-11-02, the review: TranscriptRenderer.BeginAssistant's OweMessageStart): the live slot's first commit,
    // or the reply's first tool line or run, takes it; a notice never does. _startsHere: the write being stored starts a message.
    private bool _startOwed;
    private bool _startsHere;

    // The transcript's find while one is shown (2026-10-07, ShowFind): its text, and the store row and character of the match it
    // is on; null when none is. The scroll is then held on the store, even at its last window.
    private string? _find;
    private int _findRow = -1;
    private int _findStart = -1;
    private bool _drawnScrolled;
    private bool _blank = true;
    private int _liveCount;

    // Flow rows went off the screen's top since the flow was last written from the store (2026-10-09, the user's report: a
    // tall pane — /tools, /skills — pushed a short transcript off, and once it closed nothing brought it back: the store fit
    // the region, so PgUp and the wheel had nothing to scroll). Set where the terminal scrolls the flow (Count past the last
    // row, Draw's overflow); a draw at the bottom that leaves room over the pane then writes the store's tail back, as a
    // resize does. A flag, not a count against the store: a cursor report that corrects the row must not rewrite every tick.
    private bool _flowCut;

    // The live slot: the reply in progress (a ReplyBlock), laid out afresh on every draw between the
    // flow and the padding, its rows lifted with the pane's; repainted on the tick when dirty, never
    // per token. A block taller than the screen leaves over the pane commits its top rows into the
    // flow (written and tracked like any flow write) and _liveCommitted skips that many lines of the
    // next layout — the content is the whole document every time, the pane shows the tail. A code block
    // still streaming is the exception (2026-09-27): its label and last Code collapse count rows only,
    // none of it committed until its fence closes (ReplyLayout), as a thinking block streams.
    private IRenderable? _live;
    private int _liveRows;
    private int _liveCommitted;
    private bool _liveDirty;
    private int _batch;
    private int _modal;
    private bool _disposed;

    // The input area (enabled): the draft, and the rows drawn from it by the last draw. The drawn
    // fields (_shownRows, _inputRows, _cursorRow, _cursorCell) say where the terminal's cursor is
    // and are set only by Draw and the in-place rewrite; a lift steps up from them.
    private string _text = "";
    private int _cursor;
    private int _anchor = -1;
    private IReadOnlyList<(int Start, int Length)> _labels = Array.Empty<(int, int)>();
    private int _firstRow;
    private List<string> _shownRows = new() { "" };
    private List<int> _shownStarts = new() { 0 };
    private List<int> _shownNext = new() { 0 };
    private int _inputRows = 1;
    private int _cursorRow;
    private int _cursorCell;
    // The cells the last draw put on the first row for the placeholder (0 = none drawn): the
    // in-place rewrite blanks them like a draft's, so the first key takes the ghost text away.
    private int _shownGhostCells;
    private string _placeholder = "";
    // Whether the ghost may show at all (2026-12-14, Interface › Input ghost): off keeps the empty row clean.
    private Func<bool> _ghostShown = static () => true;
    // The ghost's rotating tail (2026-12-12, the user's ask): the commands after the lead, where this showing starts in them, how many it
    // drew, and whether the row shows the ghost now (both draw sites set it), so a showing advances the start once, never per redraw.
    private IReadOnlyList<string> _placeholderTail = [];
    private int _ghostStart = -1;
    private int _ghostDrawn;
    private bool _ghostShowing;

    // The single row of the disabled pane (drawn where the cursor is): the cells it used.
    private int _renderedCells;

    // The upper rule's title (the session's name, 2026-09-18) and the one last drawn, for the tick.
    private Func<string> _ruleTitle = static () => "";
    private string _drawnRuleTitle = "";

    // The rules' mark (2026-10-18, /mark) by name and the style last drawn, for the tick: set from the screen's task, read by the draw. The
    // name is resolved for the page at each frame (2026-11-17, the admin-themes-render review's #129), and the styles compared by value.
    private volatile string? _ruleMark;
    private Style? _drawnRuleMark;

    // The gradient rules' stops this frame (2026-11-01, Theme.RuleStops; null = flat): taken once at the top of Draw so the strip,
    // upper and lower rules agree when the menu flips the setting from its own thread mid-frame (plan review D57), and compared by
    // reference on the tick so a flip redraws the rules.
    private Color[]? _drawnRuleStops;

    // The upper rule's ⤡ (2026-09-28 as ↘️↖️, one glyph since 2026-09-29): whether the last draw put it there, and the column
    // it landed at (-1 = none drawn), for TryHitFoldButton and the tick.
    private bool _drawnFolds;
    private int _foldColumn = -1;

    // The upper rule's 🎞️ (2026-10-03; StripToggle, a toggle since 2026-11-25): the label the last draw put there (null = none),
    // and the column it landed at (-1 = none drawn), for TryHitStripToggle and the tick.
    private Func<string?> _stripToggle = static () => null;
    private string? _drawnStripToggle;
    private int _stripToggleColumn = -1;

    // The draft row's emoji button (2026-10-11, EmojiButton): whether the last layout made room for it (the wrap two cells
    // narrower) and so the draw put it at the first input row's end, for TryHitEmojiButton, the rewrites and the row moves.
    private Func<bool> _emojiButton = static () => false;
    private bool _emojiShown;
    private int _emojiColumn;   // the button's column at the layout that placed it (2026-11-02, review P7-8)

    // The draft row's clear button (2026-12-05, ClearButton): as the emoji button's, before it, only while there is a draft.
    private Func<bool> _clearButton = static () => false;
    private bool _clearShown;
    private int _clearColumn;

    // Whether a reply's watcher has the live row up (2026-12-05, LiveRow): the buttons show under its spinner.
    private Func<bool> _liveRow = static () => false;

    // The upper rule's title (2026-09-28): the column it landed at (-1 = none drawn) and its cells, for TryHitRuleTitle.
    private int _ruleTitleColumn = -1;
    private int _ruleTitleCells;

    // The lower rule's items (2026-11-23, the user's ask: the jobs group; the processes' count since 2026-10-12, the update's marker since
    // 2026-11-04): their provider, the ones last drawn for the tick (as one key), and where each landed, for LowerRuleItemAt.
    private Func<IReadOnlyList<LowerRuleItem>> _lowerRuleItems = static () => [];
    private string _drawnLowerRuleKey = "";
    private (LowerRuleKind Kind, int Column, int Cells)[] _lowerItemSpans = [];

    // The hint row.
    private Func<string> _hint = static () => "";
    private Func<string> _strip = static () => "";
    private Func<string> _trailer = static () => "";
    private Func<string> _trailerMark = static () => "";
    private Func<string> _statusKv = static () => "";
    private Func<IReadOnlyList<HintSlot>>? _hintLayout;
    private string? _busyLabel;
    // The labels of the busy scopes still open, outermost first (a menu's spinner inside the turn's):
    // the last one is _busyLabel; a scope's end shows the one under it again. The count is the outermost's.
    private readonly List<string> _busyLabels = new();
    private long _busySince;
    private int _frame;
    private string _shownHint = "";
    // The row's whole text while a picture is dragged toward the chat line (2026-09-28, SetDragHint); null for none.
    private string? _dragHint;

    // A custom command's argument hint (2026-12-23, SetArgumentHint); null for none.
    private string? _argumentHint;
    // The row's whole text while an alert stands (2026-10-01, SetAlertHint), and the UTC tick it lapses at; null for none.
    private string? _alertHint;

    // The alert is a flash (2026-10-04, the copy's "copied 142 characters"): drawn in the hint's style, not the warning's.
    private bool _alertFlash;

    // The Hints bar (2026-10-14, the user's ask: the hint row split in two, the keys on a row of their own over the Status bar):
    // its saved word (HintsBarMode; off here, the pane as it was, until the screen says), the screen's two rungs of the ladder (the
    // armed prompt, the keys' lead), the rows the last draw gave it (0 or 1, Draw the only writer, as _toolbarRows), its text as
    // drawn (null = no row; the tick's comparison), whether a collapse is due (a send, a turn's end, a pane opened or closed, a
    // resize, the idle timeout: the held row goes at the next draw) and the UTC tick its row's quiet began — no hint, no key, at
    // rest — 0 while it has a hint.
    private Func<string> _hintsBar = static () => HintsBarMode.Off;
    private Func<string?> _armedHint = static () => null;
    private Func<string?> _keysHint = static () => null;
    private int _hintsRows;
    private string? _shownHints;
    private bool _hintsCollapseDue;
    private long _hintsQuietSince;

    // Clickable links and paths (2026-11-01): the hover hint's maker (the screen's; null = no hint), the hint the last tick worked out
    // (null = none; the screen's status bar reads it through LinkHintNow), the hover the pane last asked the reader for (one owner of
    // the switch: the companion standing or a link stored), and the inputs of the last lookup, so it reruns only when one changes and
    // never asks the terminal where its cursor is (plan review H4).
    private Func<string, string?>? _linkHintMaker;
    private volatile string? _linkHint;
    private bool _hoverAsked;
    private (long Pointer, int Rows, int Top, int Layout, int Width, int Height, int Row, int Col, bool Scrolled)? _linkLookedUp;

    // When the top busy label last changed (2026-10-04): the step's own clock beside the turn's.
    private long _stageSince;

    private Func<bool> _stopHintShown = () => false;

    private Func<bool> _stepClockShown = () => false;

    private Func<string> _userLineStyle = () => UI.UserLineStyle.Default;
    private Func<string> _userGlyph = () => InputLine.PromptGlyph;
    private long _alertUntil;
    private Func<string> _usage = () => "";
    private Func<string> _busyUsage = () => "";
    private Func<string, bool> _hideLabel = _ => false;
    private Func<string, bool> _labelZone = _ => false;

    // The overlay (the info pane, the menus): drawn where the input row is, the cursor hidden
    // meanwhile — or, with an input slot, above the input rows, the cursor on them.
    private Overlay? _overlay;
    private int _paneRows = PaneRows;
    private int _overlayRows;

    // The pane's held height (2026-10-14, the user's ask: /tools › Core › Ask user's two-row picker dropped the title from the
    // window's top to its bottom, and ESC threw it back up): the tallest pane a titled overlay has drawn since it opened, and
    // the Menus max height word it was drawn under. Draw pads a shorter page with blank rows under its content up to it, so
    // the top rule stays where the pane that opened the picker had it. CloseOverlay, a height change and a new Menus max
    // height reset it; RestoreOverlay puts back the one a nested pane's mark took (OverlayMark). Under HoldVisit (2026-11-29, the
    // user's ask: /usage's History and Thinking opened short) the hold outlives a close, so a pane asked from another keeps its height.
    private int _paneFloor;
    private string? _floorMenuHeight;
    private int _visitHolds;

    // HoldVisit(keepShown: true) (2026-12-20, the user's ask: /webui's reset question dropped the tall pane to a short yes/no and threw it back up):
    // how many such holds stand; whether _overlay is a closed pane left drawn under them (kept: not open, so it takes no key, no chord and no
    // dismissal, and no pane opened over it hands it back); and the overlay the outermost one took over when it began over an open pane (/settings
    // under Alt+W), handed back at its end with RestoreOverlay.
    private int _keepHolds;
    private bool _keptShown;
    private OverlayMark _heldMark;

    // The overlay the last draw put on the screen (Draw is the only writer): the cursor's depth
    // is a fact about what is drawn, and a shape change lifts from the OLD shape before it draws
    // the new one — ShowOverlay and CloseOverlay set _overlay before the lift [scar 2026-09-13].
    private bool _drawnOverlay;
    private bool _drawnInput;

    // Whether the drawn overlay was shown with close (a pane — never the line's completion list):
    // TryHitOutside answers only then, so a double-click on the transcript never closes the list.
    private bool _drawnClose;

    // The column the last draw put the overlay's close glyph in; −1 when none was drawn.
    private int _closeColumn = -1;

    // The hint row as last drawn (TryHitHint's zones): the strip at column 0 — the busy row's too
    // since 2026-09-24, when drawn whole (the user's ask: the brain's double-click cancels a
    // reflection holding up the reply) — and the column the trailer starts in, −1 without one or
    // under the busy row.
    private string _hintStrip = "";
    private int _trailerColumn = -1;
    private int _markColumn = -1;
    private int _unloadedColumn = -1;   // 💤 at the mark's end (2026-12-31), −1 without one
    private int _hintKvColumn = -1;   // the KV cache item's first column on the hint row (2026-12-05; its cells leading the name from 2026-12-04), −1 without one
    private int _hintKvCells;
    // Where the strip starts and where the model's name and its mark end (2026-10-12, Hint bar's order): 0 and open ends while the
    // model keeps the right edge; the model's own cells when HintLayout puts it in the flow.
    private int _hintStripColumn;
    private int _trailerEnd = int.MaxValue;
    private int _markEnd = int.MaxValue;
    // The working directory on the hint row (later on 2026-10-12, Hint bar's Working directory): its first column and cells, −1 / 0 for none drawn whole.
    private int _hintPathColumn = -1;
    private int _hintPathCells;

    // The usage zone (HintZone.Usage, 2026-09-21) as last drawn, in either row: the token tally
    // (Usage) on the standing row, the spinner and its label on the busy row — its first column
    // and its width in cells, −1 / 0 when none was drawn (nothing counted, the timers or the exit
    // hint in the tally's place, cut by a narrow window, or under an overlay's hint — the scroll's too until 2026-10-01).
    private int _usageColumn = -1;
    private int _usageCells;

    // The busy row's tally where it stands apart from the spinner (2026-10-13, the sides: the Usage section in its own place): −1 for none.
    private int _tallyColumn = -1;
    private int _tallyCells;

    // The busy row's label when LabelZone takes it (2026-09-28, HintZone.Label): −1 for none.
    private int _labelColumn = -1;
    private int _labelCells;

    // The scroll's row (2026-10-01, the user's ask: the scroll's hint had taken the whole hint row, the strip, the tally
    // and the model gone for as long as the user read back): while scrolled, ScrolledRow centered on a row of its own
    // over the upper rule — over the picture strip's rule when the strip is up, the pane's top row either way. The rows
    // the last draw gave it (0 or 1, Draw the only writer, as _stripRows) and its text as drawn (null = none; the tick's
    // comparison). The hint row stays the screen's own meanwhile.
    private int _scrollRows;
    private string? _shownScroll;

    // The toolbar (2026-09-21): the provider, the rows the last draw gave it (0 or 1 — Draw is the
    // only writer, like _drawnOverlay), the row's text as drawn (null = no row; the tick's
    // comparison), and its zones: the strip at column 0 as the row cut it, and the path's first
    // column and width, −1 / 0 when the row had no room for it.
    private Func<ToolbarParts?> _toolbar = static () => null;
    private Func<Color?> _pageBackground = static () => null;
    private Func<Color?> _pageText = static () => null;

    // The page background last written (OSC 11) while in the alternate buffer; null when the profile's own is showing.
    private Color? _pageBackgroundSent;
    // The text and cursor colour last written (OSC 10 and 12); null when the profile's own are showing.
    private Color? _pageTextSent;
    private int _toolbarRows;
    private string? _shownToolbar;
    private string _shownToolbarOff = "";
    // The toolbar's runs as drawn, each with its first column (2026-10-13: the two groups, pinned left and pinned right), for the hit test.
    private IReadOnlyList<ToolbarPlaced> _toolbarRuns = [];

    // The performance bar (2026-09-29): the provider (asked with the row's cells; null = no row), the rows the last draw
    // gave it (0 or 1, Draw the only writer) and the row's text as drawn (null = no row; the tick's comparison). It is the
    // pane's last row when drawn, under the toolbar.
    private Func<int, UI.PerfRow?> _perf = static _ => null;
    private int _perfRows;

    // The meters the drawn performance bar shows whole (2026-12-06, review #20); empty without the bar.
    private IReadOnlySet<string> _perfShown = new HashSet<string>();
    private string? _shownPerf;

    // The home bar (2026-10-12): the provider (asked with the row's cells; null = no row), the rows the last draw gave it
    // (0 or 1, Draw the only writer), the row's key as drawn (its text and styles: a light changing colour changes no text;
    // null = no row) and its clickable spans as drawn. It is the pane's last row when drawn, under the performance bar.
    private Func<int, UI.HomeRow?> _home = static _ => null;
    private int _homeRows;
    private string? _shownHome;
    private IReadOnlyList<UI.HomeSpan> _homeSpans = [];

    // The rows' order under the lower rule (2026-10-12, Toolbar order): the provider, and the order the last draw wrote them in
    // (Draw the only writer) — what the rows' offsets under the cursor count over, and the tick's comparison.
    private Func<IReadOnlyList<PaneBar>> _barOrder = static () => DefaultBarOrder;
    private IReadOnlyList<PaneBar> _drawnBars = DefaultBarOrder;

    // The menus' height cap (2026-10-01): the saved word of Menus max height, read at every menu draw; full-screen (the
    // pane as it grew before the setting) until the screen sets it.
    private Func<string> _menuHeight = static () => UI.MenuHeight.Default;

    // The picture strip (later still on 2026-09-24): the provider, the rows the last draw gave it (0 or
    // PictureStrip.Rows — Draw is the only writer), the strip's version and highlight as drawn (the tick's
    // comparison), and where its tiles landed (TryHitStrip); the columns of its ‹ and › (2026-10-10, -1 = not drawn), for
    // TryHitStripArrow.
    private Func<PictureStrip?> _pictureStrip = static () => null;
    private int _stripRows;
    private int _drawnStripVersion;
    private bool _drawnStripHighlight;
    private List<PictureSpan> _stripSpans = [];
    private (int Left, int Right) _stripArrows = (-1, -1);

    // The close × at the right of the strip's rule (2026-09-28): its column (-1 = none drawn), for TryHitStripClose.
    private int _stripCloseColumn = -1;

    private sealed record Overlay(IRenderable Content, string Hint, bool Input, bool Close, OverlayAim? Aim, RuleMessage? Message);

    /// <summary>
    /// The overlay on show, taken by a pane that opens over it (2026-10-14: <see cref="InfoPane"/>, <see cref="FolderPane"/>) and
    /// handed to <see cref="RestoreOverlay"/> when it closes: the overlay itself, the pane's held height, the Menus max height
    /// word it was held under and the window's height then. The default is none (no overlay was up). Opaque.
    /// </summary>
    public readonly record struct OverlayMark
    {
        internal OverlayMark(object overlay, int floor, string? menuHeight, int height)
        {
            Shown = overlay;
            Floor = floor;
            MenuHeight = menuHeight;
            Height = height;
        }

        /// <summary>An overlay was up when the mark was taken.</summary>
        public bool IsSome => Shown is not null;

        internal object? Shown { get; }

        internal int Floor { get; }

        internal string? MenuHeight { get; }

        internal int Height { get; }
    }

    // Where the last dismissing double-click landed (Dismiss(x, y)), until TakeDismissHit.
    private OffPaneHit? _dismissHit;

    // The command chord that last dismissed a pane (Chord), until TakeDismissChord; a new overlay keeps it.
    private string? _dismissChord;

    /// <summary>The part of the standing hint row a click landed on (<see cref="TryHitHint(int, int, out HintHit)"/>).</summary>
    public enum HintZone
    {
        /// <summary>Anywhere that is neither a strip glyph nor the trailer: the hint's own text, a separator, a blank.</summary>
        Row,

        /// <summary>One of the speech strip's glyphs at the row's start (<see cref="HintHit.Glyph"/> says which).</summary>
        Strip,

        /// <summary>The model name at the right edge, and the separator ahead of its reasoning mark (the mark itself is <see cref="Mark"/> since 2026-09-21).</summary>
        Trailer,

        /// <summary>
        /// The queued-messages count after the strip (2026-09-18). Never drawn on the hint row since 2026-11-26 (the user's ask: the count is
        /// the lower rule's, <see cref="LowerRuleKind.Queued"/>); kept so the zones' pinned numbers and <see cref="HintHitAt(string, int, int, int, int)"/>'s
        /// overloads stand.
        /// </summary>
        Queued,

        /// <summary>
        /// The scroll's hint (<see cref="ScrolledHint"/>, later on 2026-09-18): so a double-click there is the bottom
        /// again, as Ctrl+End is. Until 2026-10-01 it was what <see cref="Row"/> was while the transcript was scrolled (the
        /// hint row carried the scroll's hint); since, it is the whole of the scroll's own row over the upper rule
        /// (<see cref="ScrolledRow"/>), and the hint row keeps its zones while scrolled.
        /// </summary>
        Scrolled,

        /// <summary>
        /// The token tally on the standing row (<see cref="Usage"/>), or the spinner and its label
        /// on the busy row (2026-09-21, the user's ask): a double-click on either opens <c>/usage</c>.
        /// After <see cref="Scrolled"/> so <c>InputLine.HintPairKey</c>'s values stand.
        /// </summary>
        Usage,

        /// <summary>
        /// The reasoning mark on the row's last cells (<see cref="TrailerMark"/>; 2026-09-21, the
        /// user's ask): a double-click there opens <c>/reasoning</c> where the name opens <c>/model</c>.
        /// Last, for the same reason.
        /// </summary>
        Mark,

        /// <summary>
        /// The busy row's label when <see cref="LabelZone"/> takes it (2026-10-01, the embedded model's load: a double-click cancels it):
        /// the spinner's frame, its blank and the label in their usual place, ahead of the tally, which stays <see cref="Usage"/>. After
        /// <see cref="Mark"/>, so the pinned numbers stand. The ComfyUI generation's label had it from 2026-09-28 until 2026-11-27, when its
        /// time moved to the lower rule (<see cref="HideLabel"/>).
        /// </summary>
        Label,

        /// <summary>
        /// The working directory on the standing row (later on 2026-10-12, the user's ask: Hint bar's Working directory): a double-click
        /// there opens <c>/cwd browse</c>, as the tool bar's path does. Last, for the same reason; its pairing key is <see cref="HintPathKey"/>,
        /// since its number would be the strip's first column's.
        /// </summary>
        Path,

        /// <summary>
        /// The KV cache item (2026-12-05, the user's ask: the Status bar's <c>KV cache</c>, the embedded model's precision as a section of
        /// its own; leading the model's name under <i>Show KV on tool bars</i> from 2026-12-04 until then): a double-click lands on
        /// <c>/settings</c> › Embedded › KV cache (<c>/server kv</c>). Last, so the pinned numbers stand.
        /// </summary>
        Kv,

        /// <summary>
        /// Anywhere on the Hints bar, a row of its own (2026-12-18, the user's ask: a bar's open space opens that bar's settings; <see cref="Row"/>,
        /// the Status bar's, until then). With <i>Hints bar</i> off the hints are on the Status bar's row, and so is the click. Last, for the same reason.
        /// </summary>
        HintsBar,

        /// <summary>
        /// 💤 after the reasoning icon while the embedded model is unloaded (2026-12-31, the user's report: it was <see cref="Mark"/>'s, so a
        /// double-click opened <c>/reasoning</c>): <c>/settings</c> on <i>Embedded idle unload</i>. The blank before it is the icon's. Last, for the same reason.
        /// </summary>
        Unloaded,
    }

    /// <summary>Where on the hint row a click landed: the zone, the strip glyph under it (<c>""</c> elsewhere) and the zone's first column (−1 for the row).</summary>
    public readonly record struct HintHit(HintZone Zone, string Glyph, int Column);

    /// <summary>
    /// What <see cref="Toolbar"/> answers for the row under the hint row (2026-09-21, the user's
    /// ask): <paramref name="Strip"/> is the glyphs pinned at column 0, <paramref name="Path"/>
    /// the text pinned at the right edge — the working directory, cut from the front to what is
    /// left (<see cref="ToolbarRow"/>) — and a target of its own (<see cref="ToolbarZone.Path"/>):
    /// a folder glyph sat beside it as the button until later that day, when the user made the
    /// path the button. <paramref name="Off"/> (2026-10-03, the user's ask) names the strip's glyphs drawn on the off slab
    /// (<see cref="Theme.ToolbarOff"/>) by their place among its glyphs, from 0: a tool switch that is off. Null or empty, none.
    /// </summary>
    /// <remarks>
    /// The model's name (2026-10-12, the user's ask: the Tool bar's <c>Model name</c>) and its reasoning mark (later that day) in the
    /// mark's colour and a zone of its own, as on the hint row. Since 2026-10-13 (the user's ask: any item pinned left or right, the sort
    /// free within each side) the parts are two groups of items, <paramref name="Left"/> drawn from column 0 and <paramref name="Right"/>
    /// ending on the last cell, each in its order; the strip/path constructor is the row as it was (the glyphs left, the path and the
    /// name right, or the name among the glyphs before the <c>modelAt</c>-th).
    /// </remarks>
    public readonly record struct ToolbarParts(IReadOnlyList<ToolbarItem> Left, IReadOnlyList<ToolbarItem> Right)
    {
        /// <summary>
        /// The row as it was until 2026-10-13: <paramref name="strip"/>'s glyphs at the left (<paramref name="off"/> naming those on the
        /// off slab by their place, from 0), <paramref name="path"/> and <paramref name="model"/> (with <paramref name="modelMark"/>) at
        /// the right — or the name among the glyphs, before the <paramref name="modelAt"/>-th, when it is 0 or more.
        /// </summary>
        public ToolbarParts(string strip, string path, IReadOnlyList<int>? off = null, string model = "", int modelAt = -1, string modelMark = "")
            : this(OldLeft(strip, off, model, modelAt, modelMark), OldRight(path, model, modelAt, modelMark))
        {
        }

        private static List<ToolbarItem> OldLeft(string strip, IReadOnlyList<int>? off, string model, int modelAt, string mark)
        {
            ArgumentNullException.ThrowIfNull(strip);
            var items = strip.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((g, i) => ToolbarItem.GlyphOf(g, off?.Contains(i) == true)).ToList();
            if (!string.IsNullOrEmpty(model) && modelAt >= 0)
            {
                items.Insert(Math.Min(modelAt, items.Count), ToolbarItem.ModelOf(model, mark ?? ""));
            }

            return items;
        }

        private static List<ToolbarItem> OldRight(string path, string model, int modelAt, string mark)
        {
            var items = new List<ToolbarItem>(2);
            if (!string.IsNullOrEmpty(path))
            {
                items.Add(ToolbarItem.PathOf(path));
            }

            if (!string.IsNullOrEmpty(model) && modelAt < 0)
            {
                items.Add(ToolbarItem.ModelOf(model, mark ?? ""));
            }

            return items;
        }

        /// <summary>The glyphs on the off slab as one comparable word, by their place among all the items, so the tick redraws a flip that leaves the row's text as it was.</summary>
        public string OffKey => string.Join(',', (Left ?? []).Concat(Right ?? []).Select((item, i) => item.Off ? i : -1).Where(i => i >= 0));
    }

    /// <summary>What an item of the toolbar is (2026-10-13): a glyph, the working directory's path, the model's name or (later that day) a divider.</summary>
    public enum ToolbarItemKind
    {
        Glyph,
        Path,
        Model,
        Divider,
        Kv,   // 2026-12-05, the user's ask: the embedded model's KV cache precision, an item of its own (it led the model's name until then)
    }

    /// <summary>What a divider draws on the tool bar and the home bar (2026-10-13, the user's pick: a dim bar). Pinned.</summary>
    public const string DividerGlyph = "│";

    /// <summary>
    /// One item of the toolbar (2026-10-13, <see cref="ToolbarParts"/>): a glyph — <paramref name="Off"/> on the off slab
    /// (<see cref="Theme.ToolbarOff"/>) —, the path, or the model's name with its reasoning <paramref name="Mark"/>. The path carried a shell
    /// mark from 2026-12-03 (plan reactive-taco item #8) until 2026-12-04 (the user's call: the toolbar's own policy, police and isolation
    /// items say it).
    /// </summary>
    public readonly record struct ToolbarItem(ToolbarItemKind Kind, string Text, bool Off = false, string Mark = "")
    {
        public static ToolbarItem GlyphOf(string glyph, bool off = false) => new(ToolbarItemKind.Glyph, glyph, off);

        public static ToolbarItem PathOf(string path) => new(ToolbarItemKind.Path, path);

        public static ToolbarItem ModelOf(string name, string mark = "") => new(ToolbarItemKind.Model, name, false, mark);

        public static ToolbarItem DividerOf() => new(ToolbarItemKind.Divider, DividerGlyph);

        /// <summary>The KV cache item (2026-12-05): the embedded model's precision, <c>8-bit</c>, drawn in the name's style.</summary>
        public static ToolbarItem KvOf(string word) => new(ToolbarItemKind.Kv, word);
    }

    /// <summary>The part of the toolbar a click landed on (<see cref="TryHitToolbar"/>).</summary>
    public enum ToolbarZone
    {
        /// <summary>Anywhere that is neither a strip glyph nor the path: a separator, a blank. The performance and home bars' too until 2026-12-18 (<see cref="Perf"/>, <see cref="Home"/>).</summary>
        Row,

        /// <summary>One of the strip's glyphs at the row's start (<see cref="ToolbarHit.Glyph"/> says which).</summary>
        Glyph,

        /// <summary>The path at the right edge, as drawn — the screen opens the folder picker on a pair there.</summary>
        Path,

        /// <summary>The model's name, wherever it is drawn (2026-10-12) — the screen opens <c>/server</c> on a pair there, as the hint row's.</summary>
        Model,

        /// <summary>The model's reasoning mark after it (later on 2026-10-12) — the screen opens <c>/reasoning</c> on a pair there, as the hint row's.</summary>
        Mark,

        /// <summary>
        /// The KV cache item (2026-12-05, the user's ask: the Tool bar's <c>KV cache</c>, an item of its own; leading the name under
        /// <i>Show KV on tool bars</i> from 2026-12-04 until then) — the screen lands on <c>/settings</c> › Embedded › KV cache on a pair
        /// there (<c>/server kv</c>), as the hint row's.
        /// </summary>
        Kv,

        /// <summary>Anywhere on the performance bar (2026-12-18, the user's ask: each bar's open space opens its own settings page; <see cref="Row"/> from 2026-09-29 until then).</summary>
        Perf,

        /// <summary>The home bar's blanks: no chip, page arrow or status glyph (2026-12-18, as <see cref="Perf"/>; <see cref="Row"/> from 2026-10-12 until then).</summary>
        Home,

        /// <summary>💤 after the reasoning icon while the embedded model is unloaded (2026-12-31), as <see cref="HintZone.Unloaded"/>.</summary>
        Unloaded,
    }

    /// <summary>Where on the toolbar a click landed: the zone, the strip glyph under it (<c>""</c> elsewhere) and the zone's first column (−1 for the row).</summary>
    public readonly record struct ToolbarHit(ToolbarZone Zone, string Glyph, int Column);

    /// <summary>A click anywhere on the performance bar (2026-09-29): its settings page, as the toolbar's blanks are the toolbar's. Pinned.</summary>
    public static readonly ToolbarHit PerfBarHit = new(ToolbarZone.Perf, "", -1);

    /// <summary>A click on the home bar's blanks (2026-10-12; a hit of its own since 2026-12-18): its settings page. Pinned.</summary>
    public static readonly ToolbarHit HomeBarHit = new(ToolbarZone.Home, "", -1);

    /// <param name="inner">The console the pane draws on.</param>
    /// <param name="geometry">Where the cursor is; null disables the pane (a plain transcript).</param>
    /// <param name="time">The clock for the tick; tests pass a manual one.</param>
    public ScreenPane(IAnsiConsole inner, ScreenGeometry? geometry, TimeProvider time)
    {
        // Every write through the link filter (2026-11-01): only a web link reaches the terminal as OSC 8, a path never (LinkFilter).
        _inner = new LinkFilter(inner ?? throw new ArgumentNullException(nameof(inner)));
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
        _geometry = geometry;
        Enabled = geometry is not null && inner.Profile.Capabilities.Interactive && inner.Profile.Capabilities.Ansi;
        if (Enabled)
        {
            // Before Open the flow is whatever the console holds, from its cursor on.
            _row = Math.Clamp(geometry!.CursorRow() ?? 0, 0, Height - 1);
            _blank = false;
            _lastWidth = Width;
            _lastHeight = Height;
            _builtWidth = _lastWidth;
            _builtHeight = _lastHeight;
            _seenWidth = _lastWidth;
            _seenHeight = _lastHeight;
            _store.Render = RenderSource;
            _store.Relaying = OnRelaying;
            _store.Relaid = OnRelaid;
            _store.Clock = time;
            _timer =time.CreateTimer(_ => OnTick(), null, Tick, Tick);
        }
    }

    /// <summary>The pane is on the screen: the geometry is known and the console draws menus.</summary>
    public bool Enabled { get; }

    /// <summary>
    /// The close-everything signal (2026-09-18): set by <see cref="Dismiss"/> while an overlay is
    /// drawn — a double-click off the pane, read by the pane readers — and cleared by
    /// <see cref="CloseOverlay"/> (and <see cref="Close"/>). While it stands
    /// <see cref="MenuPane.PickAsync"/> returns null at entry, so every nested host on the way up
    /// backs out without a draw until the top one's close clears it; the × glyph stays one level.
    /// </summary>
    public bool Dismissed { get; private set; }

    /// <summary>
    /// Whether a command chord raised <see cref="Dismissed"/> (2026-12-19): a pane opened over another then closes both, so the chord runs at once
    /// (<see cref="RestoreOverlay"/>), where a dismissing double-click closes the nested pane alone. Its own flag, since <see cref="_dismissChord"/>
    /// outlives the pane it was pressed in, and a later double-click off an approval's details would deny the approval too.
    /// </summary>
    public bool DismissedByChord { get; private set; }

    /// <summary>Under the lock: <see cref="Dismissed"/> raised, by a chord or not, or (neither) cleared.</summary>
    private void SetDismissed(bool dismissed, bool byChord = false)
    {
        Dismissed = dismissed;
        DismissedByChord = dismissed && byChord;
    }

    /// <summary>Under the lock: a pane is open, not a closed one a held visit keeps drawn (2026-12-20).</summary>
    private bool PaneOpenLocked => _overlay is not null && !_keptShown;

    /// <summary>Raises <see cref="Dismissed"/>; nothing without an overlay to dismiss.</summary>
    public void Dismiss()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (PaneOpenLocked)
            {
                SetDismissed(true);
            }
        }
    }

    /// <summary>
    /// <see cref="Dismiss()"/> by a double-click at buffer cell (<paramref name="x"/>, <paramref name="y"/>)
    /// (later on 2026-09-21, the user's ask): the part of the hint row or the toolbar under it
    /// (<see cref="OffPaneHitAt"/>) is kept for <see cref="TakeDismissHit"/>, so the screen can
    /// tell "the open pane's own glyph" (closed, nothing more) from "another pane's" (that one
    /// opens next) once the host has backed out.
    /// </summary>
    public void Dismiss(int x, int y)
    {
        var hit = OffPaneHitAt(x, y);
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (PaneOpenLocked)
            {
                SetDismissed(true);
                _dismissHit = hit;
            }
        }
    }

    /// <summary>
    /// The off-pane part the last <see cref="Dismiss(int, int)"/> landed on, once: cleared here,
    /// by the next <see cref="ShowOverlay"/> and by <see cref="Close"/>. Null after a
    /// <see cref="Dismiss()"/> without a click, a click on the transcript or a rule, or nothing dismissed.
    /// </summary>
    public OffPaneHit? TakeDismissHit()
    {
        lock (_gate)
        {
            var hit = _dismissHit;
            _dismissHit = null;
            return hit;
        }
    }

    /// <summary>
    /// The command chord that last dismissed a pane (<see cref="Chord"/>), once: cleared here and by <see cref="Close"/> —
    /// never by a new overlay (the review's finding, 2026-10-01: a handler that went on to show another pane after the first
    /// closed dropped the chord), so the screen runs it as soon as the hosts and the handler have backed out. Null when none
    /// did. Kept apart from <see cref="TakeDismissHit"/>, which is a click's place on the screen, not a command.
    /// </summary>
    public string? TakeDismissChord()
    {
        lock (_gate)
        {
            var chord = _dismissChord;
            _dismissChord = null;
            return chord;
        }
    }

    /// <summary>
    /// The screen's hook for a command chord pressed in a pane that leaves the pane open (2026-10-01, the user's ask:
    /// Ctrl+F <c>/perfbar</c> and Ctrl+T <c>/toolbar</c> (Ctrl+Alt+E and B until later still that day) toggled their bar in place until 2026-10-18,
    /// when the bar chords went; Ctrl+E <c>/explore</c> opens the file browser, later that day, and the window chords their windows, Ctrl+B the
    /// Browser window and Ctrl+W the Web UI since 2026-10-18): true when it did the chord's command, false for every chord that closes the pane first. Null: none does.
    /// </summary>
    public Func<string, bool>? ChordInPlace { get; set; }

    // How many tool-asked panes are open (SuppressChords); while above zero a chord in a pane is nobody's.
    private int _chordsSuppressed;

    /// <summary>
    /// Whether a chord in a pane is nobody's just now: a tool-asked pane is open (<see cref="SuppressChords"/>), or there is no pane
    /// (2026-10-11 review: <see cref="Chord"/>'s true says this and "done in place" alike, so a host asks first).
    /// </summary>
    public bool ChordsOff => Volatile.Read(ref _chordsSuppressed) > 0 || !Enabled;

    /// <summary>
    /// The chords set aside while the returned scope lasts (2026-10-01, the user's call): a pane a tool opened to ask the user
    /// (a command's approval, <c>ask_user</c>, the plan's approval…) ignores them, so a chord can never answer it by accident.
    /// </summary>
    public IDisposable SuppressChords()
    {
        Interlocked.Increment(ref _chordsSuppressed);
        return new ChordScope(this);
    }

    private sealed class ChordScope(ScreenPane pane) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
            {
                Interlocked.Decrement(ref pane._chordsSuppressed);
            }
        }
    }

    // How many pages that ask are being read (SuppressPedal).
    private int _pedalSuppressed;

    /// <summary>Whether a MIDI button's Esc and commands are nobody's in a pane just now: a question is open (<see cref="SuppressPedal"/>), or the chords are off too.</summary>
    public bool PedalOff => Volatile.Read(ref _pedalSuppressed) > 0 || ChordsOff;

    /// <summary>
    /// A MIDI button's Esc and commands set aside while the returned scope lasts (2026-12-26, the last-10 review's #12): a question, a tool's or not,
    /// is never answered by a pedal. The keyboard's chords work on.
    /// </summary>
    public IDisposable SuppressPedal()
    {
        Interlocked.Increment(ref _pedalSuppressed);
        return new PedalScope(this);
    }

    private sealed class PedalScope(ScreenPane pane) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
            {
                Interlocked.Decrement(ref pane._pedalSuppressed);
            }
        }
    }

    /// <summary>
    /// A command chord (<see cref="Keys.ShortcutLine"/>) pressed in a pane (2026-10-01, the user's ask: the chords work in a pane
    /// as everywhere else): what a pane reader does with it. True when the reader carries on — the chords are suppressed (a
    /// tool-asked pane), or <see cref="ChordInPlace"/> did the command with the pane open, or there is no overlay to close;
    /// false when the whole stack was dismissed (<see cref="Dismissed"/>) with <paramref name="line"/> kept for
    /// <see cref="TakeDismissChord"/>, so the screen runs it once the hosts have backed out —
    /// the double-click off a pane's path, which closes the pane its own word names and opens any other.
    /// The pane readers come here through <see cref="KeySource.ReadPaneInputAsync"/>.
    /// </summary>
    public bool Chord(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (ChordsOff)
        {
            return true;
        }

        if (ChordInPlace is { } inPlace && inPlace(line))
        {
            return true;
        }

        lock (_gate)
        {
            if (!PaneOpenLocked)
            {
                return true;
            }

            SetDismissed(true, byChord: true);
            _dismissChord = line;
            return false;
        }
    }

    /// <summary>
    /// <see cref="Chord"/> without its close (2026-12-26): <paramref name="line"/> done in place, true, or left undone where it would dismiss the pane
    /// or the chords are off. A MIDI button's command over a question, which a close would answer.
    /// </summary>
    public bool ChordHere(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return !ChordsOff && ChordInPlace?.Invoke(line) == true;
    }

    /// <summary>
    /// The part of the hint row or the toolbar a click off an open pane names (later on
    /// 2026-09-21): <see cref="Toolbar"/> on the toolbar row (a glyph, the path or the blanks), the performance bar (<see cref="PerfBarHit"/>, 2026-09-29) or the home bar's blanks (<see cref="HomeBarHit"/>),
    /// <see cref="Hint"/> on the standing hint row (the model name, its reasoning mark, a strip
    /// glyph or the rest — never the queued count or the tally, which are not drawn under a pane).
    /// <see cref="LowerRule"/> is the lower rule's item (2026-12-18, the user's ask: 📥 over an open pane opens its own, as a toolbar icon does).
    /// </summary>
    public readonly record struct OffPaneHit(HintHit? Hint, ToolbarHit? Toolbar, LowerRuleKind? LowerRule = null);

    /// <summary>
    /// <see cref="OffPaneHit"/> for buffer cell (<paramref name="x"/>, <paramref name="y"/>) —
    /// <see cref="TryHitToolbar"/> and <see cref="TryHitHint(int, int, out HintHit)"/> without
    /// their overlay guard, since this is asked while a pane is drawn (the readers' outside pair).
    /// Null on the transcript, the rules, the overlay's own rows, under the busy row (the spinner's
    /// row names nothing), when the pane is lifted, batched or modal, or when the console cannot
    /// say where the cursor is.
    /// </summary>
    public OffPaneHit? OffPaneHitAt(int x, int y)
    {
        if (!Enabled)
        {
            return null;
        }

        lock (_gate)
        {
            if (!_drawn || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return null;
            }

            if (BarBlankAt(x, y, top) is { } blank)
            {
                return new OffPaneHit(null, blank);
            }

            if (LowerRuleItemNow(x, y, top) is { } item)
            {
                return new OffPaneHit(null, null, item);
            }

            if (_toolbarRows > 0 && y == top + ToolbarRowBelowCursor)
            {
                return new OffPaneHit(null, ToolbarHitNow(x));
            }

            if (_busyLabel is null && _hintsRows > 0 && y == top + HintsRowBelowCursor)
            {
                return new OffPaneHit(new HintHit(HintZone.HintsBar, "", -1), null);   // the Hints bar's text (2026-10-14)
            }

            if (_busyLabel is null && y == top + HintRowBelowCursor)
            {
                return new OffPaneHit(HintHitAt(_hintStrip, _hintStripColumn, _trailerColumn, _trailerEnd, _markColumn, _markEnd, _hintPathColumn, _hintPathCells, -1, 0, -1, 0, -1, 0, x, _hintKvColumn, _hintKvCells, _unloadedColumn), null);
            }

            return null;
        }
    }

    /// <summary>
    /// The <see cref="DoubleClick"/> key of a click off an open pane (later on 2026-09-21): the
    /// readers' <see cref="MenuPane.OutsideRow"/> on the transcript and the rules, else one key per
    /// off-pane part — the toolbar's path, its blanks, each glyph by column; the hint row's zones,
    /// each strip glyph by column — so two clicks on different parts never pair (the transcript
    /// then a toolbar glyph opens nothing). All below −2, never the pairing's own −1. The hint row's zones at <c>-300_000 - zone</c> and
    /// its strip glyphs at <c>-400_000 - column</c> (2026-11-24, the last-7 review's #18: −100 and −200 until then, which a toolbar glyph's
    /// <c>-5 - column</c> reached on a wide window). Pinned.
    /// </summary>
    public int OutsideKey(int x, int y) => OutsideKeyOf(OffPaneHitAt(x, y));

    /// <summary><see cref="OutsideKey"/> for a hit already taken. Pure.</summary>
    public static int OutsideKeyOf(OffPaneHit? hit) => hit switch
    {
        { Toolbar: { } tool } => tool.Zone switch
        {
            ToolbarZone.Path => -3,
            ToolbarZone.Row => -4,
            ToolbarZone.Model => ToolbarModelKey,
            ToolbarZone.Mark => ToolbarMarkKey,
            ToolbarZone.Kv => ToolbarKvKey,
            ToolbarZone.Perf => PerfBarKey,
            ToolbarZone.Home => HomeBarKey,
            ToolbarZone.Unloaded => ToolbarUnloadedKey,
            _ => -5 - tool.Column,
        },
        { LowerRule: { } item } => InputLine.LowerRulePairKey(item),   // by kind, not column: a spinner or a percent moves the item between two clicks
        { Hint: { Zone: HintZone.Path } } => HintPathKey,
        { Hint: { } row } => row.Zone == HintZone.Strip ? -400_000 - row.Column : -300_000 - (int)row.Zone,
        _ => MenuPane.OutsideRow,
    };

    /// <summary>The toolbar's model name in the off-pane and pairing keys (2026-10-12): far from every column's key. Pinned.</summary>
    public const int ToolbarModelKey = -500_002;

    /// <summary>The toolbar's reasoning mark in the off-pane and pairing keys (later on 2026-10-12). Pinned.</summary>
    public const int ToolbarMarkKey = -500_004;

    /// <summary>The toolbar's KV cache precision after the mark in the off-pane and pairing keys (2026-12-04). Pinned.</summary>
    public const int ToolbarKvKey = -500_006;

    /// <summary>The hint row's KV cache precision in the pairing keys (2026-12-04): its zone's number would be a strip glyph's. Pinned.</summary>
    public const int HintKvKey = -500_007;

    /// <summary>The Hints bar in the pairing keys (2026-12-18), for <see cref="HintKvKey"/>'s reason. Pinned.</summary>
    public const int HintsBarKey = -500_008;

    /// <summary>The performance bar in the off-pane and pairing keys (2026-12-18): one click on it and one on the toolbar's blanks are two firsts. Pinned.</summary>
    public const int PerfBarKey = -500_009;

    /// <summary>The home bar's blanks in the off-pane and pairing keys (2026-12-18). Pinned.</summary>
    public const int HomeBarKey = -500_010;

    /// <summary>The hint row's 💤 in the pairing keys (2026-12-31), for <see cref="HintKvKey"/>'s reason. Pinned.</summary>
    public const int HintUnloadedKey = -500_011;

    /// <summary>The toolbar's 💤 in the off-pane and pairing keys (2026-12-31): one click on it and one on the reasoning icon are two firsts. Pinned.</summary>
    public const int ToolbarUnloadedKey = -500_012;

    /// <summary>The unloaded model's mark (2026-11-16, #44), last in the model's mark on both bars. Here since 2026-12-31, for its own click zone.</summary>
    public const string UnloadedGlyph = "💤";

    /// <summary>The column of <see cref="UnloadedGlyph"/> at the end of a mark whose cells end before <paramref name="end"/>; −1 for a mark without it. Pure.</summary>
    private static int UnloadedColumnOf(string mark, int end) =>
        mark.EndsWith(UnloadedGlyph, StringComparison.Ordinal) ? end - TextCells.Width(UnloadedGlyph) : -1;

    /// <summary>The clock the tick and the busy row run on; the overlays share it (a menu's double-click).</summary>
    public TimeProvider Time => _time;

    /// <summary>The standing hint (the state line under the input row), read on every redraw and on the tick.</summary>
    public Func<string> Hint
    {
        get => _hint;
        set => _hint = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>What a <see cref="HintSlot"/> stands for (2026-10-12): the pane's strip, the model's name with its mark, or the slot's own text (the queued part until 2026-11-26, now the lower rule's).</summary>
    public enum HintSlotKind
    {
        Strip,
        Model,
        Text,
        Path,   // later on 2026-10-12: the working directory, its text the slot's
        Usage,  // 2026-10-13: the token tally, its text the slot's (empty while it stands aside); the busy row puts its own tally there
        Spinner,   // later on 2026-10-13: the busy row's spinner, label and stop hint stand here; nothing on the standing row
        Kv,     // 2026-12-05, the user's ask: the KV cache item, its text StatusKv's (the model's name carried it until then)
    }

    /// <summary>
    /// One part of the standing hint row in <see cref="HintLayout"/>'s order (2026-10-12): a kind, for <see cref="HintSlotKind.Text"/>
    /// and <see cref="HintSlotKind.Path"/> its text, and (later that day) whether it stands at the right edge rather than in the flow.
    /// </summary>
    public readonly record struct HintSlot(HintSlotKind Kind, string Text = "", bool Right = false)
    {
        public static HintSlot Strip { get; } = new(HintSlotKind.Strip);
        public static HintSlot Model { get; } = new(HintSlotKind.Model);
        public static HintSlot Of(string text) => new(HintSlotKind.Text, text);
        public static HintSlot Path(string text) => new(HintSlotKind.Path, text);
        public static HintSlot UsageOf(string text) => new(HintSlotKind.Usage, text);
        public static HintSlot Spinner { get; } = new(HintSlotKind.Spinner);
        public static HintSlot Kv { get; } = new(HintSlotKind.Kv);   // 2026-12-05: its text is StatusKv's, read as the row is drawn

        /// <summary>This slot at the right edge (later on 2026-10-12: the model and the working directory while they ended the row; any slot pinned right since 2026-10-13).</summary>
        public HintSlot AtRight() => this with { Right = true };
    }

    /// <summary>The working directory on the hint row in the off-pane and pairing keys (later on 2026-10-12): far from every column's key. Pinned.</summary>
    public const int HintPathKey = -500_003;

    /// <summary>
    /// The timers on the hint row in the pairing keys (2026-10-13): far from every column's key. −500 005 since 2026-11-24 (the last-7
    /// review's #18): −500 004 was <see cref="ToolbarMarkKey"/>'s too. Retired on 2026-11-29 (the timers went to the lower rule,
    /// <see cref="LowerRuleKind.Timers"/>): kept declared so no later key takes it. Pinned.
    /// </summary>
    public const int HintTimersKey = -500_005;

    /// <summary>
    /// The standing hint row's parts in order (2026-10-12, the user's ask: the Hint bar setting, its sections in any order), each
    /// non-empty one behind <see cref="HintSeparator"/>: <see cref="HintSlot.Strip"/> is <see cref="Strip"/>, a text slot its text;
    /// <see cref="HintSlot.Model"/> puts <see cref="Trailer"/> and its mark in the flow there
    /// in place of the right edge, which keeps them while no slot names the model. Slots marked <see cref="HintSlot.AtRight"/> (later
    /// that day: the model and the working directory while they end the row) stand at the right edge in their order, the model's text
    /// cut as ever, a path from the front, <see cref="ToolbarModelSeparator"/> between. Null (the default) is the row as it always was:
    /// the strip and <see cref="Hint"/> (the queued part between them until 2026-11-26). Under an overlay the row is the strip and the overlay's hint either way, and
    /// the busy row keeps its own order. Read on every draw and on the tick.
    /// </summary>
    public Func<IReadOnlyList<HintSlot>>? HintLayout
    {
        get => _hintLayout;
        set => _hintLayout = value;
    }

    /// <summary>
    /// The status strip at column 0 of the hint row in every state — the standing hint, an overlay's
    /// hint, the spinner — with <see cref="HintSeparator"/> after it, read like <see cref="Hint"/>;
    /// empty = nothing drawn. The screen puts the speech glyphs there: status, not a hint, so a
    /// reply's spinner or a menu never takes it away (the user's call, 2026-09-15). The profile's
    /// name sat ahead of it until 2026-09-15; the window title names it now.
    /// </summary>
    public Func<string> Strip
    {
        get => _strip;
        set => _strip = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The color the rules around the draft line are drawn in (2026-10-18, the user's ask: <c>/mark &lt;color&gt;</c>, a window told apart at a
    /// glance; <see cref="RuleMarks"/>): the rule glyphs of the upper and lower rule take it, the session's name, ⤡, 🎞️ and the lower rule's
    /// title keep their own styles; null is <see cref="Theme.PaneRule"/>, the theme's (so a <c>/theme</c> change keeps a mark). One of
    /// <see cref="RuleMarks.Names"/>, its shade picked for the page at each frame (<see cref="RuleMarks.StyleFor"/>, 2026-11-17, #129: a theme
    /// change or a <c>Themed background</c> flip recolors it). Set from any thread; a change redraws at the next tick, as a new rule title
    /// does. A frame reads it once, as its upper rule is drawn (2026-10-20, a review: each rule read it, so a mark set between them left the
    /// upper one in the old color with nothing to redraw it).
    /// </summary>
    public string? RuleMark
    {
        get => _ruleMark;
        set => _ruleMark = value;
    }

    /// <summary>
    /// The title at the right edge of the upper rule — the one above the input row — in every
    /// state (2026-09-18, the user's ask), read like <see cref="Strip"/> on every draw and on the
    /// tick, which repaints the pane when it changes; empty = the bare rule. The screen puts the
    /// session's name there: <see cref="RuleWithTitle"/> is the row.
    /// </summary>
    public Func<string> RuleTitle
    {
        get => _ruleTitle;
        set => _ruleTitle = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The items at the right edge of the lower rule — the one under the input row — in every state, left to right (2026-11-23, the user's
    /// ask: the jobs group, <c>── 📦 0.5.9 at quit ── 🔁 step 2/5 · pass 3 ── ⠋ 📥 42% ── ⚡ 1 ─</c>; until then the running processes'
    /// count, 2026-10-12, and the update's marker, 2026-11-04, each a provider of its own). Read on every draw and on the tick, which repaints
    /// the pane when any text changes; an empty list or empty texts = the bare rule. <see cref="LowerRuleFit"/> lays them out; a lone
    /// <c>⚡ n</c> draws exactly <see cref="RuleWithTitle"/>.
    /// </summary>
    public Func<IReadOnlyList<LowerRuleItem>> LowerRuleItems
    {
        get => _lowerRuleItems;
        set => _lowerRuleItems = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The label at the right edge of the hint row in every state, read like <see cref="Strip"/>;
    /// empty = the row as it is. The screen puts the model's name there.
    /// </summary>
    public Func<string> Trailer
    {
        get => _trailer;
        set => _trailer = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The token tally as it stands in the screen's hint (2026-09-21): not drawn by the pane —
    /// <see cref="Hint"/> carries it — but looked for in the drawn standing row so its cells are
    /// <see cref="HintZone.Usage"/> for the double-click that opens <c>/usage</c>; empty, or absent
    /// from the row (the timers or the exit hint in its place), = no zone. Read like <see cref="Strip"/>.
    /// </summary>
    public Func<string> Usage
    {
        get => _usage;
        set => _usage = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The token tally the busy row draws after the spinner's label (2026-09-25, <c>Model › Mid-turn usage</c>): the pane draws
    /// this one itself (<see cref="BusyRow(string, TimeSpan, string, string, string)"/>), re-read on every tick so a live
    /// estimate moves with the spinner; nothing under an overlay's hint or the scroll's, as the standing row's tally. Its
    /// cells join the spinner's in <see cref="HintZone.Usage"/>. Empty = the row as before.
    /// </summary>
    public Func<string> BusyUsage
    {
        get => _busyUsage;
        set => _busyUsage = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Which busy labels the row leaves out, their clocks with them (2026-11-27, the user's call: the ComfyUI generation's time went to the
    /// lower rule's left, so the row is the spinner and the tally, <c>⠹ 1.2k / 4.1k · 30%</c>; after the tally from 2026-09-25 until then);
    /// asked per draw. None by default.
    /// </summary>
    public Func<string, bool> HideLabel
    {
        get => _hideLabel;
        set => _hideLabel = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Which busy labels are their own click zone where they stand, ahead of the tally (2026-10-01, the review's finding: the
    /// embedded model's load took a double-click anywhere on <see cref="HintZone.Usage"/> as its cancel, the tally beside
    /// it included): <see cref="HintZone.Label"/> is then the spinner's frame, its blank and the label with its time, and the
    /// tally keeps <see cref="HintZone.Usage"/>. Asked per draw; none by default.
    /// </summary>
    public Func<string, bool> LabelZone
    {
        get => _labelZone;
        set => _labelZone = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The toolbar under the hint row (2026-09-21, the user's ask): a row the pane draws in every
    /// state — idle, busy, scrolled, under an overlay — like the strip; null (the default) = no
    /// row. Read like <see cref="Strip"/> on every draw and on the tick, which rewrites the row in
    /// place when its text changes (the working directory) and repaints the pane when the row
    /// comes or goes (the screen's <c>Toolbar</c> switch). A window under
    /// <c>PaneRows + 2</c> rows draws none, so a transcript row survives. The screen puts the
    /// pane glyphs at the left and the working directory at the right;
    /// <see cref="ToolbarRow"/> is the row, <see cref="TryHitToolbar"/> the double-click's zones.
    /// </summary>
    public Func<ToolbarParts?> Toolbar
    {
        get => _toolbar;
        set => _toolbar = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The terminal's page background (2026-10-03, the user's ask: a theme's <c>bg</c> never reached Windows Terminal, every
    /// unstyled cell kept the profile's colour scheme): asked at the start of every frame while the alternate buffer is up,
    /// and when the answer differs from the one last written the terminal's default background is set to it (OSC 11,
    /// <see cref="PageBackgroundSequence"/>), or given back (OSC 111) on a null. One code reaches every default cell, the
    /// erased ones and the rest of a line included, where painting cells would miss them. <see cref="Close"/> and a dispose
    /// give the profile's colour back. The screen answers the palette's <see cref="ThemePalette.Bg"/> under
    /// <c>Themed background</c>, else null; the default is null, so a pane nobody asked writes nothing.
    /// </summary>
    public Func<Color?> PageBackground
    {
        get => _pageBackground;
        set => _pageBackground = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary><c>ESC ] 11 ; rgb:rr/gg/bb ESC \</c>: the terminal's default background set to <paramref name="color"/>. Pinned.</summary>
    public static string PageBackgroundSequence(Color color) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\e]11;rgb:{color.R:x2}/{color.G:x2}/{color.B:x2}\e\\");

    /// <summary><c>ESC ] 111 ESC \</c>: the terminal's default background back to the profile's. Pinned.</summary>
    public const string PageBackgroundResetSequence = "\e]111\e\\";

    /// <summary>
    /// The terminal's default text and cursor colour (2026-11-16, plan sharded-hugging-puppy #53, the daylight themes): a light page under a
    /// profile's light-gray text and white cursor would hide both, so the screen answers the theme's ink under <c>Themed background</c>,
    /// else null. Written and given back as <see cref="PageBackground"/> is (OSC 10
    /// and 12, <see cref="PageTextSequence"/>; OSC 110 and 112 on a null, a close and a dispose). A terminal that ignores them loses nothing.
    /// </summary>
    public Func<Color?> PageText
    {
        get => _pageText;
        set => _pageText = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary><c>ESC ] 10 ; rgb:… ESC \</c> then <c>ESC ] 12 ; rgb:… ESC \</c>: the default text and the cursor set to <paramref name="color"/>. Pinned.</summary>
    public static string PageTextSequence(Color color) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\e]10;rgb:{color.R:x2}/{color.G:x2}/{color.B:x2}\e\\\e]12;rgb:{color.R:x2}/{color.G:x2}/{color.B:x2}\e\\");

    /// <summary><c>ESC ] 110 ESC \</c> then <c>ESC ] 112 ESC \</c>: the default text and the cursor back to the profile's. Pinned.</summary>
    public const string PageTextResetSequence = "\e]110\e\\\e]112\e\\";

    /// <summary>The rows the toolbar took in the last draw: 1 while drawn, else 0 (the thumbnail sizing adds it to <see cref="PaneRows"/> and <see cref="InputRows"/>).</summary>
    public int ToolbarRows
    {
        get { lock (_gate) { return _toolbarRows; } }
    }

    /// <summary>
    /// The performance bar (2026-09-29, the user's ask: a third bar): asked with the cells the row has on every draw and on
    /// the tick; null draws no row. It takes the screen's last row, under the toolbar, when the window keeps a transcript
    /// row over the smallest pane and the toolbar; the tick rewrites it in place when its text changes and repaints the pane
    /// when it comes or goes (the screen's <c>Performance bar</c> setting).
    /// </summary>
    public Func<int, UI.PerfRow?> Perf
    {
        get => _perf;
        set => _perf = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The home bar (2026-10-12, the user's ask: Home Assistant's rooms and devices under the perf bar): asked with the cells
    /// the row has on every draw and on the tick; null draws no row. It takes the screen's last row, under the performance
    /// bar, when the window keeps a transcript row over the smallest pane and the other bars — so a short window drops it
    /// first; the tick rewrites it in place when its key (text and styles) changes and repaints the pane when it comes or goes.
    /// </summary>
    public Func<int, UI.HomeRow?> Home
    {
        get => _home;
        set => _home = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The rows the home bar took in the last draw: 1 while drawn, else 0.</summary>
    public int HomeRows
    {
        get { lock (_gate) { return _homeRows; } }
    }

    /// <summary>
    /// The order of the rows under the lower rule, top to bottom (2026-10-12, the user's ask: <c>Toolbar order</c>, the hint bar
    /// under the performance bar for one): read on every draw and on the tick, which repaints the pane when it changes. Each of
    /// the four once (<see cref="Bars"/> mends a list that is not); <see cref="DefaultBarOrder"/> (the default here) is the pane as
    /// it always was. Only where the rows sit: which ones show, and which a short window drops first (the home bar, then the
    /// performance bar, then the toolbar), stay as they were.
    /// </summary>
    public Func<IReadOnlyList<PaneBar>> BarOrder
    {
        get => _barOrder;
        set => _barOrder = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The Hints bar, the Status bar, the toolbar, the performance bar, the home bar: the default (the hint row, the toolbar, the performance bar, the home bar until 2026-10-14).</summary>
    public static readonly IReadOnlyList<PaneBar> DefaultBarOrder = [PaneBar.Hints, PaneBar.Status, PaneBar.Toolbar, PaneBar.Perf, PaneBar.Home];

    /// <summary>
    /// <see cref="BarOrder"/>'s answer as the draw takes it: each bar once, the first of a repeat, a missing one at the end in
    /// <see cref="DefaultBarOrder"/>'s order (the screen's order comes mended already, <see cref="App.PaneBars.Bars"/>).
    /// </summary>
    private static IReadOnlyList<PaneBar> Bars(IReadOnlyList<PaneBar>? order)
    {
        var bars = (order ?? DefaultBarOrder).Distinct().Where(DefaultBarOrder.Contains).ToList();
        bars.AddRange(DefaultBarOrder.Where(b => !bars.Contains(b)));
        return bars;
    }

    /// <summary>The rows every bar under the lower rule but the Status bar took in the last draw (the Hints bar, the toolbar, the performance bar, the home bar).</summary>
    public int BarRowsDrawn
    {
        get { lock (_gate) { return BarRows; } }
    }

    /// <summary>
    /// The rows the bars under the lower rule but the Status bar take with the Hints bar's row counted whenever it may have one
    /// (2026-10-14): what a picture sized ahead of its draw leaves room for (the splash, <c>/comfy imagine</c>'s), so the bar coming
    /// with its hint never pushes the picture's top row off. <see cref="LayoutHeight"/> counts the same rows.
    /// </summary>
    public int ReservedBarRows
    {
        get { lock (_gate) { return ReservedBarRowsFor(Height); } }
    }

    /// <summary>
    /// The setting <c>Hints bar</c>'s saved word (2026-10-14, <see cref="HintsBarMode"/>): read on every draw and on the tick.
    /// <see cref="HintsBarMode.Off"/> by default, the pane as it was: no Hints bar, the hints on the Status bar.
    /// </summary>
    public Func<string> HintsBar
    {
        get => _hintsBar;
        set => _hintsBar = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The screen's armed prompt (2026-10-14: the second Ctrl+C's exit, a rewind, a splash picture's delete): the Hints bar's second
    /// rung, after the kill switch's alert. Read at rest only; null (the default) for none.
    /// </summary>
    public Func<string?> ArmedHint
    {
        get => _armedHint;
        set => _armedHint = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The screen's keys' lead (2026-10-14: the <c>/read</c> keys, the splash's or the picture strip's arrows): the Hints bar's last
    /// rung, after an open pane's keys. Read at rest only, as the hint row had it; null (the default) for none.
    /// </summary>
    public Func<string?> KeysHint
    {
        get => _keysHint;
        set => _keysHint = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The hover hint's maker (2026-11-01, clickable links and paths): handed a link's target (a web address, or <c>neon-path:</c> and a
    /// full path), it answers the hint the bar shows, or null. Run on the tick under the pane's lock, so path math alone, never the disk.
    /// Null (the default, the tests) shows no hover hint.
    /// </summary>
    public Func<string, string?>? LinkHint
    {
        get => _linkHintMaker;
        set => _linkHintMaker = value;
    }

    /// <summary>
    /// The hover hint the last tick worked out (2026-11-01), or null: never under a reply or an overlay. The screen's status bar layout
    /// puts it at the left group's end while the Hints bar has no row. Any thread.
    /// </summary>
    public string? LinkHintNow => _linkHint;

    /// <summary>How long a held Hints bar row stays blank with no hint and no key pressed, at rest, before it goes (2026-10-14). Pinned.</summary>
    public static readonly TimeSpan HintsIdle = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Whether the hints go to the Hints bar rather than the Status bar (2026-10-14): the pane is enabled, <see cref="HintsBar"/> is not
    /// <c>off</c> and the window has a row for it. The screen leaves its armed prompt and keys off the Status bar's layout while true.
    /// </summary>
    public bool HintsBarShown
    {
        get { lock (_gate) { return HintsReservedFor(Height) > 0; } }
    }

    /// <summary>The rows the Hints bar took in the last draw: 1 while drawn, else 0.</summary>
    public int HintsRows
    {
        get { lock (_gate) { return _hintsRows; } }
    }

    /// <summary>
    /// The <c>Menus max height</c> word (2026-10-01, the user's ask): read by the <see cref="MenuPane"/>, the
    /// <see cref="InfoPane"/> and the <see cref="FolderPane"/> on every draw through <see cref="MenuContentRows"/>, so a
    /// change applies at the next pane shown. <c>full-screen</c> (the default here) is the pane as it grew before the setting.
    /// </summary>
    public Func<string> MenuHeight
    {
        get => _menuHeight;
        set => _menuHeight = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The content rows a menu may take on a window of <paramref name="height"/> rows (the host's
    /// <see cref="LayoutHeight"/>) over <paramref name="inputRows"/> input rows: <see cref="UI.MenuHeight.ContentRows"/>
    /// under <see cref="MenuHeight"/>, never past <see cref="MaxOverlayRows"/>.
    /// </summary>
    public int MenuContentRows(int height, int inputRows) =>
        UI.MenuHeight.ContentRows(UI.MenuHeight.Resolve(_menuHeight()), height, inputRows);

    /// <summary>The rows the performance bar took in the last draw: 1 while drawn, else 0 (the thumbnail sizing adds it, as <see cref="ToolbarRows"/>).</summary>
    public int PerfRows
    {
        get { lock (_gate) { return _perfRows; } }
    }

    /// <summary>
    /// The meters the last drawn performance bar showed whole (<see cref="PerfRow.Shown"/>, 2026-12-06, review #20), empty without one: the Status
    /// bar leaves out only what is here.
    /// </summary>
    public IReadOnlySet<string> PerfShown
    {
        get { lock (_gate) { return _perfShown; } }
    }

    /// <summary>
    /// The session's picture strip (later still on 2026-09-24): drawn <see cref="UI.PictureStrip.Rows"/> tall under a rule of
    /// its own (<see cref="StripRuleRows"/>, 2026-09-25) and over the upper rule while this answers one with pictures in it, no overlay is open, the window keeps
    /// <see cref="StripTranscriptRows"/> transcript rows over the strip and the pane, and is at least
    /// <see cref="UI.PictureStrip.MinCells"/> wide; null = none (the default). Read at each draw and on the tick, so a
    /// picture added, a step or the setting's flip shows by itself; <see cref="RedrawStrip"/> shows it at once. The
    /// highlight is drawn only while the draft is empty — typing puts the arrows back on the line, and the highlight goes.
    /// </summary>
    public Func<PictureStrip?> PictureStrip
    {
        get => _pictureStrip;
        set => _pictureStrip = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The label of the upper rule's button that closes or opens the picture strip (2026-10-03, the user's ask: the strip's ×
    /// left no way back short of another picture; a toggle since 2026-11-25, the user's ask: a click closes the strip as its ×
    /// does, and the viewer's button that sat on the strip's own rule went): drawn right of ⤡, or in its place without it
    /// (<see cref="UpperRule"/>), in <see cref="Theme.AccentSecondary"/> so it reads as something to click. Null or empty = no
    /// button (the default); the screen answers one while its strip has pictures in it, open or closed. Not drawn under an
    /// overlay, nor in a window with no room for the strip (it would bring back nothing to see). Read at each draw and on the
    /// tick; a click on it is <see cref="TryHitStripToggle"/>.
    /// </summary>
    public Func<string?> StripToggle
    {
        get => _stripToggle;
        set => _stripToggle = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Shell isolation's glyph: the toolbar's isolation item while it is on (2026-12-02), its row's and picker's value, the doctor's heading.
    /// Two cells. On the upper rule after 🕶️ from 2026-11-30 until 2026-12-02 (the user's call: the toolbar item shows it).
    /// </summary>
    public const string IsolationGlyph = "🫧";

    /// <summary>
    /// The draft row's emoji button (2026-10-11, the user's ask; the screen answers its <c>Emoji picker</c> setting):
    /// <see cref="EmojiGlyph"/> in <see cref="Theme.Hint"/> at the first input row's end, one blank before it and the last column
    /// left empty as every row's is, the draft wrapped <see cref="EmojiButtonCells"/> narrower to keep clear of it. Drawn at
    /// the idle line and on a reply's live row (<see cref="LiveRow"/>, 2026-12-05, the user's ask): not under an overlay, nor under a
    /// spinner with no live row (a slash command's wait, where a click would find no editor), nor in a window too
    /// narrow to spare the cells. False = no button (the default). Read at each layout; a click on it is
    /// <see cref="TryHitEmojiButton"/>.
    /// </summary>
    public Func<bool> EmojiButton
    {
        get => _emojiButton;
        set => _emojiButton = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The draft row's clear button (2026-12-05, the user's ask; the screen answers its <c>Clear button</c> setting): <see cref="ClearGlyph"/>
    /// in <see cref="Theme.Hint"/> before the emoji button (<c>✕ ☺</c>, so the ☺ never moves), or alone at the row's end, while there is a
    /// draft. Shown where the emoji button may be (the idle line, a reply's live row), and the first to give way in a narrow window.
    /// False = no button (the default). Read at each layout; a click on it is <see cref="TryHitClearButton"/>.
    /// </summary>
    public Func<bool> ClearButton
    {
        get => _clearButton;
        set => _clearButton = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Whether a reply's watcher has the live row up (2026-12-05): the input row's buttons show under its spinner then, a click on them
    /// reaching the live editor. False (the default) keeps them off under every spinner. Read at each layout;
    /// <see cref="RefreshInputButtons"/> asks again when it changes.
    /// </summary>
    public Func<bool> LiveRow
    {
        get => _liveRow;
        set => _liveRow = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The clear button's glyph (2026-12-05): U+2715, one cell, a text glyph <see cref="Theme.Hint"/> dims; not <see cref="CloseGlyph"/>'s ×
    /// (clearing a draft isn't closing anything). The Web UI's message box clears with the same glyph.
    /// </summary>
    public const string ClearGlyph = "✕";

    /// <summary>The cells the clear button takes from the draft's wrap: the blank before <see cref="ClearGlyph"/> and the glyph.</summary>
    public const int ClearButtonCells = 2;

    /// <summary>
    /// The emoji button's glyph (2026-10-11, the user's pick of four): the CP437 smiley, a text glyph the terminal's font draws, so
    /// <see cref="Theme.Hint"/>'s grey dims it as no colour emoji can be dimmed. One cell.
    /// </summary>
    public const string EmojiGlyph = "☺";

    /// <summary>The cells the emoji button takes from the draft's wrap: the blank before <see cref="EmojiGlyph"/> and the glyph.</summary>
    public const int EmojiButtonCells = 2;

    // The fewest cells the draft keeps for itself before the button gives way (a very narrow window).
    private const int EmojiButtonMinCells = 10;

    /// <summary>
    /// Whether the input row's buttons may show now: no overlay, and the chat editor's idle line (2026-12-06, review #43: a click works there
    /// alone) or a reply's live row (2026-12-05; always the chat editor's).
    /// </summary>
    private bool InputButtonsAllowed() => _overlay is null && (_busyLabel is null ? Volatile.Read(ref _chatRead) : _liveRow());

    // Whether the read on the row is the chat editor's (BeginInput's, 2026-12-06).
    private bool _chatRead = true;

    /// <summary>Whether a layout at <paramref name="width"/> makes room for the emoji button now (see <see cref="EmojiButton"/>).</summary>
    private bool EmojiButtonApplies(int width) =>
        InputButtonsAllowed() && InputLine.AvailableCells(width) - EmojiButtonCells >= EmojiButtonMinCells && _emojiButton();

    /// <summary>
    /// Whether a layout at <paramref name="width"/> makes room for the clear button now (see <see cref="ClearButton"/>): a draft, and room
    /// beside the emoji button when <paramref name="emoji"/>; short of room the clear button goes first.
    /// </summary>
    private bool ClearButtonApplies(int width, bool emoji) =>
        _text.Length > 0 && InputButtonsAllowed()
            && InputLine.AvailableCells(width) - (emoji ? EmojiButtonCells : 0) - ClearButtonCells >= EmojiButtonMinCells && _clearButton();

    /// <summary>The cells a draft row wraps at, at <paramref name="width"/>: <see cref="InputLine.AvailableCells"/>, less the buttons' while the last layout made room for them.</summary>
    private int InputCells(int width) =>
        InputLine.AvailableCells(width) - (_emojiShown ? EmojiButtonCells : 0) - (_clearShown ? ClearButtonCells : 0);

    /// <summary>
    /// The input row laid out again when its buttons' state changed (2026-12-05: a reply's live row came or went, <see cref="LiveRow"/>);
    /// nothing when nothing changed, so a call at both ends of a watch never blinks. Any thread.
    /// </summary>
    public void RefreshInputButtons()
    {
        lock (_gate)
        {
            RefreshGhost();
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) landed on the draft row's emoji button
    /// (2026-10-11, <see cref="EmojiButton"/>), or the cell either side of it — three cells, as the strip's × gives. False with no
    /// button drawn, the pane lifted, disabled or under an overlay, or no geometry.
    /// </summary>
    public bool TryHitEmojiButton(int x, int y)
    {
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || !_emojiShown || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            // The terminal's cursor is on the area's row _cursorRow; the button is on its first row, at the column the layout that drew
            // it put it (2026-11-02, review P7-8: the window's width now, a click just after a narrowing missed the glyph still shown).
            // Beside the clear button (2026-12-05) the blank between them is neither's: the glyph and the cell after it.
            int column = _emojiColumn;
            return y == top - _cursorRow && x >= (_clearShown ? column : column - 1) && x <= column + 1;
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) landed on the draft row's clear button
    /// (2026-12-05, <see cref="ClearButton"/>): its glyph and the cell either side alone, the glyph and the cell before it beside the
    /// emoji button (the blank between them is neither's). False as <see cref="TryHitEmojiButton"/> is.
    /// </summary>
    public bool TryHitClearButton(int x, int y)
    {
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || !_clearShown || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            int column = _clearColumn;
            return y == top - _cursorRow && x >= column - 1 && x <= (_emojiShown ? column : column + 1);
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) landed on the close × at the right of the
    /// drawn strip's rule (2026-09-28), or the cell either side — three cells, as <see cref="TryHitClose"/> gives an
    /// overlay's. The screen puts the strip away until the 🎞️ brings it back (<see cref="UI.PictureStrip.Close"/>). False with no
    /// strip or no × drawn, the pane lifted or disabled, or no geometry.
    /// </summary>
    public bool TryHitStripClose(int x, int y)
    {
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            int column = _stripCloseColumn;
            if (!_drawn || _drawnOverlay || _stripRows == 0 || column < 0 || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            // The strip's own rule is its first row, _stripRows over the upper rule.
            int rule = top - CursorDepth - 1;
            return y == rule - _stripRows && x >= column - 1 && x <= column + TextCells.Width(CloseGlyph);
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) landed on the upper rule's
    /// <see cref="FoldGlyph"/> (<see cref="UpperRule"/>) or the space either side of it. The caller does what Ctrl+O does
    /// (<see cref="ToggleToolGroups"/>, 2026-09-29; one button for the unfold and the fold ↘️ ↖️ were until then). False with
    /// no button drawn, an overlay drawn, the pane lifted or disabled, or no geometry.
    /// </summary>
    public bool TryHitFoldButton(int x, int y)
    {
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || _foldColumn < 0 || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            if (y != top - CursorDepth - 1)
            {
                return false;
            }

            return x >= _foldColumn - 1 && x <= _foldColumn + TextCells.Width(FoldGlyph);
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) landed on the upper rule's
    /// <see cref="StripToggle"/> button (2026-10-03): its cells and the space after them, and the space before them too when
    /// no ⤡ is drawn — beside ⤡ that space is ⤡'s (<see cref="TryHitFoldButton"/>). The caller closes or opens the strip
    /// (<see cref="UI.PictureStrip.Close"/>, <see cref="UI.PictureStrip.Open"/>). False as <see cref="TryHitFoldButton"/> is.
    /// </summary>
    public bool TryHitStripToggle(int x, int y)
    {
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || _stripToggleColumn < 0 || _drawnStripToggle is not { } label || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            if (y != top - CursorDepth - 1)
            {
                return false;
            }

            int from = _foldColumn < 0 ? _stripToggleColumn - 1 : _stripToggleColumn;
            return x >= from && x <= _stripToggleColumn + TextCells.Width(label);
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) landed on the session's name at the upper
    /// rule's right edge (2026-09-28, the user's ask: a double-click there renames the session, <see cref="UpperRuleParts.TitleColumn"/>),
    /// the space either side of it included. False with no title drawn, an overlay drawn, the pane lifted or disabled, or no geometry.
    /// </summary>
    public bool TryHitRuleTitle(int x, int y)
    {
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || _ruleTitleColumn < 0 || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            return y == top - CursorDepth - 1 && x >= _ruleTitleColumn - 1 && x <= _ruleTitleColumn + _ruleTitleCells;
        }
    }

    /// <summary>
    /// The lower rule's item a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) landed on (2026-11-23, the jobs group; until
    /// then one test for the processes' count and one for the update's marker), the space either side of it included, never the rule glyphs
    /// between two items. Null with none drawn there, an overlay drawn, the pane lifted or disabled, or no geometry — <see cref="TryHitRuleTitle"/>'s rules.
    /// </summary>
    public LowerRuleKind? LowerRuleItemAt(int x, int y)
    {
        if (!Enabled)
        {
            return null;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return null;
            }

            return LowerRuleItemNow(x, y, top);
        }
    }

    /// <summary><see cref="LowerRuleItemAt"/> as drawn, under a cursor at buffer row <paramref name="top"/>, a pane open or not (2026-12-18, <see cref="OffPaneHitAt"/>'s). Under the gate.</summary>
    private LowerRuleKind? LowerRuleItemNow(int x, int y, int top)
    {
        if (y != top + FirstBarRowBelowCursor - 1)
        {
            return null;
        }

        foreach (var (kind, column, cells) in _lowerItemSpans)
        {
            if (x >= column - 1 && x <= column + cells)
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>The transcript rows the window must keep over the strip and the smallest pane for the strip to be drawn.</summary>
    public const int StripTranscriptRows = 4;

    /// <summary>
    /// The rule over the strip (2026-09-25, the user's ask: the strip reads as part of the pane, not as more transcript): one
    /// row of <see cref="RuleGlyph"/> in <see cref="Theme.PaneRule"/>, the input rows' own rule, counted as a strip row so every
    /// sum that leaves room for the strip leaves room for it too.
    /// </summary>
    public const int StripRuleRows = 1;

    /// <summary>The pane rows a drawn strip takes: its rule and its <see cref="UI.PictureStrip.Rows"/>.</summary>
    public const int StripPaneRows = UI.PictureStrip.Rows + StripRuleRows;

    /// <summary>The rows the picture strip took in the last draw: <see cref="StripPaneRows"/> while drawn, else 0 (the thumbnail sizing adds it, as <see cref="ToolbarRows"/>).</summary>
    public int StripRows
    {
        get { lock (_gate) { return _stripRows; } }
    }

    /// <summary>The rows the strip takes in a window of <paramref name="width"/> × <paramref name="height"/> with <paramref name="toolbarRows"/> for the toolbar, as things stand: <see cref="PictureStrip"/>'s rule.</summary>
    private int StripRowsFor(int width, int height, int toolbarRows) =>
        _overlay is null && _pictureStrip() is { Count: > 0 } && StripFits(width, height, toolbarRows) ? StripPaneRows : 0;

    /// <summary>Whether a window of <paramref name="width"/> × <paramref name="height"/> with <paramref name="toolbarRows"/> for the toolbar has room for the strip: <see cref="StripTranscriptRows"/> kept over it and the smallest pane, and <see cref="UI.PictureStrip.MinCells"/> across.</summary>
    private static bool StripFits(int width, int height, int toolbarRows) =>
        height >= PaneRows + toolbarRows + StripPaneRows + StripTranscriptRows && width - 1 >= UI.PictureStrip.MinCells;

    /// <summary>The strip the provider answers now is not the drawn one: it came or went, changed, or its highlight did.</summary>
    private bool StripChanged()
    {
        if (StripRowsFor(Width, Height, ReservedBarRowsFor(Height)) != _stripRows)
        {
            return true;
        }

        return _stripRows > 0 && _pictureStrip() is { } strip && (strip.Version != _drawnStripVersion || (_text.Length == 0) != _drawnStripHighlight);
    }

    /// <summary>
    /// The pane again now if the strip changed (<see cref="StripChanged"/>), or the upper rule's buttons with it (the 🎞️ that
    /// a close puts there and a reopen takes away, 2026-10-03): the screen calls it after a step or a new picture so the strip
    /// follows the key, not the next tick. Nothing lifted, under a batch or a modal, or disabled.
    /// </summary>
    public void RedrawStrip()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_drawn && (StripChanged() || RuleButtonsChanged()))
            {
                Redraw();
            }
        }
    }

    /// <summary>
    /// The picture under a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) on the drawn strip (later
    /// still on 2026-09-24): its id, for the double-click that opens it. False off the strip's rows or tiles, with no
    /// strip drawn, when the pane is lifted, or when the console cannot say where the cursor is. The strip's rows sit
    /// right over the upper rule, which is one row over the area's first row.
    /// </summary>
    public bool TryHitStrip(int x, int y, out int id)
    {
        id = -1;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || _stripRows == 0 || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            // The tiles are the rows between the strip's own rule and the upper rule.
            int rule = top - CursorDepth - 1;
            if (y < rule - _stripRows + StripRuleRows || y >= rule)
            {
                return false;
            }

            foreach (var span in _stripSpans)
            {
                if (x >= span.Col && x < span.Col + span.Width)
                {
                    id = span.Id;
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) landed on the drawn strip's
    /// <see cref="UI.PictureStrip.MoreLeft"/> or <see cref="UI.PictureStrip.MoreRight"/> (2026-10-10, the user's ask: the arrows
    /// step through the pictures): <paramref name="step"/> −1 for ‹, +1 for ›, what ← / → on an empty line pass. The glyph is on
    /// the middle row; its column on any of the strip's rows counts, so the one cell is a target as tall as the strip. False as
    /// <see cref="TryHitStrip"/> is, and where no arrow is drawn.
    /// </summary>
    public bool TryHitStripArrow(int x, int y, out int step)
    {
        step = 0;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || _stripRows == 0 || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            int rule = top - CursorDepth - 1;
            if (y < rule - _stripRows + StripRuleRows || y >= rule)
            {
                return false;
            }

            step = x == _stripArrows.Left ? -1 : x == _stripArrows.Right ? 1 : 0;
            return step != 0 && x >= 0;
        }
    }

    /// <summary>
    /// The window height less the toolbar's row when <see cref="Toolbar"/> answers one: what an
    /// overlay host lays out against (the menus, the info and folder panes, the completion list),
    /// since <see cref="MaxOverlayRows"/> and <see cref="MaxInputRows"/> are counted over the rows
    /// the toolbar leaves. The provider, not the drawn count: the host lays out BEFORE the draw. The Hints bar's row is counted
    /// whenever it may have one (2026-10-14, <see cref="ReservedBarRows"/>): every pane brings its keys, so the bar is up with it.
    /// </summary>
    public int LayoutHeight => Height - ReservedBarRowsFor(Height);

    /// <summary>
    /// The rows the Hints bar takes in a window of <paramref name="height"/> (2026-10-14): one while <see cref="HintsBar"/> is not
    /// <c>off</c>, the window keeps a transcript row over the smallest pane, and the bar is <c>always</c>, has a hint, or holds the
    /// row it was drawn with and no collapse is due; else none. First in the short window's chain: the other bars give way to it.
    /// </summary>
    private int HintsRowsFor(int height)
    {
        if (HintsReservedFor(height) == 0)
        {
            return 0;
        }

        return HintsBarMode.Resolve(_hintsBar()) == HintsBarStyle.Always || HintsText() is not null || (_hintsRows > 0 && !_hintsCollapseDue) ? 1 : 0;
    }

    /// <summary>The row the Hints bar may take in a window of <paramref name="height"/> (2026-10-14): one while enabled, not <c>off</c>, and the window keeps a transcript row over the smallest pane.</summary>
    private int HintsReservedFor(int height) =>
        Enabled && HintsBarMode.Resolve(_hintsBar()) != HintsBarStyle.Off && height >= PaneRows + 2 ? 1 : 0;

    /// <summary>The rows the toolbar takes in a window of <paramref name="height"/> over <paramref name="hints"/> Hints bar rows: one when <see cref="Toolbar"/> answers and the window keeps a transcript row over the smallest pane and them, else none.</summary>
    private int ToolbarRowsFor(int height, int hints) => _toolbar() is not null && height >= PaneRows + 2 + hints ? 1 : 0;

    /// <summary>The rows the performance bar takes in a window of <paramref name="height"/>: one when <see cref="Perf"/> answers and the window keeps a transcript row over the smallest pane, the Hints bar and the toolbar, else none.</summary>
    private int PerfRowsFor(int height, int hints) => _perf(Math.Max(1, Width - 1)) is not null && height >= PaneRows + 2 + hints + ToolbarRowsFor(height, hints) ? 1 : 0;

    /// <summary>The rows the home bar takes in a window of <paramref name="height"/> (2026-10-12): one when <see cref="Home"/> answers and the window keeps a transcript row over the smallest pane and the other bars, else none.</summary>
    private int HomeRowsFor(int height, int hints) => _home(Math.Max(1, Width - 1)) is not null && height >= PaneRows + 2 + hints + ToolbarRowsFor(height, hints) + PerfRowsFor(height, hints) ? 1 : 0;

    /// <summary>The rows under the lower rule but the Status bar in a window of <paramref name="height"/>, the Hints bar's counted while it may have one.</summary>
    private int ReservedBarRowsFor(int height)
    {
        int hints = HintsReservedFor(height);
        return hints + ToolbarRowsFor(height, hints) + PerfRowsFor(height, hints) + HomeRowsFor(height, hints);
    }

    /// <summary>The rows under the lower rule but the Status bar as last drawn.</summary>
    private int BarRows => _hintsRows + _toolbarRows + _perfRows + _homeRows;

    /// <summary>
    /// The Hints bar's text now (2026-10-14, the ladder, <see cref="HintsBarMode.Pick"/>): the kill switch's alert (a flash stays on the
    /// Status bar), then at rest the armed prompt, a custom command's argument hint while no pane is open (2026-12-24: it hid the pane's keys), then an open pane's keys, then the address under the pointer (2026-11-01, only while
    /// the row is already up or always shown: a hover never summons it), then at rest the keys' lead; null for none.
    /// </summary>
    private string? HintsText() => HintsBarMode.Pick(
        _alertHint is { } alert && !_alertFlash ? alert : null,
        _busyLabel is null ? _armedHint() ?? (_overlay is null ? _argumentHint : null) : null,
        _overlay is { } open ? MenuFilter.Fitted(Spaced(open.Hint), Math.Max(1, Width - 1)) : null,
        _hintsRows > 0 || HintsBarMode.Resolve(_hintsBar()) == HintsBarStyle.Always ? _linkHint : null,
        _busyLabel is null ? _keysHint() : null);

    /// <summary>An open pane's keys stand on the Status bar (the hint row's way): a pane is open and the Hints bar has no row (2026-10-14).</summary>
    private bool OverlayOnStatus => _overlay is not null && _hintsRows == 0;

    /// <summary>
    /// A short glyph after the trailer, <see cref="MarkSeparator"/> between, drawn in
    /// <see cref="Theme.TrailerMark"/> and never cut — the trailer's text is cut ahead of it; read
    /// like <see cref="Trailer"/>; empty = none. The screen puts the reasoning glyph there.
    /// </summary>
    public Func<string> TrailerMark
    {
        get => _trailerMark;
        set => _trailerMark = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The Status bar's KV cache item (2026-12-05, the user's ask: a section of its own, where <see cref="HintSlot.Kv"/> stands): the
    /// embedded model's precision, <c>8-bit</c>, read as the row is drawn; empty = none, and the part is left out. <c>KvLead</c> from
    /// 2026-12-04 until then, the precision the model's name started with.
    /// </summary>
    public Func<string> StatusKv
    {
        get => _statusKv;
        set => _statusKv = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The ghost text on the empty input row: drawn dim after the glyph while the draft is empty,
    /// the pane idle (no spinner) and no overlay open — never in an overlay's input slot — and
    /// gone with the first key; empty = none (the default). Cut to the row (<see cref="PlaceholderRow"/>).
    /// The screen puts <c>Type a message, or /help · /settings · /tools · /usage</c> there. Disabled: nothing.
    /// </summary>
    public string Placeholder
    {
        get => _placeholder;
        set => _placeholder = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The commands after <see cref="Placeholder"/>'s lead (2026-12-12, the user's ask: fill the empty row with more of them, others each time):
    /// at most <see cref="GhostTailMax"/>, whole ones that fit, drawn as <c> · /cmd</c> (<see cref="PlaceholderRow(string, IReadOnlyList{string}, int, int, bool)"/>).
    /// Each showing of the ghost (the row going from not showing it to showing it) starts where the last one stopped and wraps; a redraw or a
    /// resize refits from the same start. Empty = the lead alone (plan mode's ghosts).
    /// </summary>
    public IReadOnlyList<string> PlaceholderTail
    {
        get => _placeholderTail;
        set => _placeholderTail = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Whether the empty row shows <see cref="Placeholder"/> and its tail at all (2026-12-14, the user's ask: <c>Interface › Input ghost</c>); false
    /// keeps the row clean, plan mode's ghosts too. True (the default). Read at each draw, so a flip in the settings pane shows when it closes.
    /// </summary>
    public Func<bool> GhostShown
    {
        get => _ghostShown;
        set => _ghostShown = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Where the first showing of a run starts in <see cref="PlaceholderTail"/>, given its count (2026-12-12): a random place; tests pin 0.</summary>
    public Func<int, int> GhostStart { get; set; } = count => Random.Shared.Next(count);

    /// <summary>The most commands the ghost's tail shows (2026-12-12, the user's cap: a full row felt like a lot). Pinned.</summary>
    public const int GhostTailMax = 3;

    /// <summary>
    /// Whether the draft the pane draws is empty (2026-09-20): the text of the last
    /// <see cref="ShowInput"/>, emptied by a commit or a clear. What the screen's splash hint reads
    /// from its <see cref="Hint"/> func — under the pane's lock on the tick, which is reentrant —
    /// so the row says <c>← → slideshow</c> only while an arrow would walk the pictures.
    /// A disabled pane has no draft of its own: true.
    /// </summary>
    public bool DraftEmpty
    {
        get { lock (_gate) { return _text.Length == 0; } }
    }

    /// <summary>Between the strip and the rest of the hint row (and the spinner's text and an overlay's hint, <see cref="BusyRow"/>).</summary>
    public const string HintSeparator = " · ";

    /// <summary>The least blanks between the hint row's text and the trailer.</summary>
    public const int TrailerGap = 2;

    /// <summary>Between the trailer's text and its mark.</summary>
    public const string MarkSeparator = " ";

    /// <summary>
    /// The least cells the model's name is cut to (2026-09-28, the user's call, sixteen; eight since later on 2026-10-12, the user's
    /// ask: the model's name and the working directory collapse to make room for anything else on the hint row and the toolbar): a
    /// name that does not fit is cut down to this, and with less room it goes, its reasoning mark with it (<see cref="FitName"/>).
    /// Until then the name kept sixteen and the text on its left was cut instead.
    /// </summary>
    public const int TrailerMinCells = 8;

    /// <summary>
    /// <paramref name="name"/> in <paramref name="room"/> cells (later on 2026-10-12): whole when it fits, cut (<see cref="Fit"/>) when
    /// the room is <see cref="TrailerMinCells"/> or more, else nothing — it collapses for what stands beside it. Pure.
    /// </summary>
    public static string FitName(string name, int room) =>
        TextCells.Width(name) <= room ? name : room >= TrailerMinCells ? Fit(name, room) : "";

    /// <summary>
    /// <paramref name="path"/> in <paramref name="room"/> cells (later on 2026-10-12, <see cref="FitName"/>'s rule): whole when it fits
    /// (a short one too, under <see cref="ToolbarPathMinCells"/>), cut from the front (<see cref="FitTail"/>) when the room is
    /// <see cref="ToolbarPathMinCells"/> or more, else nothing. Pure.
    /// </summary>
    public static string FitPath(string path, int room) =>
        path.Length == 0 || room < 1 ? "" : TextCells.Width(path) <= room ? path : room >= ToolbarPathMinCells ? FitTail(path, room) : "";

    /// <summary>The least blanks between the toolbar's strip and its path.</summary>
    public const int ToolbarGap = 2;

    /// <summary>The least cells the toolbar's path is drawn in: fewer and the path goes, as <c>SidekickApp.BannerPathMinCells</c> drops the banner's (2026-09-18).</summary>
    public const int ToolbarPathMinCells = 8;

    /// <summary>
    /// The toolbar of <paramref name="cells"/> (2026-09-21): <paramref name="strip"/> from column 0
    /// (cut to the row, <see cref="Fit"/>), <paramref name="path"/> ending on the last cell, cut
    /// from the front (<see cref="FitTail"/>) to the room <see cref="ToolbarGap"/> leaves after the
    /// strip — none under <see cref="ToolbarPathMinCells"/>, and the strip stands alone. Pinned.
    /// </summary>
    public static string ToolbarRow(string strip, string path, int cells) => ToolbarRow(strip, path, "", cells);

    /// <summary>
    /// <see cref="ToolbarRow(string, string, int)"/> with the model's name at the right edge (2026-10-12, the user's ask: the Tool bar's
    /// <c>Model name</c>, after the path by default): the name on the last cells, cut to half the row and to what the strip leaves,
    /// the path ahead of it behind <see cref="ToolbarModelSeparator"/>, cut from the front to what is left; the name alone without a
    /// path. Pinned.
    /// </summary>
    public static string ToolbarRow(string strip, string path, string model, int cells) => ToolbarRow(strip, path, model, "", cells);

    /// <summary><see cref="ToolbarRow(string, string, string, int)"/> with the model's reasoning <paramref name="mark"/> after its name (later on 2026-10-12), never cut while the name has a cell. Pinned.</summary>
    public static string ToolbarRow(string strip, string path, string model, string mark, int cells)
    {
        ArgumentNullException.ThrowIfNull(strip);
        return LayToolbar(new ToolbarParts(strip, path, null, model, -1, mark), cells, spaced: true).Row(cells);
    }

    /// <summary>
    /// The model's name and its <paramref name="mark"/> in <paramref name="room"/> cells (later on 2026-10-12): the name fitted ahead of
    /// the mark as <see cref="FitName"/> fits it, as <see cref="Trail"/> fits the hint row's; empty — the mark gone too — when the name
    /// collapses, or for no name.
    /// </summary>
    private static string NameAndMark(string model, string mark, int room)
    {
        if (room < 1 || model.Length == 0)
        {
            return "";
        }

        int markCells = mark.Length == 0 ? 0 : TextCells.Width(mark) + MarkSeparator.Length;
        string name = FitName(model, room - markCells);
        return name.Length == 0 ? "" : TrailerText(name, mark);
    }

    /// <summary>Between the toolbar's path and the model's name after it (2026-10-12). Pinned.</summary>
    public const string ToolbarModelSeparator = " · ";

    /// <summary>
    /// A run of the laid toolbar (2026-10-13): glyphs side by side (<paramref name="Off"/> their places on the slab, from 0), the path,
    /// or the model's name and mark. (A right group's glyphs cut short had a <c>+N</c> lead until later that day, when the user had the
    /// glyphs a narrow row leaves off simply go, as the home bar's chips do.)
    /// </summary>
    private readonly record struct ToolbarRun(ToolbarItemKind Kind, string Text, IReadOnlyList<int> Off, string Mark = "");

    /// <summary>A run where it was drawn (2026-10-13): its text's first column and its cells.</summary>
    private readonly record struct ToolbarPlaced(ToolbarItemKind Kind, string Text, int Column, int Cells, string Mark);

    /// <summary>
    /// The toolbar laid out in its cells (2026-10-12; two groups since 2026-10-13): the runs pinned left from column 0 and the ones
    /// pinned right ending on the last cell, <see cref="ToolbarGap"/> at least between.
    /// </summary>
    private readonly record struct ToolbarLaid(IReadOnlyList<ToolbarRun> Left, IReadOnlyList<ToolbarRun> Right)
    {
        /// <summary>The left group's text.</summary>
        public string LeftText => JoinRuns(Left);

        /// <summary>The right group's text.</summary>
        public string RightText => JoinRuns(Right);

        /// <summary>The whole row of <paramref name="cells"/>: the left group, blanks, the right group ending on the last cell.</summary>
        public string Row(int cells)
        {
            string left = LeftText;
            string right = RightText;
            return right.Length == 0 ? left : left + new string(' ', Math.Max(0, cells - TextCells.Width(left) - TextCells.Width(right))) + right;
        }

        /// <summary>Each run with its first column in a row of <paramref name="cells"/>, the left group's then the right's.</summary>
        public IEnumerable<(ToolbarRun Run, int Column, string Before)> Placed(int cells)
        {
            int column = 0;
            for (int i = 0; i < Left.Count; i++)
            {
                string before = i == 0 ? "" : RunSeparator(Left[i - 1], Left[i]);
                column += TextCells.Width(before);
                yield return (Left[i], column, before);
                column += TextCells.Width(Left[i].Text);
            }

            string right = RightText;
            int start = right.Length == 0 ? column : Math.Max(column, cells - TextCells.Width(right));
            for (int i = 0; i < Right.Count; i++)
            {
                string before = i == 0 ? new string(' ', start - column) : RunSeparator(Right[i - 1], Right[i]);
                column += TextCells.Width(before);
                yield return (Right[i], column, before);
                column += TextCells.Width(Right[i].Text);
            }
        }
    }

    /// <summary>
    /// Between two runs of a group: <see cref="ToolbarModelSeparator"/> between two texts (the path, the name and since 2026-12-05 the KV
    /// cache), else one blank (2026-10-13); a blank either side of a divider (later that day).
    /// </summary>
    private static string RunSeparator(ToolbarRun before, ToolbarRun after) =>
        IsText(before.Kind) && IsText(after.Kind) ? ToolbarModelSeparator : " ";

    private static bool IsText(ToolbarItemKind kind) => kind is ToolbarItemKind.Path or ToolbarItemKind.Model or ToolbarItemKind.Kv;

    /// <summary>
    /// <paramref name="runs"/> without a divider the squeeze left at either end or beside another (later on 2026-10-13, the shared
    /// rule: a divider stands only between two drawn items).
    /// </summary>
    private static List<ToolbarRun> TrimDividers(List<ToolbarRun> runs)
    {
        var kept = new List<ToolbarRun>(runs.Count);
        foreach (var run in runs)
        {
            if (run.Kind == ToolbarItemKind.Divider && (kept.Count == 0 || kept[^1].Kind == ToolbarItemKind.Divider))
            {
                continue;
            }

            kept.Add(run);
        }

        while (kept.Count > 0 && kept[^1].Kind == ToolbarItemKind.Divider)
        {
            kept.RemoveAt(kept.Count - 1);
        }

        return kept;
    }

    private static string JoinRuns(IReadOnlyList<ToolbarRun> runs)
    {
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < runs.Count; i++)
        {
            text.Append(i == 0 ? "" : RunSeparator(runs[i - 1], runs[i])).Append(runs[i].Text);
        }

        return text.ToString();
    }

    /// <summary>
    /// <paramref name="toolbar"/> laid out in <paramref name="cells"/> (2026-10-12; two groups since 2026-10-13, the user's ask). What
    /// gives way when the row is too narrow, in the user's order: the model's name and the path first, wherever they are pinned — the
    /// name fitted (<see cref="NameAndMark"/>, half the row at most at the right) to what everything but the path leaves, then the path
    /// (<see cref="FitPath"/>) to what is left, each collapsing under eight cells; then the right group, from its inner end (whole runs
    /// go, a glyph run keeping its outer glyphs); then the left group from its inner end (<see cref="FitStrip"/>). What gives way leaves
    /// nothing behind (later on 2026-10-13, the user's call: no <c>+N</c>).
    /// <paramref name="spaced"/>: the glyphs already carry <see cref="TextCells.SpaceSelectorSequences"/>' blanks.
    /// </summary>
    private static ToolbarLaid LayToolbar(ToolbarParts toolbar, int cells, bool spaced = false)
    {
        string Space(string s) => spaced ? s : TextCells.SpaceSelectorSequences(s, TextCells.NarrowSelectorSequences);
        var left = Runs(toolbar.Left ?? [], Space);
        var right = Runs(toolbar.Right ?? [], Space);

        // The name first, in what all but the path leaves; then the path in what is left (the path collapses first, as it always did).
        bool nameRight = right.Any(r => r.Kind == ToolbarItemKind.Model);
        FitText(ToolbarItemKind.Model, (run, room) => NameAndMark(run.Text, run.Mark, nameRight ? Math.Min(Math.Max(1, cells / 2), room) : room), withoutPath: true);
        FitText(ToolbarItemKind.Path, (run, room) => FitPath(run.Text, room), withoutPath: false);
        left = TrimDividers(left);
        right = TrimDividers(right);

        int leftCells = TextCells.Width(JoinRuns(left));
        if (right.Count > 0)
        {
            int room = cells - leftCells - (left.Count == 0 ? 0 : ToolbarGap);
            right = room < 1 ? [] : TrimDividers(FitRight(right, room));
        }

        if (right.Count == 0 && leftCells > cells)
        {
            left = TrimDividers(FitLeft(left, cells));
        }

        return new ToolbarLaid(left, right);

        // A text run fitted to the room the rest of the row leaves it (a stand-in of one cell measures where it goes); gone when empty.
        void FitText(ToolbarItemKind kind, Func<ToolbarRun, int, string> fit, bool withoutPath)
        {
            foreach (var group in new[] { left, right })
            {
                int at = group.FindIndex(r => r.Kind == kind);
                if (at < 0)
                {
                    continue;
                }

                var run = group[at];
                group[at] = run with { Text = "x", Mark = "" };
                int rest = Measure(withoutPath) - 1;
                string text = fit(run, cells - rest);
                if (text.Length == 0)
                {
                    group.RemoveAt(at);
                }
                else
                {
                    group[at] = run with { Text = text };
                }
            }
        }

        int Measure(bool withoutPath)
        {
            var l = withoutPath ? left.Where(r => r.Kind != ToolbarItemKind.Path).ToList() : left;
            var r = withoutPath ? right.Where(r => r.Kind != ToolbarItemKind.Path).ToList() : right;
            int width = TextCells.Width(JoinRuns(l)) + TextCells.Width(JoinRuns(r));
            return width + (l.Count > 0 && r.Count > 0 ? ToolbarGap : 0);
        }
    }

    /// <summary>The items as runs: glyphs side by side one run (spaced, their slabs counted from 0 within it), the path and the name one each, empties dropped.</summary>
    private static List<ToolbarRun> Runs(IReadOnlyList<ToolbarItem> items, Func<string, string> space)
    {
        var runs = new List<ToolbarRun>();
        var glyphs = new List<string>();
        var off = new List<int>();
        foreach (var item in items)
        {
            if (string.IsNullOrEmpty(item.Text))
            {
                continue;
            }

            if (item.Kind == ToolbarItemKind.Glyph)
            {
                if (item.Off)
                {
                    off.Add(glyphs.Count);
                }

                glyphs.Add(item.Text);
                continue;
            }

            Flush();
            runs.Add(new ToolbarRun(item.Kind, item.Text, [], item.Mark ?? ""));   // a divider a run of its own (later on 2026-10-13)
        }

        Flush();
        return runs;

        void Flush()
        {
            if (glyphs.Count > 0)
            {
                runs.Add(new ToolbarRun(ToolbarItemKind.Glyph, space(string.Join(' ', glyphs)), off.ToList()));
            }

            glyphs.Clear();
            off.Clear();
        }
    }

    /// <summary>
    /// The right group in <paramref name="room"/> cells (2026-10-13): whole runs kept from its outer (right) end; the first that does not
    /// fit is a glyph run's outer glyphs, a path cut from the front, or gone — and everything before it goes.
    /// </summary>
    private static List<ToolbarRun> FitRight(List<ToolbarRun> runs, int room)
    {
        if (TextCells.Width(JoinRuns(runs)) <= room)
        {
            return runs;
        }

        var kept = new List<ToolbarRun>();
        for (int i = runs.Count - 1; i >= 0; i--)
        {
            var candidate = new List<ToolbarRun> { runs[i] };
            candidate.AddRange(kept);
            if (TextCells.Width(JoinRuns(candidate)) <= room)
            {
                kept = candidate;
                continue;
            }

            int left = room - (kept.Count == 0 ? 0 : TextCells.Width(JoinRuns(kept)) + TextCells.Width(RunSeparator(runs[i], kept[0])));
            var cut = runs[i].Kind switch
            {
                ToolbarItemKind.Glyph => FitStripTail(runs[i], left),
                ToolbarItemKind.Path when FitPath(runs[i].Text, left) is { Length: > 0 } path => runs[i] with { Text = path, Mark = path.EndsWith(runs[i].Mark, StringComparison.Ordinal) ? runs[i].Mark : "" },
                _ => (ToolbarRun?)null,
            };
            if (cut is { } shown)
            {
                kept.Insert(0, shown);
            }

            break;
        }

        return kept;
    }

    /// <summary>The left group alone in <paramref name="cells"/> (2026-10-13): whole runs from column 0; the first that does not fit a glyph run's first glyphs (<see cref="FitStrip"/>), a path or a name cut, or gone; nothing after it.</summary>
    private static List<ToolbarRun> FitLeft(List<ToolbarRun> runs, int cells)
    {
        var kept = new List<ToolbarRun>();
        foreach (var run in runs)
        {
            var candidate = new List<ToolbarRun>(kept) { run };
            if (TextCells.Width(JoinRuns(candidate)) <= cells)
            {
                kept = candidate;
                continue;
            }

            int room = cells - (kept.Count == 0 ? 0 : TextCells.Width(JoinRuns(kept)) + TextCells.Width(RunSeparator(kept[^1], run)));
            string text = room < 1 ? "" : run.Kind switch
            {
                ToolbarItemKind.Glyph => FitStrip(run.Text, room),
                ToolbarItemKind.Path => FitPath(run.Text, room),
                ToolbarItemKind.Divider => "",
                ToolbarItemKind.Kv => "",   // the KV cache goes whole, never cut (2026-12-05)
                _ => NameAndMark(run.Text, "", room),
            };
            if (text.Length > 0)
            {
                kept.Add(run with { Text = text, Mark = text.EndsWith(run.Mark, StringComparison.Ordinal) ? run.Mark : "" });
            }

            break;
        }

        return kept;
    }

    /// <summary>
    /// A glyph run of the right group in <paramref name="cells"/> (2026-10-13): its last glyphs, the ones left off gone (behind a <c>+N</c>
    /// until later that day, the user's call), the slabs counted on from the first kept; null when not even one glyph fits.
    /// </summary>
    private static ToolbarRun? FitStripTail(ToolbarRun run, int cells)
    {
        string[] glyphs = run.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int keep = glyphs.Length - 1; keep > 0; keep--)
        {
            string text = string.Join(' ', glyphs, glyphs.Length - keep, keep);
            if (TextCells.Width(text) <= cells)
            {
                int dropped = glyphs.Length - keep;
                return run with { Text = text, Off = run.Off.Where(i => i >= dropped).Select(i => i - dropped).ToList() };
            }
        }

        return null;
    }

    /// <summary>
    /// The hint row with <paramref name="trailer"/> on its last cell: the trailer cut to half of
    /// <paramref name="cells"/> at most, <paramref name="left"/> cut ahead of the gap, blanks
    /// between; with no trailer, <paramref name="left"/> fitted as before. Pinned.
    /// </summary>
    public static string PinRight(string left, string trailer, int cells) => PinRight(left, trailer, "", cells);

    /// <summary>
    /// <see cref="PinRight(string, string, int)"/> with <paramref name="mark"/> after the trailer's
    /// text (<see cref="Trail"/>): the mark is never cut, the text is cut ahead of it. Pinned.
    /// </summary>
    public static string PinRight(string left, string trailer, string mark, int cells)
    {
        ArgumentNullException.ThrowIfNull(left);
        string right = Trail(trailer, mark, cells, TextCells.Width(left));
        if (right.Length == 0)
        {
            return Fit(left, cells);
        }

        int rightCells = TextCells.Width(right);
        string fitted = Fit(left, cells - rightCells - TrailerGap);
        return fitted + new string(' ', cells - TextCells.Width(fitted) - rightCells) + right;
    }

    /// <summary>
    /// The right part of a hint row of <paramref name="cells"/>: <paramref name="trailer"/> and its <paramref name="mark"/> in half the
    /// row at most, giving way to <paramref name="leftCells"/>, the uncut width of what stands on its left (2026-09-28, the user's
    /// picture: an overlay's hint cut while a long model name kept its half), and <see cref="TrailerGap"/>. The name is fitted ahead of
    /// the mark as <see cref="FitName"/> fits it: whole, cut to <see cref="TrailerMinCells"/> at least, or gone with its mark — since
    /// later on 2026-10-12 (the user's ask) it collapses for the left rather than cutting it. None on the left (the default) is the
    /// half alone. Pinned.
    /// </summary>
    public static string Trail(string trailer, string mark, int cells, int leftCells = 0)
    {
        ArgumentNullException.ThrowIfNull(trailer);
        ArgumentNullException.ThrowIfNull(mark);
        int markCells = mark.Length == 0 ? 0 : TextCells.Width(mark) + MarkSeparator.Length;
        int room = Math.Min(cells / 2, cells - leftCells - TrailerGap);
        if (trailer.Length == 0)
        {
            return TextCells.Width(mark) <= room ? mark : "";   // a mark with no name, where it fits
        }

        string name = FitName(trailer, room - markCells);
        return name.Length == 0 ? "" : TrailerText(name, mark);
    }

    /// <summary>
    /// The trailer's text and its mark with <see cref="MarkSeparator"/> between; either alone when
    /// the other is empty. Pinned.
    /// </summary>
    public static string TrailerText(string trailer, string mark)
    {
        ArgumentNullException.ThrowIfNull(trailer);
        ArgumentNullException.ThrowIfNull(mark);
        return trailer.Length == 0 ? mark : mark.Length == 0 ? trailer : trailer + MarkSeparator + mark;
    }

    /// <summary>
    /// The hint row's text: <paramref name="rest"/> behind the <paramref name="lead"/> (the strip)
    /// when there is one; either alone when the other is empty. Pinned.
    /// </summary>
    public static string HintRow(string lead, string rest)
    {
        ArgumentNullException.ThrowIfNull(lead);
        ArgumentNullException.ThrowIfNull(rest);
        return lead.Length == 0 ? rest : rest.Length == 0 ? lead : lead + HintSeparator + rest;
    }

    /// <summary>The strip with its separator, ahead of the spinner; empty without one. Pinned.</summary>
    public static string StripPrefix(string strip)
    {
        ArgumentNullException.ThrowIfNull(strip);
        return strip.Length == 0 ? "" : strip + HintSeparator;
    }

    /// <summary>The counted flow row (tests).</summary>
    public int FlowRow
    {
        get
        {
            lock (_gate)
            {
                return _row;
            }
        }
    }

    /// <summary>The counted flow column (tests).</summary>
    public int FlowColumn
    {
        get
        {
            lock (_gate)
            {
                return _col;
            }
        }
    }

    /// <summary>The padding rows drawn above the pane by the last redraw (tests).</summary>
    public int Padding
    {
        get
        {
            lock (_gate)
            {
                return _pad;
            }
        }
    }

    /// <summary>The pane's rows as the last redraw laid them out, rules, bars and all: the window's height less it is the upper rule's row, the scroll's row over it aside (tests, 2026-10-14).</summary>
    public int DrawnRows
    {
        get
        {
            lock (_gate)
            {
                return _paneRows;
            }
        }
    }

    /// <summary>The overlay's rows drawn by the last redraw — its content and the held height's blank rows under it (2026-10-14) — 0 without one (tests).</summary>
    public int OverlayRows
    {
        get
        {
            lock (_gate)
            {
                return _overlayRows;
            }
        }
    }

    /// <summary>An overlay is on the pane in place of the input row; a closed one a held visit keeps drawn isn't (2026-12-20).</summary>
    public bool OverlayOpen
    {
        get
        {
            lock (_gate)
            {
                return PaneOpenLocked;
            }
        }
    }

    /// <summary>The open overlay keeps the input rows under its content (tests).</summary>
    public bool OverlayHasInput
    {
        get
        {
            lock (_gate)
            {
                return _overlay is { Input: true };
            }
        }
    }

    // ── The live slot ───────────────────────────────────────────────────────

    /// <summary>A reply is open in the live slot (set and not yet committed or discarded).</summary>
    public bool LiveOpen
    {
        get
        {
            lock (_gate)
            {
                return _live is not null;
            }
        }
    }

    /// <summary>The live rows drawn above the padding by the last redraw (tests).</summary>
    public int LiveRows
    {
        get
        {
            lock (_gate)
            {
                return _liveRows;
            }
        }
    }

    /// <summary>The lines of the live content already committed into the flow because the block outgrew the screen (tests).</summary>
    public int LiveCommitted
    {
        get
        {
            lock (_gate)
            {
                return _liveCommitted;
            }
        }
    }

    // ── The alternate buffer and the scroll ─────────────────────────────────

    /// <summary>
    /// Enters the alternate screen buffer (the shell's screen is kept for <see cref="Close"/>) with
    /// the flow at its top: the screen's start, before the banner. Disabled, or already in it: nothing.
    /// </summary>
    public void Open()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_inAlternate)
            {
                return;
            }

            _inner.Write(EnterAlternate);
            _inAlternate = true;
            SyncPageBackgroundLocked();
            _row = 0;
            _col = 0;
            _lineFull = false;
            _blank = true;
            _builtWidth = Width;
            _builtHeight = Height;
            DiagnosticLog.Debug(Category, AlternateEnteredLogLine(Width, Height));
        }
    }

    /// <summary><c>Alternate buffer entered (240×60)</c>. Pinned.</summary>
    public static string AlternateEnteredLogLine(int width, int height) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Alternate buffer entered ({width}×{height})");

    public const string AlternateLeftLogLine = "Alternate buffer left";

    /// <summary><c>Resized 240×60 → 200×50</c>: the screen rebuilt from the store. Pinned.</summary>
    public static string ResizedLogLine(int fromWidth, int fromHeight, int width, int height) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Resized {fromWidth}×{fromHeight} → {width}×{height}");

    /// <summary>The transcript region shows an earlier window of the store, the pane pinned under it.</summary>
    public bool Scrolled
    {
        get
        {
            lock (_gate)
            {
                return _top >= 0;
            }
        }
    }

    /// <summary>The store row on the region's first row while scrolled, −1 at the bottom (tests).</summary>
    public int ScrollTop
    {
        get
        {
            lock (_gate)
            {
                return _top;
            }
        }
    }

    /// <summary>The rows the pane keeps of the transcript, at the window's width (tests).</summary>
    public int StoredRows
    {
        get
        {
            lock (_gate)
            {
                return _store.Rows(Width).Count;
            }
        }
    }

    /// <summary>
    /// The rows under the region's last row while scrolled — the store's, and the live block's not
    /// yet committed (a reply streams on below while the user reads) — 0 at the bottom.
    /// </summary>
    public int RowsBelow
    {
        get
        {
            lock (_gate)
            {
                return RowsBelowLocked();
            }
        }
    }

    /// <summary>Scrolls the region by <paramref name="pages"/> pages (a page = the region's rows less one; negative = up, towards the start).</summary>
    public void ScrollPage(int pages) => ScrollBy(pages * Math.Max(1, ScrolledRegionRows - 1));

    /// <summary>The rows a wheel notch scrolls: Windows' own lines-per-notch default (<c>InfoPane.WheelLines</c> is the pane's own).</summary>
    public const int WheelRows = 3;

    /// <summary>Scrolls the region by <paramref name="notches"/> wheel notches (positive = away from the user = up, towards the start), <see cref="WheelRows"/> rows each.</summary>
    public void ScrollWheel(int notches) => ScrollBy(-notches * WheelRows);

    /// <summary>
    /// Scrolls the region by <paramref name="rows"/> (negative = up, towards the start), clamped to
    /// the store: a store no taller than the region never leaves the bottom, and a scroll down
    /// that reaches the last row is the bottom again (the flow written back, the live block shown).
    /// While the pane is lifted (a batch, a modal) only the anchor moves; the next draw paints it.
    /// Disabled: nothing.
    /// </summary>
    public void ScrollBy(int rows)
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (!ScrollTargetLocked(out int max, out int bottomTop, out int liveShown))
            {
                return;
            }

            // From the row on top at the bottom when a live block pushed it past max (2026-11-02, review P1-1: from max, a tall live block's
            // push skipped the store rows it hid, and MoveTopLocked's hold for them was out of a scroll's reach). With none, the bottom's
            // top is a row over max (its region has no scroll row), and max keeps a step of n rows at the window's foot.
            int current = _top >= 0 ? _top : Math.Max(max, bottomTop);
            MoveTopLocked(Math.Clamp(current + rows, 0, max), Math.Sign(rows), max, bottomTop, liveShown);
        }
    }

    /// <summary>
    /// What a scroll moves over (2026-11-02, the review: PgUp, Ctrl+Home and the jumps each measured it, the store alone): the scrolled
    /// region's last top (<paramref name="max"/>), the store row on the region's top at the bottom (<paramref name="bottomTop"/>, pushed
    /// down by the live block's rows drawn under the store's) and those rows (<paramref name="liveShown"/>). False at the bottom when the
    /// store and the live rows fit: nothing to scroll to.
    /// </summary>
    private bool ScrollTargetLocked(out int max, out int bottomTop, out int liveShown)
    {
        int count = _store.Rows(Width).Count;
        int bottomRegion = RegionRows(_paneRows - _scrollRows);
        liveShown = _live is null ? 0 : _top < 0 ? _liveCount : Math.Min(_liveCount, bottomRegion);
        max = Math.Max(0, count - ScrolledRegionRows);
        bottomTop = Math.Max(0, count + liveShown - bottomRegion);
        return _top >= 0 || !FitsAtTheBottom(count + liveShown);
    }

    /// <summary>
    /// The region's top moved to store row <paramref name="top"/> (2026-11-02, shared by every scroll): at or past the last window it is the
    /// bottom — a find holds the window (2026-10-07), and a move up from the bottom to a row the live block pushed above the screen holds
    /// it too (the bottom would show nothing new). Leaving the bottom takes the new-rows mark. Nothing when nothing moves.
    /// </summary>
    private void MoveTopLocked(int top, int direction, int max, int bottomTop, int liveShown)
    {
        int next = top < max ? Math.Max(0, top)
            : _find is not null ? max
            : direction < 0 && liveShown > 0 && top < bottomTop ? max
            : -1;
        if (next == _top)
        {
            return;
        }

        if (_top < 0 && next >= 0)
        {
            MarkLeftBottomLocked();
        }

        _top = next;
        TakeTopAnchorLocked();
        Redraw();
    }

    /// <summary>
    /// The text on top taken as the scroll's anchor where the view is moved (2026-11-02, review P7-1: taken afresh from the resolved row's
    /// start at every re-layout, a view on a line's second row crept to its first over a drag, and a blank row's top moved down on a
    /// re-layout at the same width): every re-layout resolves this one anchor until the view moves again.
    /// </summary>
    private void TakeTopAnchorLocked()
    {
        _topAnchor = _top >= 0 ? _store.Locate(_top, 0) : null;
        _anchoredTop = _top;
    }

    /// <summary>The view leaves the bottom (2026-11-02): the rows written so far and the live block's, what the scroll row's new rows count from.</summary>
    private void MarkLeftBottomLocked()
    {
        _writtenMark = _store.RowsWritten;
        _liveMark = LiveRowsUnclipped();
        _liveMarkWidth = Width;
    }

    /// <summary>
    /// The live block's rows counted again while scrolled (the scrolled draw, the tick). At another width than the mark was taken at
    /// (2026-11-02, review P6-2: a resize while scrolled changed the "new rows" with nothing written — narrower phantom rows, wider real
    /// ones hidden) the mark is rebased so the rows already counted new stay the count; at the same width a larger count is new rows.
    /// </summary>
    private void RemeasureLiveLocked()
    {
        int fresh = Math.Max(0, _liveCount - _liveMark);
        _liveCount = LiveRowsUnclipped();
        if (Width != _liveMarkWidth)
        {
            _liveMark = Math.Max(0, _liveCount - fresh);
            _liveMarkWidth = Width;
        }
    }

    /// <summary>The bottom again (Ctrl+End on the line or under a turn): the flow written back where the window was; nothing while not scrolled.</summary>
    public void ScrollToEnd()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_top < 0)
            {
                return;
            }

            _top = -1;
            Redraw();
        }
    }

    /// <summary>
    /// The transcript's first rows in the region — Ctrl+Home (2026-09-18), <see cref="ScrollToEnd"/>'s
    /// mirror: nothing on a transcript that fits, nothing at the top already; the hint row keeps
    /// its <see cref="ScrolledHint"/> wording (the user's call: no Ctrl+Home in it).
    /// </summary>
    public void ScrollToTop()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (!ScrollTargetLocked(out int max, out int bottomTop, out int liveShown) || _top == 0)
            {
                return;
            }

            MoveTopLocked(0, -1, max, bottomTop, liveShown);
        }
    }

    /// <summary>
    /// The transcript's rows at the window's width, a copy (2026-10-07, phase 5 of the UI round: the find looks through them);
    /// none while disabled.
    /// </summary>
    public IReadOnlyList<SegmentLine> TranscriptRows() => TranscriptRows(out _, out _);

    /// <summary>
    /// <see cref="TranscriptRows()"/> with the <paramref name="version"/> of the layout they are (<see cref="LayoutVersion"/>) and the find's
    /// <paramref name="place"/> in them (<see cref="FindPlace"/>), read together under the gate (2026-10-29, the resize review: read apart, a
    /// re-layout between them paired new rows with an old place).
    /// </summary>
    public IReadOnlyList<SegmentLine> TranscriptRows(out int version, out TextFind.Hit place) => TranscriptRows(out version, out place, out _);

    /// <summary>
    /// <see cref="TranscriptRows(out int, out TextFind.Hit)"/> with the row the last message starts on (<paramref name="lastStart"/>, −1
    /// with none), read with them (2026-11-02, review P6-4: what <see cref="TranscriptFind.OwnLine"/> looks at for the typed /find line).
    /// </summary>
    public IReadOnlyList<SegmentLine> TranscriptRows(out int version, out TextFind.Hit place, out int lastStart)
    {
        if (!Enabled)
        {
            version = 0;
            place = new TextFind.Hit(-1, -1);
            lastStart = -1;
            return [];
        }

        lock (_gate)
        {
            var rows = _store.Rows(Width).ToList();
            version = _layoutVersion;
            place = new TextFind.Hit(_findRow, _findStart);
            var starts = _store.MessageStartRows();
            lastStart = starts.Count > 0 ? starts[^1] : -1;
            return rows;
        }
    }

    /// <summary>
    /// The folds that hide a line holding <paramref name="find"/> opened (<see cref="Scrollback.UnfoldMatching"/>), the screen
    /// rebuilt when anything opened; what opened, for <see cref="Refold"/>. Disabled: nothing.
    /// </summary>
    public IReadOnlyList<Scrollback.Unfolded> UnfoldMatching(string find)
    {
        if (!Enabled)
        {
            return [];
        }

        lock (_gate)
        {
            var opened = _store.UnfoldMatching(find);
            RedrawIfReshaped();
            return opened;
        }
    }

    /// <summary>The folds <see cref="UnfoldMatching"/> opened, put back as they were. Disabled: nothing.</summary>
    public void Refold(IReadOnlyList<Scrollback.Unfolded> opened)
    {
        if (!Enabled || opened.Count == 0)
        {
            return;
        }

        lock (_gate)
        {
            _store.Refold(opened);
            RedrawIfReshaped();
        }
    }

    /// <summary>
    /// The transcript's find shown (2026-10-07, phase 5 of the UI round): every place <paramref name="find"/> occurs in the rows the
    /// region paints is marked (<see cref="TextFind.Mark"/>), the one at store row <paramref name="row"/> from character
    /// <paramref name="start"/> as the current one, and the region scrolled to put that row a third of the way down. While a find
    /// is shown the region is painted from the store even at its last window (where it would be the bottom's flow, unmarked); a
    /// <paramref name="row"/> of −1 leaves the view where it is. Disabled: nothing. The rows are read at layout <paramref name="version"/>
    /// (<see cref="TranscriptRows(out int, out TextFind.Hit)"/>): false, and nothing shown, when the store was laid out again since
    /// (2026-10-29, the resize review: a row from the old layout set the scroll to some other text) — the pane's own place, moved with the
    /// re-layout, stays on show, and the caller reads again.
    /// </summary>
    public bool ShowFind(string find, int row, int start, int version)
    {
        ArgumentNullException.ThrowIfNull(find);
        if (!Enabled)
        {
            return true;
        }

        lock (_gate)
        {
            if (LaidOutVersion() != version)
            {
                _find = find;
                Redraw();
                return false;
            }

            _find = find;
            _findRow = row;
            _findStart = start;
            if (row >= 0)
            {
                CenterOnFind();
            }

            Redraw();
            return true;
        }
    }

    /// <summary>The layout's version once the store is at the window's width (under the gate): what a find's rows are checked against.</summary>
    private int LaidOutVersion()
    {
        _store.Rows(Width);
        return _layoutVersion;
    }

    /// <summary>
    /// The region scrolled to put the find's row a third of the way down (<see cref="ShowFind"/>), over the store's rows at
    /// <paramref name="width"/> (0 for the window's; a re-layout passes its own, so a window that moved again meanwhile starts no other).
    /// </summary>
    private void CenterOnFind(int width = 0)
    {
        int region = ScrolledRegionRows;
        int max = Math.Max(0, _store.Rows(width > 0 ? width : Width).Count - region);
        int next = Math.Clamp(_findRow - region / 3, 0, max);
        if (_top < 0)
        {
            MarkLeftBottomLocked();   // a find opened at the bottom leaves it too (2026-11-02, the review)
        }

        _top = next;
        TakeTopAnchorLocked();   // the view moved to the find: its anchor (2026-11-02, review P7-1)
    }

    /// <summary>The find gone (<see cref="ShowFind"/>): the marks off and the region at the bottom again. Disabled, or no find: nothing.</summary>
    public void EndFind()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_find is null)
            {
                return;
            }

            _find = null;
            _findRow = -1;
            _findStart = -1;
            _top = -1;
            Redraw();
        }
    }

    /// <summary>
    /// Bumped each time the store is laid out again (2026-10-29): the transcript's find (<see cref="TranscriptFind"/>) holds its matches
    /// as rows, and when this moved it finds them again from <see cref="FindPlace"/>. A plain read since the resize review (no layout as a
    /// side effect): it can lag a resize the tick has not laid out yet, which <see cref="ShowFind"/> checks against the store itself.
    /// </summary>
    public int LayoutVersion
    {
        get
        {
            lock (_gate)
            {
                return _layoutVersion;
            }
        }
    }

    private int _layoutVersion;

    /// <summary>The store row and character of the match the find is on (<see cref="ShowFind"/>), moved with a re-layout (2026-10-29); (−1, −1) with none.</summary>
    public TextFind.Hit FindPlace
    {
        get
        {
            lock (_gate)
            {
                return new TextFind.Hit(_findRow, _findStart);
            }
        }
    }

    // The scroll's and the find's places as text (2026-10-29, the resize review): taken while the old rows stand, resolved after. The
    // scroll's is kept from the view's last move (2026-11-02, review P7-1, TakeTopAnchorLocked) while _top is the row it last resolved to.
    private Scrollback.Anchor? _topAnchor;
    private int _anchoredTop = -1;
    private Scrollback.Anchor? _findAnchor;

    // The window the screen shows is not what the store now holds there (2026-11-02, review P7-4/P7-7): a re-layout's lines in the window,
    // a cap's trim that reached into it, or the scroll moved off the row drawn at the drawn width. The tick draws again on it; a draw clears it.
    private bool _windowStale;

    // The scroll's top the last draw painted (−1 at the bottom), moved with an append's trim (2026-11-02, review P7-4).
    private int _drawnTop = -1;

    /// <summary>
    /// The store is about to be laid out again (<see cref="Scrollback.Relaying"/>, under the gate): the find's row taken as an anchor, and
    /// the scroll's when the view moved since its anchor was taken or last resolved (2026-11-02, review P7-1).
    /// </summary>
    private void OnRelaying()
    {
        if (_top != _anchoredTop || (_top >= 0 && _topAnchor is null))
        {
            TakeTopAnchorLocked();
        }

        _findAnchor = _find is { Length: > 0 } && _findRow >= 0 ? _store.Locate(_findRow, Math.Max(0, _findStart)) : null;
    }

    /// <summary>
    /// The store laid out again (2026-10-29, <see cref="Scrollback.Relaid"/>; under the gate — every caller of the store holds it): the
    /// scroll and the find's match moved to their anchors, the layout's version bumped, its cost logged. The match is the first of the
    /// find's text in its line's rows at or after its anchor, else the last before it — a match the new cut split shows none (start −1) —
    /// and the region follows it when it left (the resize review). Then whether the screen's window is stale (<see cref="JudgeWindowLocked"/>).
    /// </summary>
    private void OnRelaid(Scrollback.WidthChange change)
    {
        DiagnosticLog.Debug(Category, RelaidLogLine(change.Width, change.Rendered, change.Milliseconds));
        _layoutVersion++;
        bool lost = false;
        if (_top >= 0 && _topAnchor is { } top)
        {
            var spot = _store.Resolve(top);
            lost = spot.Count == 0;   // its line went with the cap's trim: a fresh anchor at the next re-layout
            _top = spot.Row;
            if (lost)
            {
                _topAnchor = null;
            }
        }
        else if (_top < 0)
        {
            _topAnchor = null;
        }

        _anchoredTop = _top;
        bool centered = RelaidFindLocked(change);
        JudgeWindowLocked(change, lost || centered);
    }

    /// <summary>
    /// Whether the re-layout <paramref name="change"/> left the screen's window stale (2026-11-02, review P7-7 and P7-4), judged once the
    /// anchors resolved: a moved top alone still shows the same text, so it is not. Stale when <paramref name="moved"/> (the anchor's line
    /// gone, the find re-centered), when a line <see cref="Scrollback.RenderPending"/> rendered has a row in the window (the bottom's: its
    /// region of the tail), or, scrolled, back at the drawn width with the top off the drawn row. A stale bottom writes its flow again.
    /// </summary>
    private void JudgeWindowLocked(Scrollback.WidthChange change, bool moved)
    {
        bool scrolled = _top >= 0;
        bool stale;
        if (change.Laid is not null)
        {
            int region = scrolled ? ScrolledRegionRows : RegionRows(_paneRows);
            int from = scrolled ? _top : Math.Max(0, _store.Rows(change.Width).Count - region);
            stale = (scrolled && moved) || _store.Touches(change, from, region);
            if (stale)
            {
                _store.MarkReshaped();
            }
        }
        else
        {
            stale = scrolled && (moved || (change.Width == _lastWidth && _top != _drawnTop));
        }

        _windowStale |= stale;
    }

    /// <summary>The find's match moved to its anchor after a re-layout (<see cref="OnRelaid"/>); true when the region moved to follow it.</summary>
    private bool RelaidFindLocked(Scrollback.WidthChange change)
    {
        if (_findAnchor is not { } anchor || _find is not { Length: > 0 } find)
        {
            _findAnchor = null;
            return false;
        }

        _findAnchor = null;
        var spot = _store.Resolve(anchor);
        if (spot.Count == 0)
        {
            // Its line is gone — the cap trimmed it (2026-10-30, review F113: the match was set to row 0, some other text): no match is
            // current, and the find counts its matches again from the newest.
            _findRow = -1;
            _findStart = -1;
            return false;
        }

        var rows = _store.Rows(change.Width);
        _findRow = spot.Row;
        _findStart = -1;
        TextFind.Hit? before = null;
        bool found = false;
        for (int row = spot.First; !found && row < spot.First + spot.Count && row < rows.Count; row++)
        {
            foreach (var hit in TextFind.Matches([rows[row]], find))
            {
                if (row > spot.Row || (row == spot.Row && hit.Start >= Math.Max(0, spot.Start)))
                {
                    (_findRow, _findStart) = (row, hit.Start);
                    found = true;
                    break;
                }

                before = new TextFind.Hit(row, hit.Start);
            }
        }

        if (!found && before is { } last)
        {
            (_findRow, _findStart) = (last.Line, last.Start);
        }

        int region = ScrolledRegionRows;
        if (_top < 0 || _findRow < _top || _findRow >= _top + region)
        {
            CenterOnFind(change.Width);
            return true;
        }

        return false;
    }

    /// <summary><c>Relaid at 120 cells: 14 writes rendered again in 3.2 ms</c>: what a width change cost the transcript (2026-10-29). Pinned.</summary>
    public static string RelaidLogLine(int width, int rendered, double milliseconds) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Relaid at {width} cells: {rendered} {(rendered == 1 ? "write" : "writes")} rendered again in {milliseconds:0.0} ms");

    /// <summary>A store row as the region paints it: with the find's places marked while one is shown (<see cref="ShowFind"/>).</summary>
    private List<Segment> FindMarked(IReadOnlyList<SegmentLine> rows, int row)
    {
        var line = rows[row];
        if (_find is not { Length: > 0 } find)
        {
            return line;
        }

        var starts = TextFind.Matches([line], find).Select(hit => hit.Start).ToList();
        return starts.Count == 0 ? line : TextFind.Mark(line, starts, find.Length, row == _findRow ? _findStart : -1).ToList();
    }

    /// <summary>
    /// The hint row's text while scrolled: <c>⇡ 12 rows below · PgUp/PgDn scroll · Ctrl+End bottom</c>, <c>1 row</c> singular. Pinned.
    /// Since 2026-11-01 (new rows while scrolled up, message jumps): with <paramref name="fresh"/> rows written since the view left the
    /// bottom, <c>↓ 42 new rows · message 12 of 30 · Ctrl+End bottom</c>; the message holding the top row after the count while
    /// <paramref name="message"/> and <paramref name="messages"/> are known (0: none). Most useful first: the row is cut from its end.
    /// </summary>
    public static string ScrolledHint(int below, int fresh = 0, int message = 0, int messages = 0) => ScrollHintText.Hint(below, fresh, message, messages);

    /// <summary>The transcript region's rows over a pane of <paramref name="paneRows"/>: the window less the pane, one at least. Pinned.</summary>
    public static int RegionRows(int height, int paneRows) => Math.Max(1, height - paneRows);

    private int RegionRows(int paneRows) => RegionRows(Height, paneRows);

    /// <summary>
    /// The region a scrolled draw leaves (2026-10-01): the last draw's pane with the scroll's row in it — at the bottom
    /// the pane has none, and the anchor a scroll from there sets is counted against the region it will be drawn in.
    /// </summary>
    private int ScrolledRegionRows => RegionRows(_paneRows - _scrollRows + 1);

    /// <summary>
    /// A transcript of <paramref name="count"/> rows is whole on the screen at the bottom: there is nothing to scroll to,
    /// though the scroll's row would leave the scrolled region one row short of it (2026-10-01). The live block's drawn rows count
    /// (2026-11-02, <see cref="ScrollTargetLocked"/>).
    /// </summary>
    private bool FitsAtTheBottom(int count) => count <= RegionRows(_paneRows - _scrollRows);

    /// <summary>
    /// The scroll's own row (2026-10-01, the user's ask and their pick of centered): <see cref="ScrolledHint"/> cut to
    /// <paramref name="cells"/> and centered in them by the blanks at its left, the odd one at its right. Pure, pinned.
    /// </summary>
    public static string ScrolledRow(int below, int cells, int fresh = 0, int message = 0, int messages = 0)
    {
        cells = Math.Max(1, cells);
        string hint = Fit(ScrolledHint(below, fresh, message, messages), cells);
        return new string(' ', (cells - TextCells.Width(hint)) / 2) + hint;
    }

    private int RowsBelowLocked()
    {
        if (_top < 0)
        {
            return 0;
        }

        return Math.Max(0, _store.Rows(Width).Count - (_top + RegionRows(_paneRows))) + _liveCount;
    }

    /// <summary>
    /// The rows written since the view left the bottom (2026-11-01): the store's rows written since the mark (<see cref="Scrollback.RowsWritten"/>,
    /// 2026-11-02: folds, code labels and thinking headers counted), and the live block's rows grown past its mark; 0 at the bottom.
    /// </summary>
    private int FreshRowsLocked() =>
        _top < 0 ? 0 : (int)Math.Clamp(_store.RowsWritten - _writtenMark + Math.Max(0, _liveCount - _liveMark), 0, int.MaxValue);

    /// <summary>
    /// The message holding the region's top row and how many the store holds (2026-11-01): (0, 0) at the bottom, with none, or with the
    /// top row above the first (the banner, the startup notices).
    /// </summary>
    private (int Message, int Messages) MessageAtLocked()
    {
        if (_top < 0)
        {
            return (0, 0);
        }

        _store.Rows(Width);
        var starts = _store.MessageStartRows();
        int trimmed = _store.StartsTrimmed;   // the messages the cap dropped still count (2026-11-02)
        int message = Scrollback.CountAtOrBefore(starts, _top) + trimmed;
        return message == 0 ? (0, 0) : (message, starts.Count + trimmed);
    }

    /// <summary>
    /// Ctrl+↑/↓ (Option+↑/↓ on a Mac; 2026-11-01, message jumps): the region's top row (at the bottom, the row actually there, under the
    /// live block's push: 2026-11-02, the review) to the start of the previous message above it (<paramref name="direction"/> &lt; 0) or the
    /// next below it; a start inside the last window is the bottom, and down with no start below is the bottom too. No start up: nothing
    /// moves. Only the view changes. Disabled: nothing.
    /// </summary>
    public void JumpMessage(int direction)
    {
        if (!Enabled || direction == 0)
        {
            return;
        }

        lock (_gate)
        {
            if (!ScrollTargetLocked(out int max, out int bottomTop, out int liveShown))
            {
                return;
            }

            int current = _top >= 0 ? _top : bottomTop;
            var starts = _store.MessageStartRows();
            int target;
            if (direction < 0)
            {
                int above = Scrollback.CountAtOrBefore(starts, current - 1);
                if (above == 0)
                {
                    return;
                }

                target = starts[above - 1];
            }
            else
            {
                // No start below while scrolled: the bottom (2026-11-02, the review: only a live block's reply went there).
                int at = Scrollback.CountAtOrBefore(starts, current);
                if (at == starts.Count && _top < 0)
                {
                    return;
                }

                target = at < starts.Count ? starts[at] : int.MaxValue;
            }

            MoveTopLocked(target, direction, max, bottomTop, liveShown);
        }
    }

    /// <summary>
    /// A write that starts a message (2026-11-02, the review: the mark travels with it): a sent line, a voice line, a bot's speaker line, a
    /// plain reply's glyph. Its first line with visible text is the start. Disabled: the plain write.
    /// </summary>
    public void WriteMessageStart(IRenderable renderable) => WriteFlow(renderable, member: false, startsMessage: true);

    /// <summary>
    /// A write the open reply's owed start goes to (2026-11-02, <see cref="OweMessageStart"/>): a reply that said nothing's glyph line.
    /// Disabled: the plain write.
    /// </summary>
    public void WriteOwedStart(IRenderable renderable) => WriteFlow(renderable, member: false, owedStart: true);

    /// <summary>
    /// <paramref name="write"/>'s flow writes may take the open reply's owed start (2026-11-02): a tool line written with no run (Tool
    /// collapse count 0), through the console as any line. On the calling thread, under the gate.
    /// </summary>
    public void OwedStartWrite(Action write)
    {
        ArgumentNullException.ThrowIfNull(write);
        if (!Enabled)
        {
            write();
            return;
        }

        lock (_gate)
        {
            bool was = _owedWrites;
            _owedWrites = true;
            try
            {
                write();
            }
            finally
            {
                _owedWrites = was;
            }
        }
    }

    // Set by OwedStartWrite around a tool line's plain writes (2026-11-02).
    private bool _owedWrites;

    /// <summary>
    /// A reply opened (2026-11-02, the review): its start is owed to the live slot's first commit, or its first tool line or run, whichever
    /// comes first; a notice written meanwhile never takes it. Disabled: nothing.
    /// </summary>
    public void OweMessageStart()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _startOwed = true;
        }
    }

    /// <summary>The reply is over (2026-11-02): a start it never placed is not owed to whatever comes next. Disabled: nothing.</summary>
    public void ForgoMessageStart()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _startOwed = false;
        }
    }

    /// <summary>The store rows the messages start on at the window's width (2026-11-01, tests); none while disabled.</summary>
    public IReadOnlyList<int> MessageStartRows()
    {
        if (!Enabled)
        {
            return [];
        }

        lock (_gate)
        {
            _store.Rows(Width);
            return _store.MessageStartRows();
        }
    }

    /// <summary>
    /// Shows <paramref name="content"/> in the live slot — the reply so far, the whole of it every
    /// time — in place of what was there. Nothing is drawn here: the tick lays it out and repaints,
    /// so a stream of tokens costs one layout per <see cref="Tick"/>. Disabled, nothing (the
    /// transcript keeps its plain path).
    /// </summary>
    public void SetLive(IRenderable content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _live = content;
            _liveDirty = true;
        }
    }

    /// <summary>
    /// <paramref name="fresh"/> in the live slot only while <paramref name="old"/> is still what it shows (2026-11-02, review P2-4: the
    /// transcript's path resolver answers off the layout thread and lays the same reply out again with its answer, never over a newer
    /// one or a slot already committed). True when it swapped.
    /// </summary>
    public bool ReplaceLive(IRenderable old, IRenderable fresh)
    {
        ArgumentNullException.ThrowIfNull(old);
        ArgumentNullException.ThrowIfNull(fresh);
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!ReferenceEquals(_live, old))
            {
                return false;
            }

            _live = fresh;
            _liveDirty = true;
            return true;
        }
    }

    /// <summary>
    /// The slot's content becomes transcript: its lines not yet committed are written into the flow
    /// (counted like any flow write), the slot is empty, the pane drawn under them. The reply's end,
    /// and what any flow write does first while a slot is open, so the order on the screen is the
    /// order of the calls.
    /// </summary>
    public void CommitLive()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_live is null)
            {
                return;
            }

            if (_modal > 0)
            {
                // Written for the menu to scroll past, and kept (2026-11-02, review P8-6: never stored, a reply's ending under a prompt was
                // missing from a resize's rebuild, PgUp, /find and /copy): each row into the store as written at the layout's width.
                int width = Width;
                int born = LayoutWidth;
                var lines = RenderLines(_live, _inner, born);
                for (int i = Math.Min(_liveCommitted, lines.Count); i < lines.Count; i++)
                {
                    foreach (var row in FitRow(lines[i], width, born))
                    {
                        _inner.Write(new SegmentList(row));
                        _inner.WriteLine();
                    }

                    StoreUnder(new List<Segment>(lines[i]) { Segment.LineBreak }, width, born);
                }

                ForgetLive();
                return;
            }

            if (_top >= 0)
            {
                // Scrolled: into the store, the count below changed (a tool run it ended may have folded above it).
                FlushLive();
                if (_store.Reshaped)
                {
                    Redraw();
                }
                else
                {
                    RedrawScrollRow();
                }

                return;
            }

            bool sync = _batch == 0 && _drawn;
            if (sync)
            {
                BeginSync();
            }

            Lift();
            RestoreFlow();
            FlushLive();
            if (_batch == 0)
            {
                Draw();
            }

            if (sync)
            {
                EndSync();
            }
        }
    }

    /// <summary>The slot is emptied without writing anything (a reply that said nothing); its drawn rows are erased.</summary>
    public void DiscardLive()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_live is null)
            {
                return;
            }

            ForgetLive();
            if (_top >= 0)
            {
                // Scrolled: nothing of it was drawn; the count below changed.
                RedrawScrollRow();
                return;
            }

            if (_drawn && _batch == 0 && _modal == 0)
            {
                BeginSync();
                Lift();
                Draw();
                EndSync();
            }
        }
    }

    /// <summary>The input rows drawn by the last redraw (tests).</summary>
    public int InputRows
    {
        get
        {
            lock (_gate)
            {
                return _inputRows;
            }
        }
    }

    /// <summary>The input row the terminal's cursor is on, counted from the area's first drawn row (tests: a geometry that follows the cursor).</summary>
    public int CursorInputRow
    {
        get
        {
            lock (_gate)
            {
                return _cursorRow;
            }
        }
    }

    /// <summary>The input area's most rows on a window of <paramref name="height"/>: half of it, and never past the overlay's one-transcript-row rule. Pinned.</summary>
    public static int MaxInputRows(int height) => Math.Clamp(height / 2, 1, Math.Max(1, height - 4));

    /// <summary>
    /// The content rows an overlay may take on a window of <paramref name="height"/> over
    /// <paramref name="inputRows"/> input rows (0 without a slot): everything but one transcript
    /// row, the two rules and the hint. Pinned; the menus size their viewport by it.
    /// </summary>
    public static int MaxOverlayRows(int height, int inputRows) => Math.Max(0, height - 4 - inputRows);

    private int Width => _widthPin > 0 ? _widthPin : Math.Max(1, _inner.Profile.Width);

    // The window's width held for one commit of live rows (2026-11-02, review P6-6: the label, its summary, the summary row's fit and the
    // flow's count each read the window afresh, so a resize between them laid the store out at one width and counted the screen at
    // another until the tick's rebuild); 0 when none is held.
    private int _widthPin;

    private int Height
    {
        get
        {
            int h = _inner.Profile.Height;
            return h > 0 ? h : 24;
        }
    }

    // ── IAnsiConsole ────────────────────────────────────────────────────────

    public Profile Profile => _inner.Profile;

    public IAnsiConsoleCursor Cursor => _inner.Cursor;

    /// <summary>
    /// Keys are read through <see cref="KeySource"/>, never here: on the screen the real reader is
    /// <see cref="WindowsConsoleInput"/>, and Spectre's own input would eat the mouse records while
    /// peeking. A prompt on the bare pane fails loudly instead.
    /// </summary>
    public IAnsiConsoleInput Input => Enabled ? throw new InvalidOperationException("Read keys through KeySource (a ConsoleWithInput over the pane), not the pane.") : _inner.Input;

    public IExclusivityMode ExclusivityMode => _inner.ExclusivityMode;

    public RenderPipeline Pipeline => _inner.Pipeline;

    /// <summary>A flow write: lift the pane, write, count the rows, draw the pane again.</summary>
    public void Write(IRenderable renderable) => WriteFlow(renderable, member: false);

    /// <summary>
    /// A flow write that is a line of the open tool run (<see cref="BeginToolGroup"/>; one is opened,
    /// keeping nothing, when none is): stored as the run's member, so a fold past the run's keep
    /// hides the earlier ones and the pane rebuilds the flow from the store (2026-09-22). Disabled,
    /// the plain write.
    /// </summary>
    public void WriteToolLine(IRenderable renderable) => WriteFlow(renderable, member: true);

    /// <summary>
    /// <see cref="WriteToolLine(IRenderable)"/>, joining the run's last unit when <paramref name="sameUnit"/> (2026-10-04: a call's result
    /// with its call, so <c>Tool collapse count</c> counts calls).
    /// </summary>
    public void WriteToolLine(IRenderable renderable, bool sameUnit)
    {
        _sameUnit = sameUnit;
        try
        {
            WriteFlow(renderable, member: true);
        }
        finally
        {
            _sameUnit = false;
        }
    }

    /// <summary>
    /// A flow write of pictures (later on 2026-09-24): stored with where each landed — <paramref name="renderable"/>'s
    /// <see cref="IPictureLayout.Spans"/> after the pane rendered it, one list per line — so <see cref="PictureAt"/>
    /// can say which picture a click hit. Disabled, the plain write.
    /// </summary>
    public void WritePictures(IPictureLayout renderable)
    {
        ArgumentNullException.ThrowIfNull(renderable);
        WriteFlow((IRenderable)renderable, member: false, renderable);
    }

    /// <summary>
    /// The picture under screen cell (<paramref name="x"/>, <paramref name="y"/>) in the transcript region (later on
    /// 2026-09-24): its id, or null — off the region, off a picture, the pane disabled, lifted, or with no geometry.
    /// The row is found as <see cref="TryToggleToolGroupAt"/> finds it. A tile of the picture strip answers too (later
    /// still on 2026-09-24, <see cref="TryHitStrip"/>), so both double-click paths open it with no hook of their own.
    /// </summary>
    public int? PictureAt(int x, int y)
    {
        if (!Enabled)
        {
            return null;
        }

        lock (_gate)
        {
            if (TryHitStrip(x, y, out int id))
            {
                return id;
            }

            return StoreRowAt(y) is int row ? _store.PictureAt(row, x) : null;
        }
    }

    /// <summary>
    /// Opens a tool run that keeps its last <paramref name="keep"/> lines while it runs
    /// (<see cref="Scrollback.BeginGroup"/>; 0 never folds). <paramref name="lead"/> is the reply's
    /// glyph when the run follows it bare; <paramref name="absorbOpenLine"/> when that glyph is
    /// already in the flow as an open line (the plain reply path), which the run's lead then
    /// replaces. Nothing is drawn until the run's first line. Disabled: nothing.
    /// </summary>
    public void BeginToolGroup(int keep, IRenderable? lead = null, bool absorbOpenLine = false)
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            var segments = lead is null ? null : SpacedSegments(lead.GetSegments(_inner));
            // The reply's owed start (2026-11-02): a run opened before any of the reply committed is where the reply shows.
            bool owed = _startOwed;
            _store.StartsMessage = owed;
            _store.BeginGroup(keep, segments, absorbOpenLine);
            if (owed)
            {
                _startOwed = _store.StartsMessage;
            }

            _store.StartsMessage = false;
        }
    }

    /// <summary>
    /// The open run's summary, folded and unfolded (<see cref="Scrollback.SetGroupSummary"/>); drawn
    /// with the run's next line or its end, never on its own. Disabled: nothing.
    /// </summary>
    public void SetToolGroupSummary(IRenderable collapsed, IRenderable expanded)
    {
        ArgumentNullException.ThrowIfNull(collapsed);
        ArgumentNullException.ThrowIfNull(expanded);
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            // The run's header, ▸ 🛠️ 3 tool calls, spaced as the lines under it are (later on 2026-10-06, the user's report).
            // One width for both looks and the store's layout (2026-10-29, the resize review).
            int width = Width;
            _store.SetGroupSummary(SpacedSegments(SegmentsAt(collapsed, width)), SpacedSegments(SegmentsAt(expanded, width)), width, width);
        }
    }

    /// <summary>The open tool run is over: a folded one shrinks to its summary on the screen. Disabled, or none open: nothing.</summary>
    public void EndToolGroup()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _store.EndGroup();
            RedrawIfReshaped();
        }
    }

    /// <summary>A tool run is open in the store (tests; the renderer's run ends it on its own boundaries).</summary>
    public bool ToolGroupOpen
    {
        get
        {
            lock (_gate)
            {
                return _store.GroupOpen;
            }
        }
    }

    /// <summary>Whether a tool run without its own state shows every line: Ctrl+O, <c>/expand</c> and <c>/collapse</c> set it for the session.</summary>
    public bool ToolGroupsExpanded
    {
        get
        {
            lock (_gate)
            {
                return _store.ExpandAll;
            }
        }
    }

    /// <summary>
    /// Every tool run unfolded (<paramref name="expanded"/>) or folded — <c>/expand</c>,
    /// <c>/collapse</c>, Ctrl+O's flip (<see cref="Scrollback.SetAllExpanded"/>): the runs
    /// on the screen change at once, the ones to come follow. Disabled: nothing.
    /// </summary>
    public void SetToolGroupsExpanded(bool expanded)
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _store.SetAllExpanded(expanded);
            RedrawIfReshaped();
        }
    }

    /// <summary>Ctrl+O (2026-09-22): <see cref="SetToolGroupsExpanded"/> the other way from what it is.</summary>
    public void ToggleToolGroups() => SetToolGroupsExpanded(!ToolGroupsExpanded);

    /// <summary>
    /// A left click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) on a tool run's
    /// summary row (2026-09-22) unfolds that run, or folds it again: true, and the screen shows it.
    /// False off a summary — any other transcript row, the pane, the live reply, the padding —
    /// when the pane is lifted, or when the console cannot say where its cursor is. The row is
    /// measured up from the upper rule (<see cref="CursorDepth"/> + 1 rows over the cursor), over the
    /// picture strip when it is drawn (2026-09-25): the region's rows are the store's from <c>_top</c> while scrolled, else the flow's tail ending on
    /// the flow cursor's row.
    /// </summary>
    public bool TryToggleToolGroupAt(int x, int y)
    {
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (StoreRowAt(y) is not int row || _store.GroupAtRow(row) is not int id || !_store.Toggle(id))
            {
                return false;
            }

            RedrawIfReshaped();
            return true;
        }
    }

    /// <summary>
    /// The link under buffer cell (<paramref name="x"/>, <paramref name="y"/>) in the transcript (2026-11-01, clickable links and paths):
    /// true with its <paramref name="target"/> (a web address, or <c>neon-path:</c> and a full path, as the store keeps it, unfiltered),
    /// false off one, off the region, on the live reply's rows, lifted, or with no geometry. Found as <see cref="TryToggleToolGroupAt"/>
    /// finds its row, then that row's cells walked to the column.
    /// </summary>
    public bool TryHitLink(int x, int y, out string target)
    {
        target = "";
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (StoreRowAt(y) is not int row || LinkAtLocked(row, x) is not { } found)
            {
                return false;
            }

            target = found;
            return true;
        }
    }

    /// <summary>The link of the segment covering column <paramref name="x"/> of store row <paramref name="row"/>, or null. Under the lock.</summary>
    private string? LinkAtLocked(int row, int x)
    {
        var rows = _store.Rows(Width);
        if (x < 0 || row < 0 || row >= rows.Count)
        {
            return null;
        }

        int at = 0;
        foreach (var segment in rows[row])
        {
            if (segment.IsControlCode || segment.IsLineBreak)
            {
                continue;
            }

            int cells = TextCells.Width(segment.Text);
            if (x < at + cells)
            {
                return segment.Link?.Url is { Length: > 0 } url ? url : null;
            }

            at += cells;
        }

        return null;
    }

    /// <summary>
    /// The store row screen row <paramref name="y"/> shows in the transcript region, or null (lifted, mid-batch or
    /// modal, no geometry, off the region, below the flow's end). Under the lock.
    /// </summary>
    private int? StoreRowAt(int y)
    {
        if (!_drawn || _batch > 0 || _modal > 0 || ResizePending || _geometry?.CursorTop() is not int top)
        {
            // A resize not rebuilt yet too (2026-10-29, the resize review): the store is at the new width, the screen the old one.
            return null;
        }

        return StoreRowFrom(top, y);
    }

    /// <summary>
    /// <see cref="StoreRowAt"/> for the hover (2026-11-01, plan review H4/H5): <paramref name="screenRow"/> a row of the window, the
    /// cursor's row worked out from the layout as the companion's frame does, so the terminal is never asked (on a Mac that is a
    /// query and a wait, every tick). Under the lock.
    /// </summary>
    private int? StoreRowAtScreen(int screenRow)
    {
        if (!_drawn || _batch > 0 || _modal > 0 || ResizePending || _geometry is null)
        {
            return null;
        }

        return StoreRowFrom(Height - 1 - LastRowBelowCursor, screenRow);
    }

    /// <summary>The store row on row <paramref name="y"/> with the cursor on row <paramref name="top"/> (both buffer rows, or both screen rows), or null.</summary>
    private int? StoreRowFrom(int top, int y)
    {
        // The picture strip and its rule sit between the region and the upper rule (2026-09-25, the user's report: a click
        // on a tool run's summary did nothing while the strip showed — every row was read the strip's height too high).
        // The scroll's row (2026-10-01) over them while scrolled.
        int region = RegionRows(_paneRows);
        int r = y - (top - CursorDepth - 1 - _stripRows - _scrollRows - region);
        if (r < 0 || r >= region)
        {
            return null;
        }

        int count = _store.Rows(Width).Count;
        int row;
        if (_drawnScrolled)
        {
            row = _top + r;
        }
        else
        {
            int last = _col > 0 ? _row : _row - 1;
            if (_blank || r > last)
            {
                return null;
            }

            row = count - 1 - (last - r);
        }

        return row < 0 || row >= count ? null : row;
    }

    /// <summary>After a store change above the flow's end: the screen drawn again from the store (the draw rebuilds the flow), unless a batch or a modal will.</summary>
    private void RedrawIfReshaped()
    {
        if (_store.Reshaped && _drawn)
        {
            Redraw();
        }
    }

    private void WriteFlow(IRenderable renderable, bool member, IPictureLayout? pictures = null, bool startsMessage = false, bool owedStart = false)
    {
        ArgumentNullException.ThrowIfNull(renderable);
        if (!Enabled)
        {
            _inner.Write(renderable);
            return;
        }

        lock (_gate)
        {
            if (_modal > 0)
            {
                // A menu is drawing itself at the flow end; it erases its own region when it closes. Never stored (2026-11-02, review P8-6
                // looked at it): a Spectre prompt draws through the pane, so these writes are the menu's own frames, which leave the screen
                // with it. A reply's ending committed under the menu is stored, by CommitLive's modal path.
                _inner.Write(renderable);
                return;
            }

            // The width read once (2026-10-29, the resize review: a resize between two reads gave segments of one width stored as born at
            // another), rendered at it as Spectre's GetSegments would.
            int width = Width;
            var segments = SpacedSegments(SegmentsAt(renderable, width));
            // A picture's spans are known once it is rendered (later on 2026-09-24): the store tags its lines with them.
            var spans = pictures?.Spans;
            // A diff's fold (2026-10-04): the store makes its lines a group that folds once the run is over.
            var fold = renderable is IFoldLayout { Fold: { } layout }
                ? new Scrollback.FoldSpec(layout.Head, layout.Keep, layout.Size, SpacedSegments(SegmentsAt(layout.Collapsed, width)), SpacedSegments(SegmentsAt(layout.Expanded, width)))
                : null;
            // What a resize can render again (2026-10-29): the store keeps it only on a standalone write; a container with the palette in force.
            var source = !member && pictures is null && fold is null && Reflowable(renderable) ? Themed.Bind(renderable) : null;
            FlowLocked(() =>
            {
                // The write's own start, or the reply's owed one for a tool line (2026-11-02): set here, past the live slot's flush, so a
                // reply committed ahead of a sent line never takes the line's start.
                bool owed = (member || owedStart || _owedWrites) && _startOwed;
                _startsHere = startsMessage || owed;
                try
                {
                    EmitAs(segments, member, spans, fold, source, width);
                }
                finally
                {
                    if (owed)
                    {
                        _startOwed = _startsHere;
                    }

                    _startsHere = false;
                }
            });
        }
    }

    /// <summary>
    /// <paramref name="renderable"/>'s segments at <paramref name="width"/> as Spectre's <c>GetSegments</c> gives them at the console's width
    /// (2026-10-29, the resize review, read from its source): the options from the console, its render pipeline, each renderable rendered,
    /// the runs merged.
    /// </summary>
    private List<Segment> SegmentsAt(IRenderable renderable, int width)
    {
        var options = RenderOptions.Create(_inner, _inner.Profile.Capabilities);
        var segments = new List<Segment>();
        foreach (var processed in _inner.Pipeline.Process(options, [renderable]))
        {
            foreach (var segment in processed.Render(options, width))
            {
                // Spectre's merge (internal to it): a text run joins the one before it in the same style — and link (2026-11-01), so a
                // linked run of tool lines still folds while each keeps its own target.
                if (segments.Count > 0 && segments[^1] is { IsLineBreak: false, IsControlCode: false } last
                    && !segment.IsLineBreak && !segment.IsControlCode && last.Style.Equals(segment.Style) && Equals(last.Link, segment.Link))
                {
                    segments[^1] = new Segment(last.Text + segment.Text, last.Style, last.Link);
                }
                else
                {
                    segments.Add(segment);
                }
            }
        }

        return segments;
    }

    /// <summary>
    /// A container kept with the palette in force when it was written (2026-10-29, the resize review: a <see cref="Grid"/> or a
    /// <see cref="Table"/> holds styles resolved then, a re-render under another theme mixed two palettes in one write). It renders again
    /// only while that palette is back in force (<see cref="RenderSource"/>); meanwhile the store wraps it.
    /// </summary>
    private sealed class Themed(IRenderable inner, ThemePalette palette) : IRenderable
    {
        public IRenderable Inner { get; } = inner;

        public ThemePalette Palette { get; } = palette;

        /// <summary><paramref name="renderable"/> bound to <see cref="Theme.Current"/> when it is a container; as it is otherwise.</summary>
        public static IRenderable Bind(IRenderable renderable) =>
            renderable is Grid or Table or Panel or Rows or Padder ? new Themed(renderable, Theme.Current) : renderable;

        public Measurement Measure(RenderOptions options, int maxWidth) => Inner.Measure(options, maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => Inner.Render(options, maxWidth);
    }

    /// <summary>
    /// A flow write the store may render again at another width (2026-10-29, the user's report: the banner and the transcript did
    /// not follow a resize): Spectre's own pure widgets — <c>MarkupLine</c> arrives as a <see cref="Paragraph"/> — and its containers,
    /// trusted without a look inside, so a custom child that reads state while it renders must not be put in one that goes to the
    /// flow; and every type marked <see cref="IReflowable"/>. Plain type tests, nothing by name (NativeAOT).
    /// </summary>
    public static bool Reflowable(IRenderable renderable) =>
        renderable is Markup or Paragraph or Text or Rule or Grid or Table or Panel or Rows or Padder or IReflowable;

    /// <summary>
    /// <paramref name="source"/> rendered at <paramref name="width"/> as a flow write of it there would be (2026-10-29, the store's
    /// <see cref="Scrollback.Render"/>): <see cref="SegmentsAt"/> at that width, as the first write rendered it, then
    /// <see cref="SpacedSegments"/>. It runs on the tick under the gate, so a render that throws —
    /// a table at a very narrow width — is logged and answered with null: the store drops that source and wraps its lines. A container
    /// written under another palette than the one in force is not rendered now (<see cref="Themed"/>, <see cref="Scrollback.NotNow"/>).
    /// </summary>
    private IReadOnlyList<Segment>? RenderSource(IRenderable source, int width)
    {
        if (source is Themed themed)
        {
            if (!ReferenceEquals(themed.Palette, Theme.Current) && !themed.Palette.Equals(Theme.Current))
            {
                return Scrollback.NotNow;
            }

            source = themed.Inner;
        }

        try
        {
            // As the first write rendered it (2026-10-30, review F19: options of its own skipped the console's pipeline, so a source at its
            // own width could come back other than it was written).
            return SpacedSegments(SegmentsAt(source, width));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The type and the message on one line, the exception's stack beside it (the resize review).
            string message = e.GetType().Name + ": " + e.Message.ReplaceLineEndings(" ");
            DiagnosticLog.Write(DiagnosticLevel.Debug, Category, RenderFailedLogLine(width, message), e);
            return null;
        }
    }

    /// <summary><c>Re-render at 12 cells failed: …</c>: a transcript write that could not be laid out at a new width (2026-10-29). Pinned.</summary>
    public static string RenderFailedLogLine(int width, string message) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Re-render at {width} cells failed: {message}");

    /// <summary>
    /// Where the transcript's next write starts (2026-10-11): a mark for <see cref="LinesSince"/>, read right after the welcome splash
    /// is drawn first so the lines the startup writes under it can be put back under a refitted picture.
    /// </summary>
    public Scrollback.Place StoreMark
    {
        get
        {
            lock (_gate)
            {
                return _store.Mark;
            }
        }
    }

    /// <summary>The lines written since <paramref name="mark"/> (<see cref="StoreMark"/>), copied at the window's width; null with nothing or a line that folds or holds a picture (<see cref="Scrollback.Since"/>).</summary>
    public Scrollback.Copied? LinesSince(Scrollback.Place mark)
    {
        if (!Enabled)
        {
            return null;
        }

        lock (_gate)
        {
            return _store.Since(mark, Width);
        }
    }

    /// <summary>
    /// What stands above and under the flow between <paramref name="start"/> and <paramref name="end"/> (<see cref="StoreMark"/>s taken
    /// around the welcome splash's picture), copied at the window's width so the picture can be drawn again at another size (2026-12-26).
    /// False when either side can't be put back as it is: a fold, a picture, a line with a copy or an action of its own, a mark that is
    /// gone. Null for a side with nothing (<see cref="Scrollback.TryCopyBefore"/>, <see cref="Scrollback.TryCopySince"/>).
    /// </summary>
    public bool TryCopyAround(Scrollback.Place start, Scrollback.Place end, out Scrollback.Copied? above, out Scrollback.Copied? under)
    {
        above = null;
        under = null;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            int width = Width;
            return _store.TryCopyBefore(start, width, out above) && above is not { LosesMarks: true }
                && _store.TryCopySince(end, width, out under) && under is not { LosesMarks: true };
        }
    }

    /// <summary>
    /// <paramref name="lines"/> (<see cref="LinesSince"/>) written to the flow again, as they were, their pictures where they were:
    /// after a wipe, under what was drawn since.
    /// </summary>
    public void Rewrite(Scrollback.Copied lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_modal > 0)
            {
                return;
            }

            // Write by write, each with the renderable it came from and the width it was written at (2026-10-29): the lines put back
            // still follow a resize.
            FlowLocked(() =>
            {
                foreach (var chunk in lines.Chunks)
                {
                    EmitAs([.. chunk.Segments], member: false, source: chunk.Source, born: chunk.Born);
                }
            });
        }
    }

    /// <summary>The flow writes <paramref name="emit"/> makes (<see cref="EmitAs"/>), with the lift, the restore and the draw around them, under the gate.</summary>
    private void FlowLocked(Action emit)
    {
        if (_top >= 0)
        {
            // Scrolled: the store takes it, the screen shows the window; the count below changed
            // (and a run that folded above it redraws the window).
            FlushLive();
            emit();
            if (_store.Reshaped)
            {
                Redraw();
            }
            else
            {
                RedrawScrollRow();
            }

            return;
        }

        bool sync = _batch == 0 && _drawn;
        if (sync)
        {
            BeginSync();
        }

        Lift();
        RestoreFlow();
        FlushLive();
        emit();
        if (_batch == 0)
        {
            Draw();
        }

        if (sync)
        {
            EndSync();
        }
    }

    /// <summary>
    /// The one way flow segments leave the pane: at the bottom written to the console and counted
    /// (<see cref="Track"/>, which stores them too); scrolled, stored alone.
    /// </summary>
    private void Emit(List<Segment> segments)
    {
        // The window's width read once for the whole write (2026-10-30, review F25: the fit, the count and the store each read it, and a
        // resize between them laid the write out at one width on the screen and another in the store), the join's test too (review P6-3).
        int width = Width;
        if (_store.JoinNeedsBreak(segments, width))
        {
            // The open row is a picture's, laid out narrower than written (2026-10-29, the resize review): the screen shows it cut at the
            // edge, the store whole, so text joined to it would land in different places — the row is ended first, in both. The break is
            // the bare break (2026-10-30, review F109): the write's pictures, fold and source are its own, so they wait for it — they gave
            // the picture's row the next picture's spans, and made the break a diff of its own. A member stays one: a break that only
            // closes the open line opens no member, and a plain one would end the run.
            var (spans, fold, source) = (_pictureSpans, _foldSpec, _source);
            (_pictureSpans, _foldSpec, _source) = (null, null, null);
            try
            {
                Emit([Segment.LineBreak]);
            }
            finally
            {
                (_pictureSpans, _foldSpec, _source) = (spans, fold, source);
            }
        }

        if (_top >= 0)
        {
            Store(segments, width);
            return;
        }

        if (_bornWidth > width || _store.OpenLineWiderThan(width))
        {
            // Rendered wider than the window (a reply kept at the width it began committing at, a write the window narrowed under, a
            // picture: 2026-10-29, the resize review; 2026-10-30, F25), or joining an open line that was (F112): the store lays it out by
            // the narrower rule, and the screen gets the store's rows.
            EmitFitted(segments, width);
            return;
        }

        _inner.Write(new SegmentList(segments));
        Track(segments, width);
    }

    /// <summary>
    /// <paramref name="segments"/> to the screen as the store lays them out at <paramref name="width"/> (<see cref="Emit"/>'s narrower path):
    /// stored first, then the store's own rows drawn (2026-10-30, review F24/F25/F112: fitted apart, a write joining an open line, a picture's
    /// shared shift and an open line closed by a narrower rule each read one way on the screen and another in the store). The open line's
    /// rows are on the screen already, the cursor at their end; the new rows follow when the store's first rows still read as drawn. When
    /// they don't — the narrower rule cut the open line elsewhere, or a fold moved rows above — nothing is written and the store is marked
    /// reshaped: the draw after this write puts the flow back from the store.
    /// </summary>
    private void EmitFitted(List<Segment> segments, int width)
    {
        var laid = _store.Rows(width);
        int open = _store.OpenLineRows;
        int start = laid.Count - open;
        var head = new List<SegmentLine>(open);
        for (int i = start; i < laid.Count; i++)
        {
            head.Add(laid[i]);
        }

        bool reshaped = _store.Reshaped;
        start -= Store(segments, width);
        var rows = _store.Rows(width);
        if ((_store.Reshaped && !reshaped) || start < 0 || rows.Count < start + open || !Continues(rows, start, head, out int skip))
        {
            _store.MarkReshaped();
            return;
        }

        // The row the cursor stands on (the open line's last) gets the rest of its row; each row after goes on a row of its own.
        int join = start + Math.Max(0, open - 1);
        for (int i = join; i < rows.Count; i++)
        {
            var row = new List<Segment>();
            if (i > join)
            {
                row.Add(Segment.LineBreak);
            }

            row.AddRange(i == join && open > 0 ? After(rows[i], skip) : rows[i]);
            if (row.Count > 0)
            {
                _inner.Write(new SegmentList(row));
                Count(row, width);
            }
        }

        if (!_store.LastLineOpen && rows.Count > start)
        {
            List<Segment> end = [Segment.LineBreak];
            _inner.Write(new SegmentList(end));
            Count(end, width);
        }
    }

    /// <summary>A row's text as written, and as the eye reads it: its trailing blanks with no background left off (2026-10-30, <see cref="EmitFitted"/>).</summary>
    private static (string Written, string Seen) Read(SegmentLine row)
    {
        var text = new System.Text.StringBuilder();
        int seen = 0;
        foreach (var segment in row)
        {
            text.Append(segment.Text);
            int end = segment.Style.Background != Color.Default ? segment.Text.Length : segment.Text.TrimEnd(' ').Length;
            if (end > 0)
            {
                seen = text.Length - segment.Text.Length + end;
            }
        }

        return (text.ToString(), text.ToString(0, seen));
    }

    /// <summary>
    /// Whether the store's rows from <paramref name="start"/> read as the open line's rows on the screen (<paramref name="head"/>): each but
    /// the last reading the same, the last one the start of its row as written — the cursor stands at its end — or the whole row once the
    /// blanks it ended with are dropped. <paramref name="skip"/>: the characters of that row already drawn.
    /// </summary>
    private static bool Continues(IReadOnlyList<SegmentLine> rows, int start, List<SegmentLine> head, out int skip)
    {
        skip = 0;
        for (int k = 0; k < head.Count; k++)
        {
            var drawn = Read(head[k]);
            var now = Read(rows[start + k]);
            if (k < head.Count - 1)
            {
                if (now.Seen != drawn.Seen)
                {
                    return false;
                }
            }
            else if (now.Written.StartsWith(drawn.Written, StringComparison.Ordinal))
            {
                skip = drawn.Written.Length;
            }
            else if (now.Seen == drawn.Seen)
            {
                skip = now.Written.Length;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    /// <summary><paramref name="row"/> from its character <paramref name="skip"/> on.</summary>
    private static List<Segment> After(SegmentLine row, int skip)
    {
        var rest = new List<Segment>();
        foreach (var segment in row)
        {
            if (skip >= segment.Text.Length)
            {
                skip -= segment.Text.Length;
                continue;
            }

            rest.Add(skip == 0 ? segment : new Segment(segment.Text[skip..], segment.Style, segment.Link));
            skip = 0;
        }

        return rest;
    }

    /// <summary><see cref="Emit"/> with the store told whether the segments are a tool run's line, where pictures are and what folds.</summary>
    private void EmitAs(List<Segment> segments, bool member, IReadOnlyList<IReadOnlyList<PictureSpan>>? pictures = null, Scrollback.FoldSpec? fold = null, IRenderable? source = null, int born = 0)
    {
        _member = member;
        _pictureSpans = pictures;
        _foldSpec = fold;
        _source = source;
        int was = _bornWidth;
        if (born > 0)
        {
            _bornWidth = born;
        }

        try
        {
            Emit(segments);
        }
        finally
        {
            _member = false;
            _pictureSpans = null;
            _foldSpec = null;
            _source = null;
            _bornWidth = was;
        }
    }

    // Set around EmitAs for a write the store may render again at another width (2026-10-29, Reflowable).
    private IRenderable? _source;

    // The width the segments being written were rendered at, 0 for the window's (2026-10-29, the resize review): a write's width read
    // once, a streaming reply's commit width (_liveWidth).
    private int _bornWidth;

    // Set around EmitAs for a picture's write (later on 2026-09-24): the spans the store tags its lines with.
    private IReadOnlyList<IReadOnlyList<PictureSpan>>? _pictureSpans;

    // Set around EmitAs for a diff's write (2026-10-04): what of it folds.
    private Scrollback.FoldSpec? _foldSpec;

    // Set around EmitAs: the segments being stored are the open tool run's line.
    private bool _member;

    // The tool write joins the run's last unit (WriteToolLine's sameUnit, 2026-10-04).
    private bool _sameUnit;

    /// <summary>
    /// A write under a menu (2026-11-02, review P8-6) into the store alone, born at <paramref name="born"/>, laid out at <paramref name="width"/>:
    /// the flow's count is the menu's while it is up, as <see cref="ModalAsync{T}"/> says.
    /// </summary>
    private void StoreUnder(List<Segment> segments, int width, int born)
    {
        int was = _bornWidth;
        _bornWidth = born;
        try
        {
            Store(segments, width);
        }
        finally
        {
            _bornWidth = was;
        }
    }

    /// <summary>The segments into the store at <paramref name="width"/>; a scrolled anchor follows the rows the cap dropped, which it returns.</summary>
    private int Store(List<Segment> segments, int width)
    {
        _store.ContinueUnit = _member && _sameUnit;
        _store.StartsMessage = _startsHere;
        int dropped = _store.Append(segments, width, _member, _pictureSpans, _foldSpec, _source, _bornWidth);
        _startsHere = _store.StartsMessage;   // still owed: the write had no text to put it on
        _store.StartsMessage = false;
        _store.ContinueUnit = false;
        if (dropped > 0)
        {
            // The cap's trim on an append (2026-11-02, review P6-5: the find's match stayed on its old row number, and the layout's version
            // never moved, so a find's next Enter took a stale row): the scroll, its anchor's row, the drawn top and the match move with
            // the rows; a trim that reached into the window leaves it stale.
            if (_top >= 0)
            {
                _windowStale |= dropped > _top;
                bool held = _anchoredTop == _top;
                _top = Math.Max(0, _top - dropped);
                _anchoredTop = held ? _top : _anchoredTop;
            }

            _drawnTop = _drawnTop >= 0 ? Math.Max(0, _drawnTop - dropped) : -1;
            if (_findRow >= 0)
            {
                _findRow -= dropped;
                if (_findRow < 0)
                {
                    _findRow = -1;
                    _findStart = -1;
                }
            }

            _layoutVersion++;
        }

        return dropped;
    }

    /// <summary>
    /// The flow back on a blank screen (a scrolled draw or a resize erased it): the store's last
    /// rows, as many as the region holds, written from the top row and counted like any flow
    /// write — the open last line without its break, so the flow cursor sits at its end. At the
    /// bottom only; nothing when the flow is already there.
    /// </summary>
    private void RestoreFlow()
    {
        if (!_blank || _top >= 0)
        {
            return;
        }

        _blank = false;
        var rows = _store.Rows(Width);
        int region = RegionRows(_paneRows);
        int first = Math.Max(0, rows.Count - region);
        _flowCut = first > 0;
        _row = 0;
        _col = 0;
        _lineFull = false;
        for (int i = first; i < rows.Count; i++)
        {
            var segments = new List<Segment>(rows[i].Count + 1);
            segments.AddRange(rows[i]);
            bool last = i == rows.Count - 1;
            if (!last || !_store.LastLineOpen)
            {
                segments.Add(Segment.LineBreak);
            }

            _inner.Write(new SegmentList(segments));
            Count(segments);
        }
    }

    /// <summary>
    /// Flow rows went off the top (<see cref="_flowCut"/>) and the pane this draw lays out leaves room over it for more than the
    /// flow on the screen (2026-10-09): a tall pane closed, a long draft sent, the strip put away. Read after the draw set
    /// <see cref="_paneRows"/>. A reply streaming counts its rows as the last draw laid them out (<see cref="_liveCount"/>), so a
    /// tick under a stream, the live block filling the room, never rewrites the screen.
    /// </summary>
    private bool FlowCutWithRoom() =>
        _flowCut && (_col > 0 ? _row + 1 : _row) + (_live is null ? 0 : _liveCount) + _paneRows < Height;

    public void WriteAnsi(Action<AnsiWriter> write) => _inner.WriteAnsi(write);

    /// <summary>The screen is wiped: the flow starts at the top and the pane is off the screen until the next write.</summary>
    public void Clear(bool home)
    {
        bool? hover;
        if (!Enabled)
        {
            _inner.Clear(home);
            return;
        }

        lock (_gate)
        {
            // The console's clear under the gate (2026-11-02, review P8-5: before it, safe only because every caller batched): no tick or
            // write draws between the wipe and the pane's state forgetting what the screen held.
            _inner.Clear(home);
            _row = 0;
            _col = 0;
            _lineFull = false;
            _drawn = false;
            _drawnScrolled = false;
            _pad = 0;
            _liveRows = 0;
            _store.Clear();
            _top = -1;
            _topAnchor = null;
            _anchoredTop = -1;
            _drawnTop = -1;
            _windowStale = false;
            _blank = false;
            _flowCut = false;
            _builtWidth = Width;
            _builtHeight = Height;
            ForgetLive();
            StopCompanionLocked();   // the welcome splash's robot goes with the screen (2026-10-20)
            _linkHint = null;
            _linkLookedUp = null;
            hover = HoverChangeLocked();
        }

        AskHover(hover);
    }

    // ── The pane ────────────────────────────────────────────────────────────

    /// <summary>Puts the pane on the screen if it is not there (the screen's start).</summary>
    public void Show()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (!_drawn && _batch == 0 && _modal == 0)
            {
                Draw();
            }
        }
    }

    /// <summary>
    /// Several flow writes as one: the pane is lifted once, the writes are counted, and the pane is
    /// drawn once when the scope ends (the screen clear + banner of <c>/clear</c>).
    /// </summary>
    public IDisposable Batch()
    {
        if (!Enabled)
        {
            return Scope.None;
        }

        lock (_gate)
        {
            if (_batch++ == 0 && _drawn)
            {
                // One synchronized frame from the lift to the draw (2026-09-29, the user's report: the hint row, the
                // toolbar and the performance bar flickered at every turn's end — the reply's commit is a batch, and its
                // erase and redraw went out as dozens of writes with nothing holding them).
                BeginSync();
                _batchSync = true;
                Lift();
            }
        }

        return new Scope(() =>
        {
            lock (_gate)
            {
                if (--_batch == 0)
                {
                    if (_modal == 0)
                    {
                        Draw();
                    }

                    if (_batchSync)
                    {
                        _batchSync = false;
                        EndSync();
                    }
                }
            }
        });
    }

    // The outer batch opened a synchronized frame (it began drawn): its end closes it.
    private bool _batchSync;

    /// <summary>
    /// A menu at the flow end: the pane is lifted, <paramref name="work"/> draws and reads keys on
    /// its own (a Spectre prompt erases its region when it closes, so the flow cursor is where it
    /// was), then the pane is drawn again. Writes during the work are not counted.
    /// </summary>
    public async Task<T> ModalAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (!Enabled)
        {
            return await work().ConfigureAwait(false);
        }

        lock (_gate)
        {
            if (_modal++ == 0 && _drawn)
            {
                Lift();
            }
        }

        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                if (--_modal == 0 && _batch == 0)
                {
                    // The pane back as one frame (2026-09-29); the lift above cannot be held — the work draws in between.
                    BeginSync();
                    Draw();
                    EndSync();
                }
            }
        }
    }

    /// <summary>
    /// <see cref="ModalAsync{T}"/> on the pane <paramref name="console"/> renders to — itself, or
    /// the inner console of a <see cref="ConsoleWithInput"/> — and plainly the work when there is
    /// none. The menus call this around every Spectre prompt.
    /// </summary>
    public static Task<T> ModalAsync<T>(IAnsiConsole console, Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(work);
        return console switch
        {
            ScreenPane pane => pane.ModalAsync(work),
            ConsoleWithInput wrapped => ModalAsync(wrapped.Inner, work),
            _ => work(),
        };
    }

    /// <summary>
    /// The overlay: <paramref name="content"/> drawn in place of the input row (the rule stays above
    /// it, <paramref name="hint"/> below it in the hint row, the cursor hidden), the pane growing
    /// upward to fit — the info pane. Content beyond the window is cut at the bottom, one transcript
    /// row always kept. Calling it again replaces the content (a tab switch); the renderable is
    /// kept and laid out again on every redraw, so a resize follows. With <paramref name="input"/>
    /// the input rows stay under the content and the cursor on them (a typed settings edit): the
    /// draft is drawn there as on the plain pane, and what it submits is not written into the flow.
    /// With <paramref name="close"/> the first row ends in the <see cref="CloseGlyph"/> (a menu, an
    /// info pane — never the input line's completion list, which has no title row) and
    /// <see cref="TryHitClose"/> answers a click on it. Disabled: nothing.
    /// <para>A titled overlay holds the pane's height until it closes (2026-10-14, the user's ask): a shorter one shown in
    /// its place (a menu's value picker, a yes/no, a page with fewer rows) gets blank rows under its content up to the
    /// tallest pane drawn since it opened, so the top rule stays put; a taller one grows the pane and is held from then on.
    /// <see cref="CloseOverlay"/> ends the hold, as do a change of the window's height and a new Menus max height.</para>
    /// <para>With <paramref name="aim"/> (2026-11-07) the pane says what's on show: a click aimed at an older layout can be told
    /// (<see cref="ClickIsStale"/>) and the row under the pointer gets a slab, hidden by this draw until the pointer next moves.</para>
    /// <para><paramref name="message"/> (2026-12-30, the user's ask: a pane's response crammed the row under its tabs) is drawn on the upper rule while the
    /// overlay is on show, and gone with it; the pane asks <see cref="FitsRule"/> first and keeps one that doesn't fit in rows of its own.</para>
    /// </summary>
    public void ShowOverlay(IRenderable content, string hint, bool input = false, bool close = false, OverlayAim? aim = null, RuleMessage? message = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(hint);
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            // A pane opening is a natural redraw (2026-10-14): a Hints bar row held blank may go with it. A pane shown again (a
            // menu's key, the completion list's next letter) is not, nor one shown under a held visit (2026-11-29).
            _hintsCollapseDue |= _overlay is null && _visitHolds == 0;
            if (_overlay is null && _visitHolds == 0)
            {
                // A visit starts from its own height (2026-10-14).
                _paneFloor = 0;
                _floorMenuHeight = null;
            }

            _overlay = new Overlay(content, hint, input, close, aim, message);
            _keptShown = false;
            _dismissHit = null;
            HideHoverLocked();
            Redraw();
        }
    }

    /// <summary>The input row and the standing hint again, the cursor shown.</summary>
    public void CloseOverlay()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            // Under a keepShown hold a chord's dismissal outlives the close (2026-12-20), so the visit's loop backs out and the hold's end passes it
            // on; a double-click's closes this pane alone, as ever.
            if (!(_keepHolds > 0 && DismissedByChord))
            {
                SetDismissed(false);
            }

            if (_visitHolds > 0)
            {
                // A held visit (2026-11-29, the user's ask): the height, the Hints bar's row and the drawn rows stay for the pane
                // the visit opens next; the hold's end is the natural redraw. Under a keepShown hold (2026-12-20) the pane stays drawn too,
                // without its aim, so a notice written meanwhile draws above it and not over a bare input line.
                if (_keepHolds > 0 && _overlay is { } shown)
                {
                    _overlay = shown with { Aim = null };
                    _keptShown = true;
                }
                else
                {
                    _overlay = null;
                }

                _hoverTarget = null;
                return;
            }

            _paneFloor = 0;   // the visit's held height goes with it (2026-10-14), a stray close with nothing open too
            _floorMenuHeight = null;
            if (_overlay is null)
            {
                return;
            }

            // The drawn rows stay until the redraw: the lift steps up over them (Draw resets them). A pane closing is a natural
            // redraw (2026-10-14): the Hints bar's row goes with its keys unless another hint stands.
            _overlay = null;
            _hoverTarget = null;
            _hintsCollapseDue = true;
            Redraw();
        }
    }

    /// <summary>
    /// One visit across several panes (2026-11-29, the user's ask: <c>/usage</c>' History and Thinking asked their question at its own
    /// height, the top rule dropping and rising again): until the hold is disposed, <see cref="CloseOverlay"/> keeps the held height
    /// and the drawn rows (no frame of the bare input line) and <see cref="ShowOverlay"/> keeps the floor, so each pane opened from the
    /// visit is padded to its tallest. A change of the window's height or of Menus max height still sets it afresh. Nested holds share
    /// the outer one. Disposing ends it: the floor dropped, the Hints bar free to collapse, and the input line drawn when nothing is on
    /// show. Disabled: a hold that does nothing.
    /// <para>
    /// With <paramref name="keepShown"/> (2026-12-20, the user's ask: <c>/webui</c>'s reset question opened short and its answer threw the pane back
    /// up; <c>/webui</c> writes a notice and asks Tailscale or restarts its server between panes): a closed pane also stays drawn, kept, not open
    /// (<see cref="OverlayOpen"/> false, <see cref="CurrentOverlay"/> none, no dismissal or chord reaches it). Begun over an open pane (<c>/settings</c>
    /// under Alt+W) it takes that pane's mark and keeps it, so the visit's own closes keep its height, and its end hands the pane back
    /// (<see cref="RestoreOverlay"/>) at its own height; with no mark the kept pane goes and the input line is drawn, a chord's dismissal cleared once
    /// nothing is left to pass it to. Nested: the kept pane goes with the last keepShown hold, the height with the outermost hold.
    /// </para>
    /// </summary>
    public IDisposable HoldVisit(bool keepShown = false)
    {
        if (!Enabled)
        {
            return VisitHold.None;
        }

        lock (_gate)
        {
            _visitHolds++;
            if (keepShown && _keepHolds++ == 0 && _overlay is { } shown && !_keptShown)
            {
                _heldMark = new OverlayMark(shown, _paneFloor, _floorMenuHeight, Height);
                _keptShown = true;
            }
        }

        return new VisitHold(this, keepShown);
    }

    private void EndVisitHold(bool keepShown)
    {
        lock (_gate)
        {
            if (_visitHolds == 0)
            {
                return;
            }

            OverlayMark handBack = default;
            if (keepShown && _keepHolds > 0 && --_keepHolds == 0)
            {
                handBack = _heldMark;
                _heldMark = default;
                if (_keptShown)
                {
                    _overlay = null;
                    _keptShown = false;
                    _hoverTarget = null;
                }

                if (!handBack.IsSome && DismissedByChord)
                {
                    SetDismissed(false);   // nothing under the visit to pass the chord on to: the screen runs it (TakeDismissChord)
                }
            }

            if (--_visitHolds > 0)
            {
                if (handBack.IsSome)
                {
                    RestoreOverlay(handBack);
                }

                return;
            }

            _paneFloor = 0;
            _floorMenuHeight = null;
            _hintsCollapseDue = true;
            if (handBack.IsSome)
            {
                RestoreOverlay(handBack);   // the pane the visit began over, at its own height; a chord's dismissal passes on to it
            }
            else if (_overlay is null)
            {
                Redraw();
            }
        }
    }

    private sealed class VisitHold(ScreenPane? pane, bool keepShown = false) : IDisposable
    {
        public static readonly VisitHold None = new(null);
        private ScreenPane? _pane = pane;

        public void Dispose() => Interlocked.Exchange(ref _pane, null)?.EndVisitHold(keepShown);
    }

    /// <summary>
    /// The overlay on show and the pane's held height, for a pane that opens over it to hand back with
    /// <see cref="RestoreOverlay"/> (2026-10-14); none without one, or without the pane.
    /// </summary>
    public OverlayMark CurrentOverlay
    {
        get
        {
            if (!Enabled)
            {
                return default;
            }

            lock (_gate)
            {
                return PaneOpenLocked ? new OverlayMark(_overlay!, _paneFloor, _floorMenuHeight, Height) : default;
            }
        }
    }

    /// <summary>
    /// The pane as <paramref name="mark"/> found it (2026-10-14, the user's ask: a pane opened over a menu — the approval's
    /// details, <c>/settings</c>' folder browse — collapsed it to the input line for a frame as it closed, and the menu then
    /// grew back): with none, <see cref="CloseOverlay"/>; otherwise the overlay it took, drawn again at the height the
    /// mark held (the user's pick: a taller details pane gives the height back, the opener's title on its own row again),
    /// unless the window's height changed meanwhile, when the page sets it afresh. A dismissing double-click is cleared as
    /// <see cref="CloseOverlay"/> clears it, so it closes the nested pane alone — never answering the pane under it (the
    /// approval's ESC is Deny); a chord's dismissal stands (2026-12-19), so the pane under it closes too and the chord runs. The Hints bar's row and the dismissing click's place are left as they are. Disabled: nothing.
    /// </summary>
    public void RestoreOverlay(OverlayMark mark)
    {
        if (!mark.IsSome)
        {
            CloseOverlay();
            return;
        }

        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (!DismissedByChord)
            {
                SetDismissed(false);
            }

            _overlay = (Overlay)mark.Shown!;
            _keptShown = false;
            HideHoverLocked();
            bool same = mark.Height == Height;
            _paneFloor = same ? mark.Floor : 0;
            _floorMenuHeight = same ? mark.MenuHeight : null;
            Redraw();
        }
    }

    /// <summary>The pane again from the flow cursor, unless a batch or a modal will draw it when it ends.</summary>
    private void Redraw()
    {
        if (_batch > 0 || _modal > 0)
        {
            return;
        }

        bool sync = _drawn;
        if (sync)
        {
            BeginSync();
        }

        Lift();
        Draw();
        if (sync)
        {
            EndSync();
        }
    }

    /// <summary>
    /// A spinner in the hint row with <paramref name="label"/> and the time since this call
    /// (<see cref="BusyText"/>) until the scope is disposed; <see cref="BusyScope.SetLabel"/> changes
    /// the label meanwhile and the count runs on. The transcript may be written under it: every
    /// write draws the pane, busy row included. Disabled: a scope that does nothing.
    /// </summary>
    public BusyScope BeginBusy(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (!Enabled)
        {
            return BusyScope.None;
        }

        int slot;
        lock (_gate)
        {
            if (_busyLabels.Count == 0)
            {
                _busySince = _time.GetTimestamp();
                _stageSince = _busySince;
                _frame = 0;
            }

            // Nested (a menu's spinner under a running turn): the inner label shows, the count runs
            // on from the outer's start, and the scope's end brings the outer label back. The scope
            // owns its slot, not its label: SetLabel renames the slot, shown only while it is the top.
            _busyLabels.Add(label);
            slot = _busyLabels.Count - 1;
            _busyLabel = label;
            RedrawHint();
            RefreshGhost();
            RefreshHintsLocked();   // the keys' lead and an armed prompt are the rest's (2026-10-14): the held row goes blank
            PublishBusy();
        }

        RaiseBusyChanged();
        return new BusyScope(this, slot);
    }

    /// <summary>The scope's label, from any thread; nothing once the scope ended. Shown when the scope is the top one; the count is not restarted.</summary>
    private void SetBusyLabel(int slot, string label)
    {
        bool changed = false;
        lock (_gate)
        {
            if (slot >= _busyLabels.Count)
            {
                return;
            }

            _busyLabels[slot] = label;
            if (slot == _busyLabels.Count - 1)
            {
                if (!string.Equals(_busyLabel, label, StringComparison.Ordinal))
                {
                    _stageSince = _time.GetTimestamp();   // a new step: its own clock starts (2026-10-04)
                    changed = true;
                }

                _busyLabel = label;
                RedrawHint();
                PublishBusy();
            }
        }

        if (changed)
        {
            RaiseBusyChanged();
        }
    }

    /// <summary>The scope's end: its slot removed, the label under it back, once.</summary>
    private void EndBusy(int slot)
    {
        lock (_gate)
        {
            if (slot < _busyLabels.Count)
            {
                _busyLabels.RemoveAt(slot);
            }

            _busyLabel = _busyLabels.Count > 0 ? _busyLabels[^1] : null;
            // A turn's end is a natural redraw (2026-10-14): a Hints bar row held blank through it goes, unless the keys come back.
            _hintsCollapseDue |= _busyLabel is null;
            RedrawHint();
            RefreshGhost();
            RefreshHintsLocked();
            PublishBusy();
        }

        RaiseBusyChanged();
    }

    /// <summary>The spinner as it stands, for <see cref="BusyNow"/>: its label and its two clocks' starts, or none.</summary>
    private sealed record BusyState(string Label, long Since, long StageSince);

    // Rewritten under _gate at every start, rename and end; read with no lock (BusyNow).
    private volatile BusyState? _busyState;

    /// <summary>Under <c>_gate</c>: the spinner now, for readers that must not take the lock.</summary>
    private void PublishBusy() => _busyState = _busyLabel is { } label ? new BusyState(label, _busySince, _stageSince) : null;

    /// <summary>
    /// The spinner now, from any thread and never waiting (2026-10-15, the Web UI's status row): its label as the busy row shows it, the time
    /// since it started (a nested one's count is the outer's) and since its label last changed. The pane draws under its lock while it writes to
    /// the console, and a console write can stall (a mouse selection in the terminal), so this reads a copy published under that lock instead of
    /// taking it. Null while no spinner runs, or with the pane disabled.
    /// </summary>
    public BusyReading? BusyNow()
    {
        if (_busyState is not { } state)
        {
            return null;
        }

        long now = _time.GetTimestamp();
        return new BusyReading(state.Label, _time.GetElapsedTime(state.Since, now), _time.GetElapsedTime(state.StageSince, now), state.Since, state.StageSince);
    }

    /// <summary>
    /// The spinner started, its shown label changed, or it ended (2026-10-15): raised after the pane's lock is let go, on the thread that did it.
    /// Subscribers must not block (the Web UI's status nudge).
    /// </summary>
    public event Action? BusyChanged;

    private void RaiseBusyChanged() => BusyChanged?.Invoke();

    /// <summary>The pane's draw lock, for the tests that hold it as a stalled console would (2026-10-15).</summary>
    internal object GateForTests => _gate;

    /// <summary>What the live slot holds (2026-11-02, review P2-4: the tests that see the path worker lay a reply out again).</summary>
    internal IRenderable? LiveForTests
    {
        get
        {
            lock (_gate)
            {
                return _live;
            }
        }
    }

    /// <summary>
    /// A live spinner (<see cref="BeginBusy"/>): <see cref="SetLabel"/> renames it while it runs — a
    /// turn's stage, a download's progress, "transcribing…" — from any thread, and <see cref="Dispose"/>
    /// ends it. The scope renames its own slot, so a stage change under a nested menu spinner never
    /// touches the menu's label and shows once the menu's scope ends. Ended or disabled: nothing.
    /// </summary>
    public sealed class BusyScope : IDisposable
    {
        /// <summary>The scope a disabled pane hands out: every call a no-op.</summary>
        public static readonly BusyScope None = new(null, -1);

        private ScreenPane? _pane;
        private readonly int _slot;

        internal BusyScope(ScreenPane? pane, int slot)
        {
            _pane = pane;
            _slot = slot;
        }

        /// <summary>The spinner's label from now on; the count runs on.</summary>
        public void SetLabel(string label)
        {
            ArgumentNullException.ThrowIfNull(label);
            _pane?.SetBusyLabel(_slot, label);
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _pane, null)?.EndBusy(_slot);
        }
    }

    /// <summary>
    /// The placeholder's row again when the spinner's start or end changed whether it applies
    /// (the empty row under a spinner is bare; the idle row shows the ghost text): the one-row
    /// in-place rewrite blanks or restores it and puts the cursor back. Gated like <see cref="RedrawHint"/>.
    /// </summary>
    private void RefreshGhost()
    {
        if (!_drawn || _batch > 0 || _modal > 0 || _overlay is not null)
        {
            return;
        }

        bool emoji = _emojiShown;
        bool clear = _clearShown;
        bool emojiNow = EmojiButtonApplies(Width);
        if (GhostApplies() == _shownGhostCells > 0 && emojiNow == emoji && ClearButtonApplies(Width, emojiNow) == clear)
        {
            return;
        }

        var shown = LayoutInput(Width, Height - BarRows - _stripRows - _scrollRows);
        if (shown.Rows.Count == _inputRows && _emojiShown == emoji && _clearShown == clear)
        {
            RewriteInputRows(shown);
        }
        else
        {
            Redraw();
        }
    }

    /// <summary>Whether the empty row shows the placeholder now: a sentence set, an empty draft, no overlay, no spinner, and <see cref="GhostShown"/>.</summary>
    private bool GhostApplies() => _placeholder.Length > 0 && _text.Length == 0 && _overlay is null && _busyLabel is null && _ghostShown();

    /// <summary>The placeholder as the row shows it: cut to the row's cells at <paramref name="width"/> (<see cref="Fit"/>), so no row ever fills the width. Pinned.</summary>
    public static string PlaceholderRow(string placeholder, int width) => PlaceholderRow(placeholder, width, emojiButton: false);

    /// <summary><see cref="PlaceholderRow(string, int)"/>, kept clear of the emoji button while <paramref name="emojiButton"/> (2026-10-11, <see cref="EmojiButton"/>).</summary>
    public static string PlaceholderRow(string placeholder, int width, bool emojiButton)
    {
        ArgumentNullException.ThrowIfNull(placeholder);
        return Fit(placeholder, InputLine.AvailableCells(width) - (emojiButton ? EmojiButtonCells : 0));
    }

    /// <summary>
    /// The ghost with its tail (2026-12-12, the user's ask): <paramref name="lead"/>, then <c> · /cmd</c> for each of <paramref name="tail"/>
    /// from <paramref name="start"/> on, wrapping, at most <see cref="GhostTailMax"/>, whole ones only while the row has room (the room
    /// <see cref="PlaceholderRow(string, int, bool)"/> cuts the lead to); never an ellipsis on an entry. A lead too wide is cut as before. Pure.
    /// </summary>
    public static string PlaceholderRow(string lead, IReadOnlyList<string> tail, int start, int width, bool emojiButton) =>
        PlaceholderFit(lead, tail, start, width, emojiButton).Row;

    /// <summary><see cref="PlaceholderRow(string, IReadOnlyList{string}, int, int, bool)"/> and how many entries of the tail it drew. Pure.</summary>
    internal static (string Row, int Count) PlaceholderFit(string lead, IReadOnlyList<string> tail, int start, int width, bool emojiButton)
    {
        ArgumentNullException.ThrowIfNull(lead);
        ArgumentNullException.ThrowIfNull(tail);
        int room = InputLine.AvailableCells(width) - (emojiButton ? EmojiButtonCells : 0);
        if (TextCells.Width(lead) > room || tail.Count == 0)
        {
            return (Fit(lead, room), 0);
        }

        string row = lead;
        int count = 0;
        int first = ((start % tail.Count) + tail.Count) % tail.Count;
        while (count < Math.Min(GhostTailMax, tail.Count))
        {
            string next = row + HintSeparator + tail[(first + count) % tail.Count];
            if (TextCells.Width(next) > room)
            {
                break;
            }

            row = next;
            count++;
        }

        return (row, count);
    }

    /// <summary>
    /// The ghost a draw writes now (called under the pane's lock by both draw sites while <see cref="GhostApplies"/>): a new showing moves the
    /// tail's start past what the last one drew (the first showing of a run at <see cref="GhostStart"/>'s place); a redraw keeps it.
    /// </summary>
    private string GhostRow(int width)
    {
        if (!_ghostShowing)
        {
            _ghostShowing = true;
            if (_placeholderTail.Count > 0)
            {
                _ghostStart = _ghostStart < 0 ? Math.Clamp(GhostStart(_placeholderTail.Count), 0, _placeholderTail.Count - 1)
                    : (_ghostStart + _ghostDrawn) % _placeholderTail.Count;
            }
        }

        var (row, drawn) = PlaceholderFit(_placeholder, _placeholderTail, Math.Max(0, _ghostStart), width, _emojiShown);
        _ghostDrawn = drawn;
        return row;
    }

    /// <summary>The spinner's label beside its elapsed time: <c>thinking 00:12</c>, <c>01:02:03</c> past an hour (<see cref="ElapsedText.Countdown"/>, the timer line's shape). Pinned.</summary>
    public static string BusyText(string label, TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(label);
        return label + " " + ElapsedText.Countdown(elapsed);
    }

    /// <summary>
    /// <see cref="BusyText(string, TimeSpan)"/> with the step's own time first when the label has changed since the spinner started
    /// (2026-10-04, the UI review: a long tool showed only the turn's clock): <c>🛠️ read_file 00:03 · 00:12</c>; null is the bare form. Pinned.
    /// </summary>
    public static string BusyText(string label, TimeSpan elapsed, TimeSpan? step) =>
        step is { } own ? BusyText(label, own) + HintSeparator + ElapsedText.Countdown(elapsed) : BusyText(label, elapsed);

    /// <summary>The dim part a turn's busy row ends with while no pane is open over it (2026-10-04, the UI review). Pinned.</summary>
    public const string StopHint = "Esc to stop";

    /// <summary>
    /// Whether the busy row ends with <see cref="StopHint"/> (2026-10-04): the screen says so while its turn is the one running — not
    /// for a menu's own spinner or a download, which ESC does not stop. False by default.
    /// </summary>
    public Func<bool> StopHintShown
    {
        get => _stopHintShown;
        set => _stopHintShown = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The setting <c>User line style</c> as the screen reads it (2026-10-04): how a sent line is kept in the transcript (<see cref="InputLine.SubmittedMarkup"/>).</summary>
    public Func<string> UserLineStyle
    {
        get => _userLineStyle;
        set => _userLineStyle = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// What a sent line opens with in the transcript (2026-10-12, the setting <c>User avatar</c>, <see cref="InputLine.UserGlyph"/>):
    /// read at each <see cref="CommitInput"/> and each voiced or replayed line. <see cref="InputLine.PromptGlyph"/> by default.
    /// </summary>
    public Func<string> UserGlyph
    {
        get => _userGlyph;
        set => _userGlyph = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Whether the busy row shows the step's own clock beside the turn's (2026-10-04, <see cref="BusyText(string, TimeSpan, TimeSpan?)"/>):
    /// the screen says so while a tool runs; a thinking or writing stage, or any other spinner, keeps the one clock. False by default.
    /// </summary>
    public Func<bool> StepClockShown
    {
        get => _stepClockShown;
        set => _stepClockShown = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The busy row's text past the frame: <see cref="BusyText"/>, and behind <see cref="HintSeparator"/>
    /// the overlay's own hint when one is open under the spinner (<c>thinking 00:12 · ↑/↓ PgUp/PgDn = scroll · ←/→ = tabs · type = find · ESC = close</c>:
    /// a pane opened mid-turn needs its keys named, ESC closing it rather than the turn). An empty
    /// <paramref name="overlayHint"/> is the bare <see cref="BusyText"/>. Pinned.
    /// </summary>
    public static string BusyRow(string label, TimeSpan elapsed, string overlayHint) => BusyRow(label, elapsed, overlayHint, "");

    /// <summary>
    /// <see cref="BusyRow(string, TimeSpan, string)"/> with the <paramref name="queued"/> part between the
    /// label and the overlay's hint (<c>thinking 00:12 · ⏳ 2 queued</c>, 2026-09-18); empty = the row as before. Pinned.
    /// </summary>
    public static string BusyRow(string label, TimeSpan elapsed, string overlayHint, string queued) => BusyRow(label, elapsed, overlayHint, queued, "");

    /// <summary>
    /// <see cref="BusyRow(string, TimeSpan, string, string)"/> with the token tally right after the label (2026-09-25,
    /// <see cref="BusyUsage"/>): <c>thinking 00:12 · ~5.1k / 151.4k · ~3% · ~41 tok/s · ⏳ 2 queued</c> — beside the
    /// spinner, so the two make one zone; empty = the row as before. Pinned.
    /// </summary>
    public static string BusyRow(string label, TimeSpan elapsed, string overlayHint, string queued, string usage)
    {
        ArgumentNullException.ThrowIfNull(overlayHint);
        ArgumentNullException.ThrowIfNull(queued);
        ArgumentNullException.ThrowIfNull(usage);
        return HintRow(HintRow(Labelled(BusyText(label, elapsed), usage), queued), overlayHint);
    }

    /// <summary>The spinner's label, then the tally (the label after it from 2026-09-25 to 2026-11-27, the ComfyUI generation's).</summary>
    private static string Labelled(string busyText, string usage) => HintRow(busyText, usage);

    /// <summary>
    /// The hint row's whole text while a picture is dragged off the strip or the transcript toward the chat line
    /// (2026-09-28, the user's ask and wording, <see cref="InputLine.DropOnLineHint"/>): it stands in for the standing row
    /// and the busy row alike, spinner and tally included — a drag lasts a moment — until null takes it back. No zone of the
    /// row answers a click meanwhile. Any thread; disabled: nothing.
    /// </summary>
    public void SetDragHint(string? text)
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (string.Equals(text, _dragHint, StringComparison.Ordinal))
            {
                return;
            }

            _dragHint = text;
            RedrawHint();
        }
    }

    /// <summary>The text <see cref="SetDragHint"/> put on the hint row, or null.</summary>
    public string? DragHint
    {
        get { lock (_gate) { return _dragHint; } }
    }

    /// <summary>
    /// A custom command's argument hint (2026-12-23, the user's call, the completion review's #23: <c>/review &lt;subject&gt; ["style"]</c> while the
    /// cursor is in its arguments): the input line's, on the Hints bar at rest, after an armed prompt (a drag's hint still owns the Status bar),
    /// until null takes it back. Any thread; disabled: nothing.
    /// </summary>
    public void SetArgumentHint(string? text)
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (string.Equals(text, _argumentHint, StringComparison.Ordinal))
            {
                return;
            }

            _argumentHint = text;
            RefreshHintsLocked();
        }
    }

    /// <summary>The text <see cref="SetArgumentHint"/> put on the Hints bar, or null.</summary>
    public string? ArgumentHint
    {
        get { lock (_gate) { return _argumentHint; } }
    }

    /// <summary>
    /// The hint row's whole text for <paramref name="lasts"/> (2026-10-01, the kill switch's first press, the user's ask: a
    /// second press within the window unloads the embedded model): a warning that must be seen wherever the key was read,
    /// so it stands in for the standing row, a pane's hint and the busy row alike, as <see cref="SetDragHint"/>'s does (a drag
    /// still wins over it). The tick takes it back once it lapses; null takes it back at once. No zone of the row answers a
    /// click meanwhile. Any thread; disabled: nothing.
    /// </summary>
    public void SetAlertHint(string? text, TimeSpan lasts) => SetAlertHint(text, lasts, flash: false);

    /// <summary>
    /// A passing note on the hint row (2026-10-04, the UI review: a copy said nothing): <see cref="SetAlertHint(string?, TimeSpan)"/>'s
    /// slot for <see cref="FlashLasts"/>, in the hint's style rather than the warning's. Any thread; disabled: nothing.
    /// </summary>
    public void Flash(string text) => SetAlertHint(text, FlashLasts, flash: true);

    /// <summary>
    /// The cells the hint row has for its text (2026-12-01, a copied path's flash): one short of the window, as <see cref="WriteHintRow"/> fits
    /// it, so a caller can cut a long text in the middle itself rather than lose its end to the row's own cut.
    /// </summary>
    public int HintRoom => Math.Max(1, Width - 1);

    /// <summary>How long <see cref="Flash"/> stands. Pinned.</summary>
    public static readonly TimeSpan FlashLasts = TimeSpan.FromSeconds(2);

    private void SetAlertHint(string? text, TimeSpan lasts, bool flash)
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _alertFlash = flash;
            _alertUntil = text is null ? 0 : _time.GetUtcNow().UtcTicks + lasts.Ticks;
            if (string.Equals(text, _alertHint, StringComparison.Ordinal))
            {
                return;
            }

            _alertHint = text;
            RedrawHint();
            RefreshHintsLocked();   // the kill switch's alert is the Hints bar's (2026-10-14), a flash the Status bar's
        }
    }

    /// <summary>The text <see cref="SetAlertHint"/> put on the hint row while it stands, or null.</summary>
    public string? AlertHint
    {
        get { lock (_gate) { return _alertHint; } }
    }

    /// <summary>Redraws the hint row if the standing hint changed (a state change with no transcript line).</summary>
    public void RefreshHint()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            // The Hints bar first (2026-10-14): an armed Ctrl+C shows at once, the bar's row coming with it if none stands.
            if (RefreshHintsLocked())
            {
                return;
            }

            if (_busyLabel is null && HintChanged())
            {
                RedrawHint();
            }

            if (ToolbarChanged())
            {
                RedrawToolbar();
            }

            if (PerfChanged())
            {
                RedrawPerf();
            }

            if (HomeChanged())
            {
                RedrawHome();
            }
        }
    }

    /// <summary>
    /// The screen's end: the cursor under the pane, and the alternate buffer left (the shell's
    /// screen comes back as it was, the transcript gone with the buffer), for whatever follows the app.
    /// </summary>
    public void Close()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_drawn)
            {
                // From the cursor's row to the pane's last row (the hint row, or the toolbar under it): over the input rows below it and the lower rule, or the overlay's rows and it.
                _inner.Cursor.Move(CursorDirection.Down, LastRowBelowCursor);
                _inner.WriteLine();
                _drawn = false;
                _drawnScrolled = false;
                if (_overlay is not null)
                {
                    if (!_drawnInput)
                    {
                        _inner.Cursor.Show(true);
                    }

                    _overlay = null;
                    _keptShown = false;
                    _hoverTarget = null;
                    _overlayRows = 0;
                    _drawnOverlay = false;
                    _drawnInput = false;
                    _drawnClose = false;
                    SetDismissed(false);
                    _dismissHit = null;
                    _dismissChord = null;
                }
            }

            LeaveAlternateLocked();
        }
    }

    /// <summary>The alternate buffer left, once (<see cref="Close"/>, or a dispose that never saw a close — the crash path).</summary>
    private void LeaveAlternateLocked()
    {
        if (!_inAlternate)
        {
            return;
        }

        if (_pageTextSent is not null)
        {
            _inner.Write(PageTextReset);
            _pageTextSent = null;
        }

        if (_pageBackgroundSent is not null)
        {
            _inner.Write(PageBackgroundReset);
            _pageBackgroundSent = null;
        }

        _inner.Write(LeaveAlternate);
        _inAlternate = false;
        DiagnosticLog.Debug(Category, AlternateLeftLogLine);
    }

    public void Dispose()
    {
        bool? hover;
        lock (_gate)
        {
            _disposed = true;
            StopCompanionLocked();
            hover = HoverChangeLocked();
            while (_syncDepth > 0)
            {
                EndSync();   // nothing held past the pane's end
            }

            LeaveAlternateLocked();
        }

        _timer?.Dispose();
        AskHover(hover);
    }

    // ── The input row ───────────────────────────────────────────────────────

    /// <summary>
    /// The start of a read: the prompt glyph is written where the cursor is (disabled), or the
    /// row is already on the screen (enabled). Either way the row's bookkeeping starts over. <paramref name="chat"/>: the chat editor's read
    /// (2026-12-06, review #43): the ✕ and ☺ buttons work only there, so another read (a name, a key, a path, <c>/draft</c>) draws neither.
    /// </summary>
    public void BeginInput(bool chat = true)
    {
        Volatile.Write(ref _chatRead, chat);
        if (!Enabled)
        {
            _inner.Write(new RawText(InputLine.PromptGlyph, Theme.User));
            _renderedCells = 0;
            _cursorCell = 0;
            return;
        }

        lock (_gate)
        {
            if (!_drawn && _batch == 0 && _modal == 0)
            {
                Draw();
            }
        }
    }

    /// <summary>
    /// The input area shows the draft <paramref name="text"/> with the cursor at the UTF-16 index
    /// <paramref name="cursor"/>. Enabled, the draft is word-wrapped over the pane's rows
    /// (<see cref="InputLayout.Wrap"/>): the same row count is rewritten in place, a different one
    /// lifts and draws the pane again; under an overlay without an input slot, or while the pane is
    /// lifted, the draft is only remembered. Disabled, the single row shows the slice <see cref="InputLine.Layout"/>
    /// chooses, cells the previous slice used beyond it blanked, the cursor on the row on entry.
    /// <paramref name="anchor"/> is the other end of the line's selection (−1, or the cursor itself,
    /// = none): the stretch between it and the cursor is drawn in <see cref="Theme.SelectedText"/>
    /// on the enabled pane's rows; the disabled row never shows it (its writes stay as they were).
    /// <paramref name="labels"/> are the stretches of <paramref name="text"/> that stand for pasted
    /// blocks (<see cref="PasteBlocks.LabelRanges"/>), drawn in <see cref="Theme.PasteLabel"/> where
    /// the selection does not cover them; null = none.
    /// </summary>
    public void ShowInput(string text, int cursor, int anchor = -1, IReadOnlyList<(int Start, int Length)>? labels = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (_gate)
        {
            ShowInputLocked(text, cursor, anchor, labels);
        }
    }

    /// <summary>The keys typed ahead during a turn, shown on the input rows as they will read when the turn ends (enabled only); <paramref name="labels"/> as in <see cref="ShowInput"/>.</summary>
    public void PreviewInput(string text, IReadOnlyList<(int Start, int Length)>? labels = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (!_drawn || _modal > 0 || _batch > 0 || _overlay is not null)
            {
                return;
            }

            ShowInputLocked(text, text.Length, -1, labels);
        }
    }

    /// <summary>
    /// Enter: the row becomes the transcript's <c>› text</c> line. Disabled, the row is rewritten
    /// from its first cell as a normal markup line (it may wrap now) and ended; enabled, the line
    /// is written into the flow (the lift steps up from the cursor's row over the whole area) and
    /// the pane comes back with one empty row. Under an overlay with an input slot the submission
    /// is the overlay's (a settings value): nothing is written, the slot is emptied.
    /// <paramref name="preview"/>, when not empty, is the start of the line's collapsed pastes
    /// (<see cref="InputLine.PreviewText"/>), written under the line in the same write, dim
    /// (<see cref="InputLine.PreviewMarkup"/>).
    /// </summary>
    public void CommitInput(string submitted, string preview = "")
    {
        ArgumentNullException.ThrowIfNull(submitted);
        ArgumentNullException.ThrowIfNull(preview);
        string under = preview.Length == 0 ? "" : InputLine.PreviewMarkup(preview) + Environment.NewLine;
        if (!Enabled)
        {
            // The row was typed behind the prompt glyph; the sent line may open with the user avatar, a cell wider.
            string glyph = _userGlyph();
            _inner.Cursor.Move(CursorDirection.Left, TextCells.Width(InputLine.PromptGlyph) + _cursorCell);
            _inner.Write(new Markup(InputLine.SubmittedMarkup(submitted, _userLineStyle(), glyph)));
            int stale = _renderedCells - TextCells.Width(submitted) - (TextCells.Width(glyph) - TextCells.Width(InputLine.PromptGlyph));
            if (stale > 0)
            {
                _inner.Write(new RawText(new string(' ', stale)));
            }

            _inner.WriteLine();
            if (under.Length > 0)
            {
                _inner.Write(new Markup(under));
            }

            ResetInputRow();
            Committed?.Invoke(submitted);
            return;
        }

        lock (_gate)
        {
            if (_overlay is { Input: true })
            {
                ShowInputLocked("", 0);
                return;
            }

            ResetInputRow();
            // A sent line is a natural redraw (2026-10-14): a Hints bar row held blank goes with the write that follows.
            _hintsCollapseDue = true;
            // A sent line is the bottom: the flow comes back under the window before the line joins it.
            if (_top >= 0)
            {
                _top = -1;
                Redraw();
            }
        }

        // A sent line starts a message (2026-11-01, message jumps), a typed slash command's too: the rule is what the screen shows. The
        // start rides with the write (2026-11-02), so a reply committed ahead of it under the same lock never takes it.
        // The preview folds past its first lines once the next thing is said (2026-10-04, SentLineView).
        WriteMessageStart(new SentLineView(InputLine.SubmittedMarkup(submitted, _userLineStyle(), _userGlyph()), preview.Length == 0 ? "" : InputLine.PreviewMarkup(preview)));
        Committed?.Invoke(submitted);
    }

    /// <summary>
    /// A sent line went into the transcript (2026-10-14, the Web UI's copy of it): the line as the row showed it, its pastes collapsed. Not a
    /// pane's typed value (a setting, a plan's feedback), which stays in its pane. Runs on the committing task.
    /// </summary>
    public Action<string>? Committed { get; set; }

    /// <summary>
    /// The read ended without a submission (ESC, the wake word, an alert, no keyboard). Disabled,
    /// the cursor steps past the row and the row stays in the transcript; enabled, the area is
    /// simply emptied (back to one row).
    /// </summary>
    public void ClearInput()
    {
        if (!Enabled)
        {
            _inner.Cursor.Move(CursorDirection.Right, _renderedCells - _cursorCell);
            _inner.WriteLine();
            ResetInputRow();
            return;
        }

        lock (_gate)
        {
            ShowInputLocked("", 0);
        }
    }

    // ── Measuring ───────────────────────────────────────────────────────────

    /// <summary>The rows <paramref name="renderable"/> takes at <paramref name="width"/> on <paramref name="console"/>.</summary>
    public static int MeasureRows(IRenderable renderable, IAnsiConsole console, int width) =>
        RenderLines(renderable, console, width).Count;

    /// <summary>
    /// <paramref name="renderable"/> laid out at <paramref name="width"/> on <paramref name="console"/>, one
    /// <see cref="SegmentLine"/> per row: the layout the overlay draw does, for a caller that shows a
    /// window of it (the info pane's viewport).
    /// </summary>
    public static List<SegmentLine> RenderLines(IRenderable renderable, IAnsiConsole console, int width)
    {
        ArgumentNullException.ThrowIfNull(renderable);
        ArgumentNullException.ThrowIfNull(console);
        var options = RenderOptions.Create(console, console.Profile.Capabilities);
        return Segment.SplitLines(renderable.Render(options, width));
    }

    // ── Internals (all under _gate) ─────────────────────────────────────────

    private void ShowInputLocked(string text, int cursor, int anchor = -1, IReadOnlyList<(int Start, int Length)>? labels = null)
    {
        if (!Enabled)
        {
            ShowSingleRow(text, cursor);
            return;
        }

        _text = text;
        _cursor = Math.Clamp(cursor, 0, text.Length);
        _anchor = anchor < 0 || anchor == _cursor ? -1 : Math.Min(anchor, text.Length);
        _hintsQuietSince = _time.GetUtcNow().UtcTicks;   // a key: the Hints bar's idle clock starts again (2026-10-14)
        _labels = labels ?? Array.Empty<(int, int)>();
        if (!_drawn || _batch > 0 || _modal > 0 || _overlay is { Input: false } || ResizePending)
        {
            // Under an overlay without a slot, or lifted for a menu or a batch: remembered, drawn when the pane comes back. And while a
            // resize waits for its tick (2026-11-02, review P8-2: the rows were rewritten from a column the terminal had clamped, over the
            // prompt glyph, on every key of a drag): the tick's rebuild draws the draft.
            return;
        }

        int firstRow = _firstRow;
        bool emoji = _emojiShown;
        bool clear = _clearShown;
        var shown = LayoutInput(Width, Height - BarRows - _stripRows - _scrollRows);
        if (_stripRows > 0 && (text.Length == 0) != _drawnStripHighlight)
        {
            // The draft emptied or filled under a highlighted strip: the highlight follows it, the whole pane again.
            Redraw();
        }
        else if (shown.Rows.Count == _inputRows && firstRow == _firstRow && _emojiShown == emoji && _clearShown == clear)
        {
            // A button that came or went (the ✕ on the first character or the clear, 2026-12-05) is past the rewrite's cells: redrawn below.
            RewriteInputRows(shown);
            // A hint that reads the draft (the splash hint, 2026-09-20) follows it on the same
            // key, not at the next tick; under an overlay's slot the standing hint is the overlay's.
            // The Hints bar's first (2026-10-14): a row that comes with the hint reshapes the pane.
            if (RefreshHintsLocked())
            {
                return;
            }

            if (_busyLabel is null && HintChanged())
            {
                RedrawHint();
            }
        }
        else
        {
            // The area grows or shrinks: the padding and the flow row are Draw's business.
            Redraw();
        }
    }

    /// <summary>The disabled pane's row, where the cursor is: the slice around the cursor, the stale cells blanked.</summary>
    private void ShowSingleRow(string text, int cursor)
    {
        var (visible, cursorCell) = InputLine.Layout(text, cursor, InputLine.AvailableCells(Width));
        int visibleCells = TextCells.Width(visible);
        int available = InputLine.AvailableCells(Width);
        int pad = Math.Clamp(_renderedCells - visibleCells, 0, Math.Max(0, available - visibleCells));

        _inner.Cursor.Move(CursorDirection.Left, _cursorCell);
        _inner.Write(new RawText(pad > 0 ? visible + new string(' ', pad) : visible, Theme.User));
        _inner.Cursor.Move(CursorDirection.Left, visibleCells + pad - cursorCell);

        _renderedCells = visibleCells;
        _cursorCell = cursorCell;
    }

    /// <summary>
    /// The same number of rows again, in place: from the cursor's row up to the area's first row,
    /// each row's text rewritten after its prefix with the cells the previous text used beyond it
    /// blanked, then the cursor to its new row and cell. Nothing above the area moves.
    /// </summary>
    private void RewriteInputRows(ShownInput shown)
    {
        var (rows, cursorRow, cursorCol) = (shown.Rows, shown.CursorRow, shown.CursorCol);
        // Kept to the wrap's cells, the pad never reaches the emoji button's: it stands through every rewrite.
        int available = InputCells(Width);
        int prefix = TextCells.Width(InputLine.PromptGlyph);
        bool sync = rows.Count > 1;
        if (sync)
        {
            BeginSync();
            _inner.Cursor.Show(false);
        }

        _inner.Cursor.Move(CursorDirection.Up, _cursorRow);
        _inner.Cursor.Move(CursorDirection.Left, _cursorCell);
        int endCol = 0;
        int ghostCells = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (i > 0)
            {
                _inner.WriteLine();
                _inner.Write(new RawText(InputLine.ContinuationIndent, Theme.User));
            }

            // The first row of an empty draft carries the placeholder instead of the draft's
            // text; the cells the last draw gave the ghost count as the row's previous cells,
            // so the first key blanks them and a Backspace to nothing writes the ghost again.
            string row = rows[i];
            string? ghost = i == 0 && row.Length == 0 && GhostApplies() ? GhostRow(Width) : null;
            if (i == 0 && ghost is null)
            {
                _ghostShowing = false;   // a draft, the spinner or an overlay: the next ghost is a new showing (2026-12-12)
            }

            int cells = ghost is null ? TextCells.Width(row) : TextCells.Width(ghost);
            int previous = (i < _shownRows.Count ? TextCells.Width(_shownRows[i]) : 0) + (i == 0 ? _shownGhostCells : 0);
            int pad = Math.Clamp(previous - cells, 0, Math.Max(0, available - cells));
            if (ghost is null)
            {
                WriteRowText(row, shown.Starts[i], pad);
            }
            else
            {
                _inner.Write(new RawText(pad > 0 ? ghost + new string(' ', pad) : ghost, Theme.Placeholder));
                ghostCells = cells;
            }

            endCol = cells + pad;
        }

        int up = rows.Count - 1 - cursorRow;
        if (up > 0)
        {
            _inner.Cursor.Move(CursorDirection.Up, up);
            ColumnZero();
            _inner.Cursor.Move(CursorDirection.Right, prefix + cursorCol);
        }
        else
        {
            _inner.Cursor.Move(CursorDirection.Left, endCol - cursorCol);
        }

        if (sync)
        {
            _inner.Cursor.Show(true);
            EndSync();
        }

        SetShown(shown, ghostCells);
    }

    /// <summary>The drawn state: what the rows show, where each starts in the draft, where the cursor is, and the cells the placeholder took on the first row (0 = none).</summary>
    private void SetShown(ShownInput shown, int ghostCells)
    {
        _shownRows = shown.Rows;
        _shownStarts = shown.Starts;
        _shownNext = shown.Next;
        _inputRows = shown.Rows.Count;
        _cursorRow = shown.CursorRow;
        _cursorCell = shown.CursorCol;
        _shownGhostCells = ghostCells;
    }

    /// <summary>The rows the area shows, each row's first index in the draft and the next row's start (−1 for the draft's last row), and the cursor among them.</summary>
    private sealed record ShownInput(List<string> Rows, List<int> Starts, List<int> Next, int CursorRow, int CursorCol);

    /// <summary>
    /// The draft laid out at <paramref name="width"/>, cut to the rows the window allows with the
    /// viewport moved just far enough to keep the cursor's row in view: the rows to draw, and the
    /// cursor's row and cell among them.
    /// </summary>
    private ShownInput LayoutInput(int width, int height)
    {
        // The emoji button's room is decided here, so the draw, the rewrites and the hits all wrap as this layout did.
        _emojiShown = EmojiButtonApplies(width);
        _emojiColumn = width - 2;
        _clearShown = ClearButtonApplies(width, _emojiShown);   // 2026-12-05: before the ☺, or in its place without it
        _clearColumn = _emojiShown ? width - 4 : width - 2;
        var layout = InputLayout.Wrap(_text, _cursor, InputCells(width));
        int shown = Math.Min(layout.Rows.Count, MaxInputRows(height));
        if (layout.CursorRow < _firstRow)
        {
            _firstRow = layout.CursorRow;
        }
        else if (layout.CursorRow >= _firstRow + shown)
        {
            _firstRow = layout.CursorRow - shown + 1;
        }

        _firstRow = Math.Clamp(_firstRow, 0, layout.Rows.Count - shown);
        var rows = new List<string>(shown);
        var starts = new List<int>(shown);
        var next = new List<int>(shown);
        for (int i = 0; i < shown; i++)
        {
            int r = _firstRow + i;
            rows.Add(layout.Rows[r]);
            starts.Add(layout.Starts[r]);
            next.Add(r + 1 < layout.Starts.Count ? layout.Starts[r + 1] : -1);
        }

        return new ShownInput(rows, starts, next, layout.CursorRow - _firstRow, layout.CursorCol);
    }

    /// <summary>
    /// Whether the pane can place a click at all (2026-10-16, the right-click paste on the input row alone): shown, and the
    /// console says where its cursor is. False — no pane, or a terminal that doesn't answer — and a right-click pastes
    /// wherever it lands, as before, since <see cref="TryHitInput(int, int, out int)"/> could never say it was on the row.
    /// </summary>
    public bool CanPlaceClicks
    {
        get
        {
            if (!Enabled)
            {
                return false;
            }

            lock (_gate)
            {
                return _geometry?.CursorTop() is int;
            }
        }
    }

    /// <summary>
    /// Where in the draft a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>)
    /// lands: the UTF-16 index of the element under it, the row's end past its last character.
    /// False when the click is not on a drawn input row (the transcript, a rule, the hint), when
    /// the pane is lifted or under an overlay without an input slot (an overlay's own rows answer
    /// to <see cref="TryHitOverlay"/>), or when the console cannot say where the cursor is.
    /// The click's row is measured from <see cref="ScreenGeometry.CursorTop"/>: the terminal's
    /// cursor is on the area's row <c>_cursorRow</c>, so the area starts <c>_cursorRow</c> rows above it.
    /// </summary>
    public bool TryHitInput(int x, int y, out int index) => TryHitInput(x, y, out index, out _);

    /// <summary>
    /// <see cref="TryHitInput(int, int, out int)"/>, and the display index of the element the pointer is on
    /// (<paramref name="under"/>, 2026-09-30, the double-click's word): the same as <paramref name="index"/> on a
    /// character, the row's last element past its end — never the space a word wrap dropped there, nor the next row's
    /// start — and the row's end on an empty row.
    /// </summary>
    public bool TryHitInput(int x, int y, out int index, out int under)
    {
        index = 0;
        under = 0;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _batch > 0 || _modal > 0 || _overlay is { Input: false } || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            int r = y - (top - _cursorRow);
            if (r < 0 || r >= _inputRows)
            {
                return false;
            }

            string row = _shownRows[r];
            int col = Math.Max(0, x - TextCells.Width(InputLine.PromptGlyph));
            // The walk is InputLayout's (shared with the Up/Down row moves since 2026-09-21): past a
            // row broken by cells, the last character of this row is what the click meant.
            index = _shownStarts[r] + InputLayout.IndexInRow(row, col, _shownNext[r] >= 0 && _shownStarts[r] + row.Length == _shownNext[r]);
            under = row.Length > 0 && col >= TextCells.Width(row)
                ? _shownStarts[r] + row.Length - TextCells.ElementLengthBefore(row, row.Length)
                : index;
            return true;
        }
    }

    /// <summary>
    /// The draft's caret one row up or down (2026-09-21, <paramref name="delta"/> −1 / +1) at cell
    /// column <paramref name="preferredCol"/> (−1 = the caret's own column): the display index it lands
    /// on (<see cref="InputLayout.IndexAt"/>) and the column used, which the line keeps as its goal
    /// column across a run of arrows. False — the key is history — when the pane is off, the draft
    /// is one row, or the target row is outside it. Laid out from the held text at the current width
    /// under the gate, as the draw does; nothing drawn.
    /// </summary>
    public bool TryStepInputRow(int delta, int preferredCol, out int index, out int col)
    {
        index = 0;
        col = 0;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            var layout = InputLayout.Wrap(_text, _cursor, InputCells(Width));
            int target = layout.CursorRow + delta;
            if (layout.Rows.Count < 2 || target < 0 || target >= layout.Rows.Count)
            {
                return false;
            }

            col = preferredCol < 0 ? layout.CursorCol : preferredCol;
            index = layout.IndexAt(target, col);
            return true;
        }
    }

    /// <summary>
    /// Which drawn overlay content row a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>)
    /// lands on (0 = the overlay's first line; the column does not matter). False when no overlay
    /// is drawn, the click is off its rows (the transcript, a rule, an input slot, the hint), the
    /// pane is lifted, or the console cannot say where the cursor is. The overlay's first row is
    /// <see cref="CursorDepth"/> rows above the terminal's cursor: 0 without a slot (the hidden
    /// cursor rests on that very row), the overlay's rows plus the cursor's input row with one.
    /// </summary>
    public bool TryHitOverlay(int x, int y, out int row)
    {
        row = 0;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || !_drawnOverlay || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            int r = y - (top - CursorDepth);
            if (r < 0 || r >= _overlayRows)
            {
                return false;
            }

            row = r;
            return true;
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) lands on the
    /// drawn overlay's <see cref="CloseGlyph"/> (2026-09-18): its first row, from the cell before
    /// the glyph to the screen's last column — three cells, a target for a mouse. False when no
    /// glyph was drawn (no overlay, one shown without <c>close</c>, no room), when the pane is lifted, or when the console cannot say where the cursor is.
    /// The readers treat a hit as the ESC key.
    /// </summary>
    public bool TryHitClose(int x, int y)
    {
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || !_drawnOverlay || _closeColumn < 0 || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            return y == top - CursorDepth && x >= _closeColumn - 1 && x <= Math.Max(_closeColumn, _lastWidth - 1);
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) lands off the
    /// drawn pane — the transcript above it, either rule, the hint row — while an overlay shown
    /// with <c>close</c> is drawn (2026-09-18): a menu or an info pane, never the input line's
    /// completion list. False on the overlay's rows, on its input slot, when the pane is lifted,
    /// or when the console cannot say where the cursor is. Two such clicks within
    /// <see cref="DoubleClick.Interval"/> are the readers' <see cref="Dismiss"/>.
    /// </summary>
    public bool TryHitOutside(int x, int y)
    {
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || !_drawnOverlay || !_drawnClose || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            int first = top - CursorDepth;
            int last = first + _overlayRows + (_drawnInput ? _inputRows : 0) - 1;
            return y < first || y > last;
        }
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) lands on the
    /// drawn hint row — the pane's last row, any column (2026-09-18: the input line's double-click
    /// there opens the settings). False under an overlay (that hint row is the overlay's, and the
    /// overlay reads the click), when the pane is lifted, or when the console cannot say where the
    /// cursor is. The hint row is <see cref="HintRowBelowCursor"/> rows under the terminal's
    /// cursor, the offset <see cref="RedrawHint"/> writes it at.
    /// </summary>
    public bool TryHitHint(int x, int y) => TryHitHint(x, y, out _);

    /// <summary>
    /// <see cref="TryHitHint(int, int)"/> naming the part of the row under the click
    /// (2026-09-18): <see cref="HintZone.Strip"/> with the speech glyph and its first column,
    /// <see cref="HintZone.Trailer"/> over the model name at the right edge and <see cref="HintZone.Mark"/>
    /// over its reasoning mark on the last cells (2026-09-21), <see cref="HintZone.Usage"/> over the token tally (2026-09-21), <see cref="HintZone.Row"/>
    /// anywhere else — the separators between the glyphs included.
    /// The zones are those of the standing row as last drawn; under the busy row the strip keeps its
    /// glyphs (2026-09-24, the brain's mid-turn cancel), the spinner and its label are
    /// <see cref="HintZone.Usage"/> and every other hit is the row.
    /// While the transcript is scrolled the scroll's own row over the upper rule (<see cref="ScrolledRow"/>, 2026-10-01)
    /// answers too, <see cref="HintZone.Scrolled"/> at any column, so a double-click on the scroll's hint is the bottom
    /// again; the hint row keeps its zones then (until that day it was the scroll's, its row <see cref="HintZone.Scrolled"/>).
    /// </summary>
    public bool TryHitHint(int x, int y, out HintHit hit)
    {
        hit = default;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            if (_scrollRows > 0 && y == top - ScrollRowAboveCursor)
            {
                hit = new HintHit(HintZone.Scrolled, "", -1);
                return true;
            }

            if (_hintsRows > 0 && y == top + HintsRowBelowCursor)
            {
                // The Hints bar (2026-10-14): plain text from edge to edge — no glyph, tally or timers; a zone of its own since 2026-12-18.
                hit = new HintHit(HintZone.HintsBar, "", -1);
                return true;
            }

            if (y != top + HintRowBelowCursor)
            {
                return false;
            }

            hit = HintHitAt(_hintStrip, _hintStripColumn, _trailerColumn, _trailerEnd, _markColumn, _markEnd, _hintPathColumn, _hintPathCells, -1, 0, _usageColumn, _usageCells, _labelColumn, _labelCells, x, _hintKvColumn, _hintKvCells, _unloadedColumn);
            if (hit.Zone == HintZone.Row && _tallyColumn >= 0 && x >= _tallyColumn && x < _tallyColumn + _tallyCells)
            {
                hit = new HintHit(HintZone.Usage, "", _tallyColumn);   // the busy row's tally apart from the spinner (2026-10-13)
            }

            return true;
        }
    }

    /// <summary>
    /// The zone of column <paramref name="x"/> on a standing row whose strip is <paramref name="strip"/>
    /// (from column 0) and whose trailer starts at <paramref name="trailerColumn"/> (−1 for none). Pinned.
    /// </summary>
    public static HintHit HintHitAt(string strip, int trailerColumn, int x) => HintHitAt(strip, trailerColumn, -1, 0, x);

    /// <summary>
    /// <see cref="HintHitAt(string, int, int)"/> with the queued part's place (2026-09-18): the
    /// <paramref name="queuedCells"/> from <paramref name="queuedColumn"/> (−1 for none) are
    /// <see cref="HintZone.Queued"/>, its first column the hit's. Until 2026-10-01 a <c>scrolled</c> flag made the row
    /// <see cref="HintZone.Scrolled"/>; the scroll's hint has its own row since (<see cref="ScrolledRow"/>). Pinned.
    /// </summary>
    public static HintHit HintHitAt(string strip, int trailerColumn, int queuedColumn, int queuedCells, int x) =>
        HintHitAt(strip, trailerColumn, queuedColumn, queuedCells, -1, 0, x);

    /// <summary>
    /// <see cref="HintHitAt(string, int, int, int, int)"/> with the usage zone's place
    /// (2026-09-21): the <paramref name="usageCells"/> from <paramref name="usageColumn"/> (−1 for
    /// none) are <see cref="HintZone.Usage"/>, its first column the hit's — the token tally on the
    /// standing row, the spinner and its label on the busy row; behind the trailer and the queued
    /// part, ahead of the strip. Pinned.
    /// </summary>
    public static HintHit HintHitAt(string strip, int trailerColumn, int queuedColumn, int queuedCells, int usageColumn, int usageCells, int x) =>
        HintHitAt(strip, trailerColumn, -1, queuedColumn, queuedCells, usageColumn, usageCells, x);

    /// <summary>
    /// <see cref="HintHitAt(string, int, int, int, int, int, int)"/> with the mark's place
    /// (2026-09-21): from <paramref name="markColumn"/> (−1 for none) to the row's end is
    /// <see cref="HintZone.Mark"/>, its first column the hit's, ahead of the trailer — which is
    /// then the name and the separator before the mark. Pinned.
    /// </summary>
    public static HintHit HintHitAt(string strip, int trailerColumn, int markColumn, int queuedColumn, int queuedCells, int usageColumn, int usageCells, int x) =>
        HintHitAt(strip, trailerColumn, markColumn, queuedColumn, queuedCells, usageColumn, usageCells, -1, 0, x);

    /// <summary>
    /// <see cref="HintHitAt(string, int, int, int, int, int, int, int)"/> with the label's place (2026-09-28): the
    /// <paramref name="labelCells"/> from <paramref name="labelColumn"/> (−1 for none) are <see cref="HintZone.Label"/>, its
    /// first column the hit's — inside the usage zone on the busy row, so ahead of it. Pinned.
    /// </summary>
    public static HintHit HintHitAt(string strip, int trailerColumn, int markColumn, int queuedColumn, int queuedCells, int usageColumn, int usageCells, int labelColumn, int labelCells, int x) =>
        HintHitAt(strip, 0, trailerColumn, int.MaxValue, markColumn, int.MaxValue, queuedColumn, queuedCells, usageColumn, usageCells, labelColumn, labelCells, x);

    /// <summary>
    /// <see cref="HintHitAt(string, int, int, int, int, int, int, int, int, int)"/> with the strip at <paramref name="stripColumn"/> and
    /// the model's name and its mark ending before <paramref name="trailerEnd"/> and <paramref name="markEnd"/> (2026-10-12, Hint bar's
    /// order: the strip and the model anywhere on the row; 0 and open ends are the row as it always was). Pinned.
    /// </summary>
    public static HintHit HintHitAt(string strip, int stripColumn, int trailerColumn, int trailerEnd, int markColumn, int markEnd, int queuedColumn, int queuedCells, int usageColumn, int usageCells, int labelColumn, int labelCells, int x) =>
        HintHitAt(strip, stripColumn, trailerColumn, trailerEnd, markColumn, markEnd, -1, 0, queuedColumn, queuedCells, usageColumn, usageCells, labelColumn, labelCells, x);

    /// <summary>
    /// The widest <c>HintHitAt</c>: <see cref="HintHitAt(string, int, int, int, int, int, int, int, int, int, int, int, int)"/> with the working
    /// directory's <paramref name="pathCells"/> from <paramref name="pathColumn"/> (−1 for none; later on 2026-10-12): <see cref="HintZone.Path"/>;
    /// and the KV cache item's <paramref name="kvCells"/> from <paramref name="kvColumn"/> (−1 for none, 2026-12-05; its precision's cells
    /// leading the name from 2026-12-04 until then): <see cref="HintZone.Kv"/>. The path's shell mark, a zone of its own from
    /// 2026-12-03, went on 2026-12-04 (the user's call: the toolbar's own items say it). <paramref name="unloadedColumn"/> (−1 for none,
    /// 2026-12-31) is 💤 at the mark's end: <see cref="HintZone.Unloaded"/>, ahead of the mark, which keeps the cells before it. Pinned.
    /// </summary>
    public static HintHit HintHitAt(string strip, int stripColumn, int trailerColumn, int trailerEnd, int markColumn, int markEnd, int pathColumn, int pathCells, int queuedColumn, int queuedCells, int usageColumn, int usageCells, int labelColumn, int labelCells, int x, int kvColumn = -1, int kvCells = 0, int unloadedColumn = -1)
    {
        ArgumentNullException.ThrowIfNull(strip);
        if (unloadedColumn >= 0 && x >= unloadedColumn && x < markEnd)
        {
            return new HintHit(HintZone.Unloaded, "", unloadedColumn);
        }

        if (markColumn >= 0 && x >= markColumn && x < markEnd)
        {
            return new HintHit(HintZone.Mark, "", markColumn);
        }

        if (trailerColumn >= 0 && x >= trailerColumn && x < trailerEnd)
        {
            return new HintHit(HintZone.Trailer, "", trailerColumn);
        }

        if (kvColumn >= 0 && x >= kvColumn && x < kvColumn + kvCells)
        {
            return new HintHit(HintZone.Kv, "", kvColumn);
        }

        if (pathColumn >= 0 && x >= pathColumn && x < pathColumn + pathCells)
        {
            return new HintHit(HintZone.Path, "", pathColumn);
        }

        if (queuedColumn >= 0 && x >= queuedColumn && x < queuedColumn + queuedCells)
        {
            return new HintHit(HintZone.Queued, "", queuedColumn);
        }

        if (labelColumn >= 0 && x >= labelColumn && x < labelColumn + labelCells)
        {
            return new HintHit(HintZone.Label, "", labelColumn);
        }

        if (usageColumn >= 0 && x >= usageColumn && x < usageColumn + usageCells)
        {
            return new HintHit(HintZone.Usage, "", usageColumn);
        }

        if (x >= stripColumn && TryStripGlyphAt(strip, x - stripColumn, out string glyph, out int column))
        {
            return new HintHit(HintZone.Strip, glyph, column + stripColumn);
        }

        return new HintHit(HintZone.Row, "", -1);
    }

    /// <summary>
    /// The glyph of <paramref name="strip"/> (from column 0) under column <paramref name="x"/> and
    /// its first column, walking the strip's elements by their cell width; false on a blank, a
    /// separator, or past the strip. The hint row's strip and the toolbar's share it. A variation
    /// selector (U+FE0F/U+FE0E) after a glyph belongs to it — <c>⚙️</c> is one two-cell glyph, not a
    /// gear and a selector cell (later on 2026-09-21, for the toolbar's gear, tools and detective),
    /// so the glyph handed back is the whole string a caller compares against.
    /// </summary>
    private static bool TryStripGlyphAt(string strip, int x, out string glyph, out int column) =>
        TryStripGlyphAt(strip, x, TextCells.NarrowSelectorSequences, out glyph, out column);

    /// <summary>
    /// <see cref="TryStripGlyphAt(string, int, out string, out int)"/> for a terminal that draws a selector sequence one cell
    /// wide (<paramref name="narrow"/>, <see cref="TextCells.NarrowSelectorSequences"/>): Terminal.app moves one cell for
    /// <c>⚙️</c> but paints the picture two wide, over the blank after it (2026-10-06, the user's report: the right half of the
    /// gear and the tools opened /settings as a blank does), so such a glyph also takes a click on the blank cell it covers.
    /// The strip's last glyph too (2026-12-16, the user's report: the Status bar's 🕶️, alone there, answered on its left half only).
    /// </summary>
    private static bool TryStripGlyphAt(string strip, int x, bool narrow, out string glyph, out int column)
    {
        column = 0;
        int i = 0;
        while (i < strip.Length && column <= x)
        {
            int width = TextCells.ElementWidth(strip, i, out int length, narrow);
            length = Math.Max(1, length);
            bool selected = false;
            if (i + length < strip.Length && strip[i + length] is '\uFE0F' or '\uFE0E')
            {
                width += TextCells.ElementWidth(strip, i + length, out int selector, narrow);
                length += selector;
                selected = true;
            }

            int reach = narrow && selected && width == 1 && (i + length >= strip.Length || strip[i + length] == ' ') ? 2 : width;
            if (x < column + reach && !string.IsNullOrWhiteSpace(strip.AsSpan(i, length).ToString()))
            {
                glyph = strip.Substring(i, length);
                return true;
            }

            column += width;
            i += length;
        }

        glyph = "";
        column = -1;
        return false;
    }

    /// <summary>
    /// Whether a click at buffer cell (<paramref name="x"/>, <paramref name="y"/>) lands on the
    /// drawn toolbar (2026-09-21) — wherever <see cref="BarOrder"/> put it — naming the part under
    /// it (<see cref="ToolbarHitAt"/>). It answers under the busy row (the pane glyphs work under
    /// a reply, as the tally does) and while scrolled; false under an overlay (the row is off the
    /// pane there: a double-click is the overlay's dismiss, <see cref="TryHitOutside"/>, and
    /// <see cref="OffPaneHitAt"/> names the part for the screen's switch), when no bar is drawn,
    /// when the pane is lifted, or when the console cannot say where the cursor is.
    /// The performance bar answers anywhere on it (<see cref="PerfBarHit"/>; 2026-09-29, the user's ask), with the toolbar or
    /// without it, and the home bar on its blanks (<see cref="HomeBarHit"/>; 2026-10-12, the user's ask: a double-click on any free
    /// space of a bar opens the settings, that bar's own since 2026-12-18); its chips, page arrows and status glyph are its own (<see cref="TryHitHomeBar"/>).
    /// </summary>
    public bool TryHitToolbar(int x, int y, out ToolbarHit hit)
    {
        hit = default;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _drawnOverlay || _toolbarRows + _perfRows + _homeRows == 0 || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top)
            {
                return false;
            }

            if (BarBlankAt(x, y, top) is { } blank)
            {
                hit = blank;
                return true;
            }

            if (_toolbarRows == 0 || y != top + ToolbarRowBelowCursor)
            {
                return false;
            }

            hit = ToolbarHitNow(x);
            return true;
        }
    }

    /// <summary>
    /// The drawn toolbar's zone at column <paramref name="x"/> (2026-10-12): the model's name where it stands, a glyph after it among
    /// the strip's (its column the row's), else <see cref="ToolbarHitAt(string, int, int, int)"/> over the glyphs ahead of it and the path. Under the gate.
    /// </summary>
    private ToolbarHit ToolbarHitNow(int x)
    {
        // Each run where it was drawn (2026-10-13: on either side): the name's mark, the name, the path, a glyph.
        foreach (var run in _toolbarRuns)
        {
            if (x < run.Column || x >= run.Column + run.Cells)
            {
                continue;
            }

            switch (run.Kind)
            {
                case ToolbarItemKind.Model:
                    int unloaded = run.Text.EndsWith(run.Mark, StringComparison.Ordinal) ? UnloadedColumnOf(run.Mark, run.Column + run.Cells) : -1;
                    if (unloaded >= 0 && x >= unloaded)
                    {
                        return new ToolbarHit(ToolbarZone.Unloaded, "", unloaded);   // 💤 apart from the icon (2026-12-31)
                    }

                    int mark = run.Mark.Length > 0 && run.Text.EndsWith(run.Mark, StringComparison.Ordinal) ? run.Column + run.Cells - TextCells.Width(run.Mark) : -1;
                    return mark >= 0 && x >= mark ? new ToolbarHit(ToolbarZone.Mark, "", mark) : new ToolbarHit(ToolbarZone.Model, "", run.Column);
                case ToolbarItemKind.Path:
                    return new ToolbarHit(ToolbarZone.Path, "", run.Column);
                case ToolbarItemKind.Kv:
                    return new ToolbarHit(ToolbarZone.Kv, "", run.Column);   // the KV cache item (2026-12-05; its lead in the name's run until then)
                case ToolbarItemKind.Divider:
                    return new ToolbarHit(ToolbarZone.Row, "", -1);   // a divider is a blank's (later on 2026-10-13)
                default:
                    if (TryStripGlyphAt(run.Text, x - run.Column, TextCells.NarrowSelectorSequences, out string glyph, out int column))
                    {
                        return new ToolbarHit(ToolbarZone.Glyph, glyph, column + run.Column);
                    }

                    break;
            }
        }

        return new ToolbarHit(ToolbarZone.Row, "", -1);
    }

    /// <summary>
    /// The home bar's span under buffer cell (<paramref name="x"/>, <paramref name="y"/>) (2026-10-12): a chip, a page arrow or
    /// the status glyph. It answers under an overlay too (the bar stays drawn under every pane, and a chip acts without
    /// closing it), under the busy row and while scrolled; false on a blank of the bar, off it, when it is not drawn, when the
    /// pane is lifted, batched or modal, or when the console cannot say where the cursor is.
    /// </summary>
    public bool TryHitHomeBar(int x, int y, out UI.HomeSpan hit)
    {
        hit = default;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_drawn || _homeRows == 0 || _batch > 0 || _modal > 0 || _geometry?.CursorTop() is not int top || y != top + HomeRowBelowCursor)
            {
                return false;
            }

            if (UI.HomeBar.HitAt(_homeSpans, x) is not { } span)
            {
                return false;
            }

            hit = span;
            return true;
        }
    }

    /// <summary>
    /// Whether buffer cell (<paramref name="x"/>, <paramref name="y"/>) is a blank of the home bar as drawn, under a cursor at
    /// buffer row <paramref name="top"/> (2026-10-12, the user's ask: a double-click on any free space of a bar opens the settings,
    /// as the hint row's, the toolbar's and the performance bar's do): no chip, page arrow or status glyph there. Under the gate.
    /// </summary>
    private bool HomeBlankAt(int x, int y, int top) =>
        _homeRows > 0 && y == top + HomeRowBelowCursor && UI.HomeBar.HitAt(_homeSpans, x) is null;

    /// <summary>The performance bar's hit, the home bar's on its blanks, or null off both. Under the gate.</summary>
    private ToolbarHit? BarBlankAt(int x, int y, int top) =>
        _perfRows > 0 && y == top + PerfRowBelowCursor ? PerfBarHit : HomeBlankAt(x, y, top) ? HomeBarHit : null;

    /// <summary>
    /// The zone of column <paramref name="x"/> on a toolbar whose strip is <paramref name="strip"/>
    /// (from column 0) and whose path takes <paramref name="pathCells"/> from
    /// <paramref name="pathColumn"/> (−1 for none): a strip glyph with its first column, else the
    /// path with its first, else the row. Pinned.
    /// </summary>
    public static ToolbarHit ToolbarHitAt(string strip, int pathColumn, int pathCells, int x) =>
        ToolbarHitAt(strip, pathColumn, pathCells, x, TextCells.NarrowSelectorSequences);

    /// <summary><see cref="ToolbarHitAt(string, int, int, int)"/> with the terminal's selector widths given (<paramref name="narrow"/>: Terminal.app). Pinned.</summary>
    public static ToolbarHit ToolbarHitAt(string strip, int pathColumn, int pathCells, int x, bool narrow)
    {
        ArgumentNullException.ThrowIfNull(strip);
        if (TryStripGlyphAt(strip, x, narrow, out string glyph, out int column))
        {
            return new ToolbarHit(ToolbarZone.Glyph, glyph, column);
        }

        if (pathColumn >= 0 && x >= pathColumn && x < pathColumn + pathCells)
        {
            return new ToolbarHit(ToolbarZone.Path, "", pathColumn);
        }

        return new ToolbarHit(ToolbarZone.Row, "", -1);
    }

    /// <summary>
    /// A console write that changes nothing on the screen, for the moment the console's input
    /// mode was changed: ConPTY applies a mode change with the next write, so without one the
    /// mouse would not be taken or handed back until the next keystroke drew something. The hint
    /// row rewritten in place when the pane is drawn, else the two synchronized-output codes.
    /// </summary>
    public void Touch()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_drawn && _batch == 0 && _modal == 0)
            {
                if (!RefreshHintsLocked())   // the Hints bar too (2026-10-14)
                {
                    RedrawHint();
                }
            }
            else
            {
                BeginSync();
                EndSync();
            }
        }
    }

    /// <summary>What a drawn row starts with: the glyph on the draft's first row, the indent on every other.</summary>
    private static string Prefix(int textRow) => textRow == 0 ? InputLine.PromptGlyph : InputLine.ContinuationIndent;

    /// <summary>
    /// One input row's text after its prefix, <paramref name="pad"/> blanks after it: one write in
    /// <see cref="Theme.User"/> when neither the selection nor a paste label touches the row (byte
    /// for byte what it always was), else the runs <see cref="RowRuns"/> gives, the blanks on the last.
    /// <paramref name="rowStart"/> is the row's first index in the draft.
    /// </summary>
    private void WriteRowText(string row, int rowStart, int pad)
    {
        string blanks = pad > 0 ? new string(' ', pad) : "";
        var runs = RowRuns(row, rowStart, _anchor < 0 ? -1 : Math.Min(_anchor, _cursor), _anchor < 0 ? -1 : Math.Max(_anchor, _cursor), _labels);
        for (int i = 0; i < runs.Count; i++)
        {
            var (text, style) = runs[i];
            if (i == runs.Count - 1)
            {
                text += blanks;
            }

            if (text.Length > 0)
            {
                _inner.Write(new RawText(text, style));
            }
        }
    }

    /// <summary>
    /// A drawn row as styled runs: the stretch of the draft's selection <c>[start, end)</c>
    /// (−1 = none) in <see cref="Theme.SelectedText"/>, the paste <paramref name="labels"/> (draft
    /// ranges) outside it in <see cref="Theme.PasteLabel"/>, everything else in <see cref="Theme.User"/>;
    /// a row nothing touches is one run. <paramref name="rowStart"/> is the row's first index in
    /// the draft. Empty runs are left out except that an empty row is one empty run. Pure, pinned.
    /// </summary>
    public static IReadOnlyList<(string Text, Style Style)> RowRuns(string row, int rowStart, int start, int end, IReadOnlyList<(int Start, int Length)> labels)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(labels);
        var runs = new List<(string, Style)>();
        if (row.Length == 0)
        {
            runs.Add(("", Theme.User));
            return runs;
        }

        var styles = new Style[row.Length];
        Array.Fill(styles, Theme.User);
        foreach (var (labelStart, length) in labels)
        {
            for (int i = Math.Max(0, labelStart - rowStart); i < Math.Min(row.Length, labelStart + length - rowStart); i++)
            {
                styles[i] = Theme.PasteLabel;
            }
        }

        if (start >= 0 && end > start)
        {
            for (int i = Math.Max(0, start - rowStart); i < Math.Min(row.Length, end - rowStart); i++)
            {
                styles[i] = Theme.SelectedText;
            }
        }

        int from = 0;
        for (int i = 1; i <= row.Length; i++)
        {
            if (i == row.Length || !styles[i].Equals(styles[from]))
            {
                runs.Add((row[from..i], styles[from]));
                from = i;
            }
        }

        return runs;
    }

    /// <summary>The draft forgotten. The drawn fields stay: the next lift steps up from where the cursor is.</summary>
    private void ResetInputRow()
    {
        _text = "";
        _cursor = 0;
        _anchor = -1;
        _labels = Array.Empty<(int, int)>();
        _firstRow = 0;
        _renderedCells = 0;
        if (!Enabled)
        {
            _cursorCell = 0;
        }
    }

    /// <summary>Segments written to the console at the flow cursor: counted, and kept in the store, both at <paramref name="width"/>.</summary>
    private void Track(List<Segment> segments, int width)
    {
        Count(segments, width);
        Store(segments, width);
    }

    /// <summary>Counts the rows and cells the segments took at the window's width (<see cref="Count(List{Segment}, int)"/>).</summary>
    private void Count(List<Segment> segments) => Count(segments, Width);

    /// <summary>Counts the rows and cells the segments took at <paramref name="w"/>, with the terminal's deferred wrap (the store wraps by the same rule).</summary>
    private void Count(List<Segment> segments, int w)
    {
        foreach (var segment in segments)
        {
            if (segment.IsControlCode)
            {
                continue;
            }

            if (segment.IsLineBreak)
            {
                _row++;
                _col = 0;
                _lineFull = false;
                continue;
            }

            string text = segment.Text;
            int i = 0;
            while (i < text.Length)
            {
                if (text[i] is '\r' or '\n')
                {
                    if (text[i] == '\n')
                    {
                        _row++;
                        _col = 0;
                        _lineFull = false;
                    }

                    i++;
                    continue;
                }

                int cells = TextCells.ElementWidth(text, i, out int length);
                if ((_lineFull && cells > 0) || _col + cells > w)   // a zero-width element stays on a full row (2026-11-02, review P7-6), as the store's Exact
                {
                    _row++;
                    _col = cells;
                }
                else
                {
                    _col += cells;
                }

                _lineFull = _col >= w;
                i += Math.Max(1, length);
            }
        }

        if (_row > Height - 1)
        {
            // Written past the last row: the terminal scrolled the flow's top rows away.
            _flowCut = true;
            _row = Height - 1;
        }
    }

    /// <summary>
    /// From the flow cursor: the padding, the rule, the overlay's rows if any, the input rows unless
    /// the overlay has no slot, the lower rule, the hint, then the cursor back into the area — on the
    /// cursor's input row, shown; or the overlay's first row, hidden. Either way it is
    /// <see cref="CursorDepth"/> rows under the upper rule, so <see cref="Lift"/> is one computation
    /// — over the drawn fields this draw sets last, so the next lift steps up from THIS shape even
    /// when a different one has already been requested.
    /// </summary>
    private void Draw()
    {
        int w = Width;
        int h = Height;
        _drawnRuleStops = Theme.RuleStops;

        // The overlay, and the draft, are laid out again on every draw, at the window's width; the
        // draft to MaxInputRows around the cursor, the overlay cut to what the window leaves over
        // one transcript row and the input rows it keeps.
        // The toolbar (2026-09-21) takes the screen's last row when the provider answers and the
        // window keeps a transcript row over the smallest pane; the caps below count over the
        // rows it leaves, and the offsets under the cursor add it (HintRowBelowCursor).
        // The Hints bar (2026-10-14) first of the bars in a short window's chain: its row while it has a hint, is always, or holds
        // the row it was drawn with and no collapse is due — a due one is spent by this draw.
        int hintsRows = HintsRowsFor(h);
        _hintsCollapseDue = false;
        var toolbar = _toolbar();
        int toolbarRows = toolbar is not null && h >= PaneRows + 2 + hintsRows ? 1 : 0;

        // The performance bar (2026-09-29) under the toolbar, the last row, when the window keeps a transcript row over
        // the smallest pane and the toolbar; from here on the bars count as one (barRows) wherever the toolbar did alone.
        var perf = _perf(Math.Max(1, w - 1));
        int perfRows = perf is not null && h >= PaneRows + 2 + hintsRows + toolbarRows ? 1 : 0;
        _perfShown = perfRows > 0 ? perf!.Shown ?? new HashSet<string>() : new HashSet<string>();

        // The home bar (2026-10-12) under the performance bar, the last row, when the window keeps a transcript row over the
        // smallest pane and the other bars: in a short window it goes first.
        var home = _home(Math.Max(1, w - 1));
        int homeRows = home is not null && h >= PaneRows + 2 + hintsRows + toolbarRows + perfRows ? 1 : 0;
        int barRows = hintsRows + toolbarRows + perfRows + homeRows;

        // The picture strip (later still on 2026-09-24) over the upper rule, under a rule of its own (2026-09-25): its rows,
        // the rule's with them, count into the pane's, so the
        // padding, the lift and the region leave room for it; the input rows are capped over what it leaves.
        int stripRows = StripRowsFor(w, h, ReservedBarRowsFor(h));   // the Hints bar counted while it may come (2026-10-14): the strip's own arrows bring it
        var strip = stripRows > 0 ? _pictureStrip() : null;
        List<SegmentLine>? stripLines = null;
        bool stripHighlight = _text.Length == 0;
        if (strip is not null)
        {
            var (lines, spans) = strip.Render(RenderOptions.Create(_inner, _inner.Profile.Capabilities), w - 1, stripHighlight, out var arrows);
            stripLines = lines;
            _stripSpans = spans;
            _stripArrows = arrows;
            _drawnStripVersion = strip.Version;
        }
        else
        {
            stripRows = 0;
            _stripSpans = [];
            _stripArrows = (-1, -1);
            _stripCloseColumn = -1;
        }

        _drawnStripHighlight = stripHighlight;

        // The scroll's row (2026-10-01) over the rest while scrolled, when the window keeps a transcript row over the
        // smallest pane, the bars, the strip and it; the input rows and the overlay are capped over what it leaves.
        int scrollRows = _top >= 0 && h >= PaneRows + barRows + stripRows + 2 ? 1 : 0;

        List<SegmentLine>? overlayLines = null;
        int overlayRows = 0;
        ShownInput? shown = null;
        if (_overlay is null || _overlay.Input)
        {
            shown = LayoutInput(w, h - barRows - stripRows - scrollRows);
        }

        int closeColumn = -1;
        if (_overlay is { } overlay)
        {
            overlayLines = Segment.SplitLines(overlay.Content.GetSegments(_inner), w);
            for (int i = 0; i < overlayLines.Count; i++)
            {
                // A blank after a glyph this terminal paints over the next cell (2026-12-16, the user's screenshots), in every pane's every row.
                var spaced = NarrowGaps.Apply(overlayLines[i], w);
                if (!ReferenceEquals(spaced, overlayLines[i]))
                {
                    overlayLines[i] = new SegmentLine(spaced);
                }
            }

            overlayRows = Math.Clamp(overlayLines.Count, 0, MaxOverlayRows(h - barRows - scrollRows, shown?.Rows.Count ?? 0));
            if (overlay.Close && overlayRows > 0)
            {
                // The close glyph in column w − 2 of the first row, TrailerGap cells clear of the
                // title or the strip; a first row that leaves no room (a strip wider than the
                // window) goes without.
                // TextCells, not Spectre's CellCount (later on 2026-09-21, the title glyphs): Spectre
                // counts a gear or a screen with its selector (⚙️ 🛠️ 🖥️) as one cell, the terminal two.
                int cells = TextCells.Width(string.Concat(overlayLines[0].Select(s => s.Text)));
                int glyph = TextCells.Width(CloseGlyph);
                if (cells + TrailerGap + glyph <= w - 1)
                {
                    closeColumn = w - 1 - glyph;
                    overlayLines[0].Add(new Segment(new string(' ', closeColumn - cells)));
                    overlayLines[0].Add(new Segment(CloseGlyph, Theme.DimText));
                }
            }

            // The rows as drawn, the × with them, before the slab: the hover's repaint takes its rows from here (2026-11-07, the code review).
            _overlayDrawnLines = (overlay, w, [.. overlayLines]);
            if (_hoverTarget is { } hovered && hovered.Row < overlayLines.Count)
            {
                // The row under the pointer (2026-11-07), up to the last column, which the bars leave too.
                overlayLines[hovered.Row] = OverlayAim.Slab(overlayLines[hovered.Row], hovered.First, Math.Min(hovered.Last, w - 2), Theme.MenuHover);
            }
        }
        else
        {
            // No pane: nothing kept of the last one's rows or its aim.
            _overlayDrawnLines = null;
            _hoverLookedUp = null;
        }

        _paneRows = 3 + overlayRows + (shown?.Rows.Count ?? 0) + barRows + stripRows + scrollRows;
        _hintsRows = hintsRows;
        _toolbarRows = toolbarRows;
        _perfRows = perfRows;
        _homeRows = homeRows;
        _stripRows = stripRows;

        // The held height (2026-10-14, the user's ask): a titled overlay shorter than the tallest pane drawn since it opened gets
        // blank rows under its content (over the input slot of a typed edit) up to it, within the overlay's cap, so the top rule
        // stays where it was. The whole pane is counted, not the overlay alone: a bar switched off meanwhile, or the scroll's row
        // going below, is taken up by one more blank row. A new Menus max height starts the hold afresh.
        int heldRows = 0;
        bool held = _overlay is { Close: true } && overlayLines is not null;
        if (held)
        {
            string word = _menuHeight();
            if (_floorMenuHeight is not null && !string.Equals(word, _floorMenuHeight, StringComparison.Ordinal))
            {
                _paneFloor = 0;
            }

            _floorMenuHeight = word;
        }

        HoldHeight();

        // Scrolled: the anchor against the region this pane leaves; at or past the last window it
        // is the bottom after all (a taller pane, a store that shrank) — and the scroll's row goes.
        IReadOnlyList<SegmentLine>? window = null;
        int region = RegionRows(_paneRows);
        if (_top >= 0)
        {
            window = _store.Rows(w);
            int max = Math.Max(0, window.Count - region);
            if (_find is not null || (_live is not null && _liveCount > 0))
            {
                // A find (2026-10-07) paints the store at its last window too, so its marks show there; a short store from its top. So
                // does a live block's (2026-11-02, the review): the bottom would show the block, not the rows a jump or PgUp went to.
                _top = Math.Min(_top, max);
            }
            else if (_top >= max)
            {
                _top = -1;
                window = null;
                _paneRows -= scrollRows;
                scrollRows = 0;
                HoldHeight();
                region = RegionRows(_paneRows);
            }
        }

        _scrollRows = scrollRows;
        if (held)
        {
            for (int i = 0; i < heldRows; i++)
            {
                overlayLines!.Insert(overlayRows - heldRows + i, new SegmentLine());
            }

            _paneFloor = Math.Max(_paneFloor, _paneRows);
        }

        // The blank rows the hold adds: as many as reach the floor, within what the overlay may take over the input rows.
        void HoldHeight()
        {
            if (!held)
            {
                return;
            }

            int room = MaxOverlayRows(h - barRows - scrollRows, shown?.Rows.Count ?? 0) - overlayRows;
            int more = Math.Min(_paneFloor - _paneRows, room);
            if (more > 0)
            {
                overlayRows += more;
                heldRows += more;
                _paneRows += more;
            }
        }

        _inner.Cursor.Show(false);

        // A tool run folded or unfolded above the flow's end (2026-09-22): scrolled, the window is
        // painted from the store anyway; at the bottom the flow on the screen is stale and is
        // written again from the store, as a resize does.
        bool reshaped = _store.TakeReshaped();
        int liveRows = 0;
        if (window is not null)
        {
            _companionAt = null;   // scrolled back: the robot stands nowhere (2026-10-20)

            // The region from the top row: the flow the screen held is erased (a lift from the
            // bottom shape left the cursor on it), the window's rows written in its place, the
            // live block left in its slot — its rows only counted, for the hint.
            if (!_blank)
            {
                _inner.Cursor.Move(CursorDirection.Up, _row);
                ColumnZero();
                _inner.Write(EraseDown);
                _blank = true;
            }

            for (int i = 0; i < region; i++)
            {
                if (_top + i < window.Count)
                {
                    _inner.Write(new SegmentList(FindMarked(window, _top + i)));
                }

                _inner.WriteLine();
            }

            RemeasureLiveLocked();
            _pad = 0;
        }
        else
        {
            // A pane that shrank after flow rows went off the top (2026-10-09, FlowCutWithRoom) writes them back the same way.
            if ((reshaped || FlowCutWithRoom()) && !_blank)
            {
                _inner.Cursor.Move(CursorDirection.Up, _row);
                ColumnZero();
                _inner.Write(EraseDown);
                _blank = true;
            }

            RestoreFlow();
            if (_geometry is not null && _syncDepth > 0)
            {
                // The console answers for what it has received: a held frame's lift, clear and flow go out first
                // (2026-09-29, the user's report — /clear left the pane under the banner, the stale bottom row taken as
                // the flow's). The frame's synchronized-output codes keep it off the screen until its end.
                Frames?.Settle();
            }

            if (_geometry?.CursorRow() is int actual && actual >= 0 && actual < h && actual != _row)
            {
                DiagnosticLog.Debug(Category, $"Flow row corrected: counted {_row}, the console says {actual}.");
                _row = actual;
            }

            // The live block, laid out at the window's width: what does not fit above the pane is
            // committed into the flow first (the terminal scrolls it away like any transcript), the tail
            // is drawn under the flow and lifted with the pane next time.
            List<SegmentLine>? live = null;
            if (_live is IFoldingLiveBlock { Streaming: true })
            {
                // Streaming thinking shows its tail (2026-09-26), a command's output too (2026-12-06, Item #9), and nothing of it is
                // committed: the whole block goes into the flow as one group when it folds (FlushLive).
                live = LiveLayout(w, region);
            }
            else if (_live is not null)
            {
                // Laid out at the width its first commit was (2026-10-29, the user's pick in the resize review): the committed count is
                // always read against the layout it was taken on, and each row is drawn fitted to the window (Fitted).
                int lw = LayoutWidth;
                var lines = ReplyLayout(lw, out var open, out int through, out int folding, out int tableRow);
                _liveFolded = folding;
                int skip = Math.Min(_liveCommitted, lines.Count);
                var fitted = new List<SegmentLine>?[lines.Count];
                int left = 0;
                for (int i = skip; i < lines.Count; i++)
                {
                    fitted[i] = Fitted(lines[i]);
                    left += fitted[i]!.Count;
                }

                // A code block still streaming keeps its label in the slot with its window (2026-09-27):
                // the excess commit stops at it, as a thinking block keeps its header. A closed one past
                // its keep goes in whole at once (through), and folds. Whole layout rows go until what is left fits. A table still
                // streaming is held the same way (2026-11-02, the review): a grid that turns into cards as it grows never commits grid rows.
                int hold = Math.Min(open?.LabelRow ?? lines.Count, tableRow);
                int upTo = skip;
                while (upTo < hold && left > region)
                {
                    left -= fitted[upTo]!.Count;
                    upTo++;
                }

                int excess = Math.Max(upTo, Math.Min(through, lines.Count)) - skip;
                if (excess > 0)
                {
                    if (_overpaint)
                    {
                        // The flow's writes go over the old frame's rows: they are cleared first, as a lift would.
                        _inner.Write(EraseDown);
                    }

                    EndFlowRow();
                    CommitLiveRows(lines, skip, skip + excess, lw, final: false);
                    if (skip + excess == through && _liveCodeSpan >= 0)
                    {
                        // The closed block is over: it folds now, not when the reply speaks again.
                        _store.EndGroup();
                        _liveCodeSpan = -1;
                    }

                    _liveCommitted += excess;
                    skip += excess;
                    if (_store.TakeReshaped())
                    {
                        // A code block the commit ended folded above the flow's end (2026-09-22):
                        // the flow is written again from the store, as a fold above does.
                        _inner.Cursor.Move(CursorDirection.Up, _row);
                        ColumnZero();
                        _inner.Write(EraseDown);
                        _blank = true;
                        RestoreFlow();
                    }
                }

                live = new List<SegmentLine>();
                int body = 0;
                for (int i = skip; i < lines.Count; i++)
                {
                    if (open is not null && i == open.BodyRow)
                    {
                        body = live.Count;
                    }

                    live.AddRange(fitted[i]!);
                }

                if (open is not null && open.BodyRow >= lines.Count)
                {
                    body = live.Count;
                }

                if (open is null && tableRow < lines.Count && live.Count > region)
                {
                    // A held table taller than the region: its last rows, as an open code block's window shows.
                    live = live.GetRange(live.Count - region, region);
                }

                if (open is not null && live.Count > region)
                {
                    // A region under the label and the window: the window's top rows go, the label stays
                    // while there is room for it and one row more (counted in the rows drawn, the layout's row map above).
                    int label = open.BodyRow < skip ? 0 : body;
                    if (region >= label + 1)
                    {
                        live.RemoveRange(label, live.Count - region);
                    }
                    else
                    {
                        live = live.GetRange(live.Count - region, region);
                    }
                }
            }

            liveRows = live?.Count ?? 0;
            _liveCount = liveRows;
            int start = _col > 0 ? _row + 1 : _row;
            _pad = Math.Max(0, h - _paneRows - start - liveRows);

            if (_col > 0)
            {
                EndRow();
            }

            if (live is not null)
            {
                foreach (var line in live)
                {
                    _inner.Write(new SegmentList(line));
                    EndRow(line, w);
                }
            }

            // The welcome splash's robot (2026-10-20, round 2) stands on the padding's last rows, part of this frame.
            int companionFrom = PlaceCompanion(start + liveRows, _pad, w);
            for (int i = 0; i < _pad; i++)
            {
                if (i >= companionFrom)
                {
                    WriteCompanionRow(i - companionFrom);
                }

                EndRow();
            }

            // Drawing past the last row scrolls the screen: the flow moves up with it.
            int overflow = start + liveRows + _paneRows - h;
            if (overflow > 0)
            {
                _row = Math.Max(0, _row - overflow);
                _flowCut = true;
            }
        }

        if (scrollRows > 0)
        {
            WriteScrollRow(w);
            EndRow();
        }
        else
        {
            _shownScroll = null;
        }

        if (stripLines is not null)
        {
            // Its rule first (2026-09-25), the input rows' own, with the close × at its edge (2026-09-28).
            WriteStripRule(w);
            foreach (var line in stripLines)
            {
                _inner.Write(new SegmentList(line));
                EndRow(line, w);
            }
        }

        WriteUpperRule(w);
        if (overlayLines is not null)
        {
            for (int i = 0; i < overlayRows; i++)
            {
                _inner.Write(new SegmentList(overlayLines[i]));
                EndRow(overlayLines[i], w);
            }
        }

        int ghostCells = 0;
        if (shown is null)
        {
            _ghostShowing = false;   // no input rows drawn: the next ghost is a new showing (2026-12-12)
        }
        else
        {
            for (int i = 0; i < shown.Rows.Count; i++)
            {
                _inner.Write(new RawText(Prefix(_firstRow + i), Theme.User));
                int rowCells;
                if (i == 0 && shown.Rows[i].Length == 0 && GhostApplies())
                {
                    // The empty idle row: the placeholder after the glyph, in place of the draft.
                    string ghost = GhostRow(w);
                    _inner.Write(new RawText(ghost, Theme.Placeholder));
                    ghostCells = TextCells.Width(ghost);
                    rowCells = ghostCells;
                }
                else
                {
                    if (i == 0)
                    {
                        _ghostShowing = false;   // a draft, the spinner or an overlay: the next ghost is a new showing (2026-12-12)
                    }

                    WriteRowText(shown.Rows[i], shown.Starts[i], 0);
                    rowCells = TextCells.Width(shown.Rows[i]);
                }

                if (i == 0 && (_emojiShown || _clearShown))
                {
                    // The buttons (the ☺ 2026-10-11, the ✕ before it 2026-12-05) past the wrap's cells and one blank each, dim, the last column left empty.
                    _inner.Write(new RawText(new string(' ', Math.Max(0, InputCells(w) - rowCells) + 1)));
                    if (_clearShown)
                    {
                        _inner.Write(new RawText(ClearGlyph, Theme.Hint));
                        if (_emojiShown)
                        {
                            _inner.Write(new RawText(" "));
                        }
                    }

                    if (_emojiShown)
                    {
                        _inner.Write(new RawText(EmojiGlyph, Theme.Hint));
                    }
                }

                EndRow();
            }
        }

        WriteLowerRule(w);

        // The rows under the lower rule in the user's order (2026-10-12, Toolbar order): the hint row always, each bar while it
        // has its row; a row break before every one but the first. A bar with no row is forgotten wherever it would sit.
        var bars = Bars(_barOrder());
        _drawnBars = bars;
        bool first = true;
        foreach (var bar in bars)
        {
            int rows = bar switch
            {
                PaneBar.Hints => hintsRows,
                PaneBar.Toolbar => toolbarRows,
                PaneBar.Perf => perfRows,
                PaneBar.Home => homeRows,
                _ => 1,
            };
            if (rows == 0)
            {
                continue;
            }

            if (!first)
            {
                EndRow();
            }

            first = false;
            switch (bar)
            {
                case PaneBar.Hints:
                    WriteHintsRow();
                    break;
                case PaneBar.Toolbar:
                    WriteToolbarRow(toolbar!.Value, w);
                    break;
                case PaneBar.Perf:
                    WritePerfRow(perf!);
                    break;
                case PaneBar.Home:
                    WriteHomeRow(home!);
                    break;
                default:
                    WriteHintRow();
                    break;
            }
        }

        if (hintsRows == 0)
        {
            _shownHints = null;
        }

        if (toolbarRows == 0)
        {
            ForgetToolbar();
        }

        if (perfRows == 0)
        {
            _shownPerf = null;
        }

        if (homeRows == 0)
        {
            _shownHome = null;
            _homeSpans = [];
        }

        if (_overpaint)
        {
            // Whatever a taller old frame left under the pane's last row.
            _inner.Write(EraseDown);
        }

        _liveRows = liveRows;
        _liveDirty = false;

        // From the pane's last row (the toolbar's, when drawn) back up over the hint row and the
        // lower rule into the area: the overlay's first row when it has no slot, else the cursor's input row.
        _overlayRows = overlayRows;
        if (shown is null)
        {
            _cursorRow = 0;
            _inner.Cursor.Move(CursorDirection.Up, overlayRows + 1 + barRows);
            ColumnZero();
        }
        else
        {
            SetShown(shown, ghostCells);
            _inner.Cursor.Move(CursorDirection.Up, _inputRows - _cursorRow + 1 + barRows);
            ColumnZero();
            _inner.Cursor.Move(CursorDirection.Right, TextCells.Width(InputLine.PromptGlyph) + _cursorCell);
            _inner.Cursor.Show(true);
        }

        _lastWidth = w;
        _lastHeight = h;
        _drawnOverlay = _overlay is not null;
        _drawnInput = _overlay?.Input ?? false;
        _drawnClose = _overlay?.Close ?? false;
        _drawnScrolled = window is not null;
        _drawnTop = window is not null ? _top : -1;
        _windowStale = false;   // the window drawn as the store holds it (2026-11-02, review P7-4)
        _closeColumn = closeColumn;
        _drawn = true;
        NoteAimDrawnLocked();
    }

    /// <summary>
    /// From the cursor's input row: back to the flow cursor, and everything from there to the end
    /// of the screen erased — or, drawn scrolled, back to the top row and the whole screen erased
    /// (the flow is not on it; the next draw at the bottom writes it back). Without
    /// <paramref name="erase"/> the cursor goes back all the same and the old frame stays for an
    /// over-painting draw to cover (<see cref="Overpaint"/>).
    /// </summary>
    private void Lift(bool erase = true)
    {
        if (!_drawn)
        {
            return;
        }

        if (_drawnScrolled)
        {
            LiftToTop(erase);
            return;
        }

        // The area's first row is at start + pad + 1 and the cursor _cursorRow rows under it. A
        // full flow row (wrap pending) continues on the next row, at its first cell: the terminal
        // would have wrapped the next character there.
        int up;
        if (_lineFull)
        {
            up = _pad + 1;
            _row++;
            _col = 0;
            _lineFull = false;
        }
        else
        {
            up = _pad + 1 + (_col > 0 ? 1 : 0);
        }

        // The live rows sit between the flow and the padding: over them too, and they are gone
        // with the erase — the next draw lays the block out again.
        up += _liveRows;
        _liveRows = 0;

        // The strip's rows sit between the padding and the upper rule.
        up += _stripRows;

        _inner.Cursor.Show(false);
        _inner.Cursor.Move(CursorDirection.Up, up + CursorDepth);
        ColumnZero();
        if (_col > 0)
        {
            _inner.Cursor.Move(CursorDirection.Right, _col);
        }

        if (erase)
        {
            _inner.Write(EraseDown);
        }

        _drawn = false;
    }

    // An over-painting draw is under way (Overpaint): every row it writes clears what is left of the
    // old frame's row after it.
    private bool _overpaint;

    /// <summary>
    /// The pane drawn again over the frame on the screen, not after erasing it (2026-09-26, the user's
    /// report: the pane flickered under a streaming thinking block — each tick erased everything from
    /// the flow's end down and the rows were blank until the draw wrote them, which a terminal not
    /// holding synchronized output shows). Each row ends in an erase to its end, the screen below the
    /// last row is erased once, and no row is ever blank on the screen. Only where the new frame
    /// stands where the old one did: at the bottom, drawn, the flow not to be written again — else
    /// the erasing lift and draw.
    /// </summary>
    private void Overpaint()
    {
        // A Hints bar row coming or going under a reply (2026-10-14: the kill switch's alert, a held row's collapse) is a shape
        // change: lifted and drawn, never painted over.
        if (_drawnScrolled || _top >= 0 || _blank || _store.Reshaped || HintsRowsFor(Height) != _hintsRows)
        {
            Lift();
            Draw();
            return;
        }

        Lift(erase: false);
        _overpaint = true;
        try
        {
            Draw();
        }
        finally
        {
            _overpaint = false;
        }
    }

    /// <summary>The end of a drawn row: the rest of the old frame's row cleared first when over-painting.</summary>
    private void EndRow()
    {
        if (_overpaint)
        {
            _inner.Write(EraseLineEnd);
        }

        _inner.WriteLine();
    }

    /// <summary>
    /// <see cref="EndRow()"/> for a row of <paramref name="line"/> in a window <paramref name="width"/> cells wide (2026-11-07): a full row has no rest to
    /// clear, and an erase with the cursor waiting at the edge wipes its last cell (Windows Terminal: a reply's or a pane's full rows lost theirs on
    /// every over-paint).
    /// </summary>
    private void EndRow(List<Segment> line, int width)
    {
        if (_overpaint)
        {
            EraseRowRest(line, width);
        }

        _inner.WriteLine();
    }

    /// <summary>
    /// The rest of a just-drawn row of <paramref name="line"/> erased, unless the row reached the edge of a window <paramref name="width"/> cells wide:
    /// there the cursor waits and an erase wipes the last cell. Counted as the terminal draws (<see cref="FittedMarkup.DrawnCells"/>, 2026-11-07, the
    /// code review), since that's where the cursor stops. One rule for a drawn row and a hover repaint.
    /// </summary>
    private void EraseRowRest(List<Segment> line, int width)
    {
        if (FittedMarkup.DrawnCells(line) < width)
        {
            _inner.Write(EraseLineEnd);
        }
    }

    /// <summary>
    /// Drawn scrolled (the pane's last row on the screen's, the cursor <see cref="LastRowBelowCursor"/>
    /// rows above it): the cursor to the top row and the whole screen erased. Also the resize: the
    /// buffer is not reflowed, so the screen is rebuilt from the store.
    /// </summary>
    private void LiftToTop(bool erase = true)
    {
        // A pending resize climbs the taller height's whole, as the tick does (2026-11-02, review P8-1: the old height's climb, then the
        // resize marked built, left a grown window's rows above the old frame on a bottom-anchored terminal, and the tick never rebuilt):
        // the terminal stops the cursor at the top row.
        bool pending = ResizePending;
        int up = pending ? Math.Max(Height, _lastHeight) : Math.Max(0, _lastHeight - 1 - LastRowBelowCursor);
        _inner.Cursor.Show(false);
        _inner.Cursor.Move(CursorDirection.Up, up);
        ColumnZero();
        if (erase)
        {
            // Not for the tick's resize (2026-11-02, review P8-7): it erases from the top row itself.
            _inner.Write(EraseDown);
            _blank = true;
        }

        _liveRows = 0;
        _drawn = false;
        if (pending)
        {
            // The draw after this rebuilds the screen at the window's size (2026-10-29, the resize review): the tick's resize is done.
            MarkBuilt(Width, Height);
        }
    }

    /// <summary>
    /// The screen is (about to be) rebuilt at <paramref name="w"/> by <paramref name="h"/> (2026-10-29, the resize review: the tick's resize
    /// and a scrolled draw's full rebuild share it): a Hints bar row held blank goes with it (2026-10-14), and a held height counted over
    /// another height is set afresh by the page on show.
    /// </summary>
    private void MarkBuilt(int w, int h)
    {
        _hintsCollapseDue = true;
        if (h != _builtHeight || h != _lastHeight)
        {
            // Against the last draw's height too (2026-10-30, review F29): built at A, drawn at B, back at A — the floor was held at B.
            _paneFloor = 0;
        }

        _builtWidth = w;
        _builtHeight = h;
    }

    /// <summary>The height a titled overlay is held at (tests, 2026-10-30, review F29).</summary>
    internal int HeldFloor
    {
        get
        {
            lock (_gate)
            {
                return _paneFloor;
            }
        }
    }

    /// <summary>The window is not the size the screen was built at: a resize the tick has not rebuilt for yet (2026-10-29, the resize review).</summary>
    private bool ResizePending => Width != _builtWidth || Height != _builtHeight;

    // The palette the tick last saw (2026-10-29, the resize review): a change marks the store's held-back containers worth a render.
    private ThemePalette? _seenPalette;

    /// <summary>The store's <see cref="Scrollback.RenderBudget"/> (tests: a spent budget, then <see cref="Scrollback.RenderPending"/> on a tick).</summary>
    internal TimeSpan RenderBudget
    {
        get => _store.RenderBudget;
        set
        {
            lock (_gate)
            {
                _store.RenderBudget = value;
            }
        }
    }

    /// <summary>
    /// Lifted (or scrolled): the slot's lines not yet in the flow are written there (counted, or
    /// stored alone while scrolled), and the slot is empty. Nothing to write for an empty document.
    /// </summary>
    private void FlushLive()
    {
        if (_live is null)
        {
            return;
        }

        var lines = RenderLines(_live, _inner, LayoutWidth);
        int committed = _liveCommitted;
        if (lines.Count > committed)
        {
            EndFlowRow();
            CommitLiveRows(lines, committed, lines.Count, LayoutWidth, final: true);
        }
        else if (_liveCodeSpan >= 0)
        {
            _store.EndGroup();
        }
        else if (_live is IFoldingLiveBlock folding)
        {
            EndFoldedGroup(folding);
        }

        ForgetLive();
    }

    /// <summary>
    /// The live block laid out at <paramref name="width"/> as the slot draws it: a streaming thinking
    /// block's <see cref="ThinkingBlock.Tail"/> for <paramref name="region"/> rows, anything else whole.
    /// </summary>
    private List<SegmentLine> LiveLayout(int width, int region)
    {
        return _live is IFoldingLiveBlock { Streaming: true } folding
            ? ThinkingBlock.Tail(RenderLines(folding.LiveView(), _inner, width), region)
            : ReplyLayout(width, out _, out _, out _, out _);
    }

    /// <summary>
    /// The live block's rows not yet committed, not cut to the region (2026-11-02, the review: one measure for the scrolled draw, the
    /// scrolled tick and the new-rows mark, so the mark and the reads agree); 0 with none.
    /// </summary>
    private int LiveRowsUnclipped() => LiveRowsLeft(RegionRows(_paneRows));

    /// <summary>The live block's rows not yet committed as the window draws them, for the rows-below count while scrolled; 0 with none.</summary>
    private int LiveRowsLeft(int region)
    {
        if (_live is null)
        {
            return 0;
        }

        var lines = LiveLayout(LayoutWidth, region);
        int left = 0;
        for (int i = _liveCommitted; i < lines.Count; i++)
        {
            left += Fitted(lines[i]).Count;
        }

        return left;
    }

    /// <summary>
    /// The width the live block is laid out at (2026-10-29, the user's pick in the resize review): the width of its first commit once a
    /// row of it is in the flow — so the committed count stays exact through a resize — the window's before.
    /// </summary>
    private int LayoutWidth => _liveWidth > 0 ? _liveWidth : Width;

    // The width the live block's first commit laid it out at, 0 before (2026-10-29, LayoutWidth); cleared by ForgetLive.
    private int _liveWidth;

    /// <summary>
    /// One row of the live layout as the window draws it (2026-10-29): fitted by the store's narrower rule (<see cref="Scrollback.Fit"/>)
    /// while the window is narrower than <see cref="LayoutWidth"/>, so the slot shows what the store will hold once committed; as is otherwise.
    /// </summary>
    private List<SegmentLine> Fitted(SegmentLine row) => FitRow(row, Width, LayoutWidth);

    /// <summary>
    /// <paramref name="row"/>, written at <paramref name="born"/>, as a window <paramref name="width"/> wide shows it: the store's narrower
    /// rule (<see cref="Scrollback.Fit"/>) when narrower, as is otherwise. The one spelling (2026-11-02, review P8-8: the live slot, a summary
    /// row and a modal's commit each spelled it).
    /// </summary>
    private static List<SegmentLine> FitRow(IReadOnlyList<Segment> row, int width, int born) =>
        born > width ? Scrollback.Fit(row, width, born) : [row as SegmentLine ?? new SegmentLine(row)];

    /// <summary>
    /// The live block laid out at <paramref name="width"/> for the slot (the thinking aside). A reply
    /// streaming a code block past its keep (2026-09-27, the user's ask: a long block scrolled the screen
    /// and flickered as it came) is laid out over its <see cref="ReplyBlock.LiveView"/> and cut to its
    /// <see cref="ReplyBlock.Tail"/>, <paramref name="open"/> that block's span; the rows above it are
    /// the whole reply's rows. <paramref name="through"/>: the end of the last closed code block past
    /// its keep not yet counted — to be committed whole this draw so it folds — or 0; <paramref name="folding"/>
    /// how many such blocks the reply has, the count the draw that commits them keeps. <paramref name="tableRow"/> (2026-11-02, the review):
    /// the row a table that is the reply's last block starts at (<see cref="ReplyBlock.OpenTableRow"/>), held back from the flow until a later
    /// block ends it or the reply does; the layout's row count with none.
    /// </summary>
    private List<SegmentLine> ReplyLayout(int width, out CodeSpan? open, out int through, out int folding, out int tableRow)
    {
        open = null;
        through = 0;
        folding = _liveFolded;
        if (_live is not ReplyBlock reply)
        {
            var all = RenderLines(_live!, _inner, width);
            tableRow = all.Count;
            return all;
        }

        if (reply.CodeKeep == 0)
        {
            var whole = RenderLines(reply, _inner, width);
            var wholeOptions = RenderOptions.Create(_inner, _inner.Profile.Capabilities);
            tableRow = reply.OpenTableRow(wholeOptions, width, whole.Count) ?? whole.Count;
            // The open block's span too (2026-11-02, review P1-2), so its label is held in the slot until the block closes and is committed
            // with its ⧉; nothing is cut, as there is no fold to keep.
            open = reply.OpenCodeSpan(wholeOptions, width, whole.Count);
            return whole;
        }

        var view = reply.LiveView();
        var lines = RenderLines(view, _inner, width);
        var options = RenderOptions.Create(_inner, _inner.Profile.Capabilities);
        tableRow = view.OpenTableRow(options, width, lines.Count) ?? lines.Count;
        folding = reply.FoldingCode;
        if (folding > _liveFolded)
        {
            // Only the draw a block closes lays the blocks out again for their spans.
            var closed = view.CodeSpans(options, width).Where(s => !s.Open && s.SourceLines > reply.CodeKeep).ToList();
            if (closed.Count > 0)
            {
                through = Math.Min(closed[^1].End, lines.Count);
            }

        }

        open = view.OpenCodeSpan(options, width, lines.Count);
        return open is null ? lines : ReplyBlock.Tail(lines, open, reply.CodeKeep);
    }

    private void ForgetLive()
    {
        _live = null;
        _liveCommitted = 0;
        _liveWidth = 0;
        _liveDirty = false;
        _liveCount = 0;
        _liveMark = 0;   // a slot dropped uncommitted takes its rows out of the new-rows mark too (2026-11-02)
        _liveCodeSpan = -1;
        _liveCodeCopyRow = -1;
        _liveFolded = 0;
    }

    // The live reply's closed code blocks past their keep already committed whole (ReplyLayout).
    private int _liveFolded;

    // The live block's code block whose group is open in the store (its label row), −1 for none: a
    // block the excess commit cut in two carries on in its group at the next commit.
    private int _liveCodeSpan = -1;

    // Code collapse count 0 (2026-12-01, a right-click anywhere on a block copies it): the label row of the live reply's code block whose
    // label went to the store with its text, −1 for none; the block's body rows committed after it are linked to that label.
    private int _liveCodeCopyRow = -1;

    /// <summary>
    /// Rows <paramref name="from"/> to <paramref name="to"/> of the live block laid out at
    /// <paramref name="width"/> (<paramref name="lines"/>) into the flow. A reply with a
    /// <c>Code collapse count</c> (<see cref="ReplyBlock.CodeKeep"/>, 2026-09-22) stores each top-level
    /// code block as a group (<see cref="Scrollback.BeginCodeGroup"/>): the label row its summary, the
    /// body rows its members, so the block folds past the count once something else follows it —
    /// or here, when <paramref name="final"/> (the slot is emptied) ends it. A label row that does
    /// not read as the span's label (a reply the parse laid out differently) is a plain row.
    /// </summary>
    private void CommitLiveRows(List<SegmentLine> lines, int from, int to, int width, bool final)
    {
        // The block keeps this width from its first commit on (2026-10-29, LayoutWidth), and its rows go to the store as written at it.
        if (_liveWidth == 0)
        {
            _liveWidth = width;
        }

        int was = _bornWidth;
        _bornWidth = width;
        // The reply's owed start goes to its first committed row with text, its code label or its thinking header (2026-11-02).
        bool owed = _startOwed;
        _startsHere = owed;
        long written = _store.RowsWritten;
        int pin = _widthPin;
        _widthPin = Width;   // one window width for the whole commit (2026-11-02, review P6-6)
        try
        {
            CommitLiveRowsAt(lines, from, to, width, final);
        }
        finally
        {
            _widthPin = pin;
            _bornWidth = was;
            if (owed)
            {
                _startOwed = _startsHere;
            }

            _startsHere = false;

            // The rows committed were live rows: what the new-rows mark held of them moves to the written side (2026-11-02, the review).
            int absorbed = (int)Math.Min(_store.RowsWritten - written, _liveMark);
            _writtenMark += absorbed;
            _liveMark -= absorbed;
        }
    }

    private void CommitLiveRowsAt(List<SegmentLine> lines, int from, int to, int width, bool final)
    {
        if (_live is IFoldingLiveBlock folding)
        {
            CommitFoldedRows(folding, lines, from, to, final);
            return;
        }

        IReadOnlyList<CodeSpan>? spans = null;
        int keep = 0;
        if (_live is ReplyBlock reply)
        {
            keep = reply.CodeKeep;
            // Short of the end, the rows above a streaming code block: its window's spans are theirs, and cheaper. Every reply's, keep 0
            // too (2026-11-01, copy a code block): a label with no fold still carries its ⧉ and its text.
            spans = (final ? reply : reply.LiveView()).CodeSpans(RenderOptions.Create(_inner, _inner.Profile.Capabilities), width);
        }

        for (int i = from; i < to; i++)
        {
            var span = spans?.FirstOrDefault(c => i >= c.LabelRow && i < c.End);
            if (keep > 0 && span is not null && i == span.LabelRow && ReadsAs(lines[i], MarkdownView.CodeGlyph + span.Label))
            {
                EmitCodeLabel(lines[i], keep, span, final);
                _liveCodeSpan = span.LabelRow;
            }
            else if (keep > 0 && span is not null && _liveCodeSpan == span.LabelRow && _store.CodeGroupOpen)
            {
                if (i == from)
                {
                    bool copy = Copyable(span, final);
                    var collapsed = CodeSummary(_store.CodeGroupLabel, span, expanded: false, copy);
                    _store.SetCodeGroupSummary(collapsed, CodeSummary(_store.CodeGroupLabel, span, expanded: true, copy), span.SourceLines, Width, BornWidth);
                    _store.SetCodeGroupCopyText(copy && HasCopyGlyph(collapsed) ? span.Text : null);   // the text with its glyph (2026-11-02)
                }

                var segments = new List<Segment>(lines[i].Count + 1);
                segments.AddRange(lines[i]);
                segments.Add(Segment.LineBreak);
                EmitAs(segments, member: true);
            }
            else if (keep == 0 && span is not null && i == span.LabelRow + span.LabelRows - 1 && Copyable(span, final)
                && ReadsAs(lines[span.LabelRow], MarkdownView.CodeGlyph + span.Label))
            {
                // Code collapse count 0 (2026-11-01): no group, the label a plain row, its last row with the ⧉ and the line its text.
                var glyphed = WithCopyGlyph(lines[i]);
                WriteFlowLine(new SegmentLine(glyphed));
                if (HasCopyGlyph(glyphed))
                {
                    // Only with its glyph (2026-11-02, review P1-2); a wrapped label's earlier rows linked to it (2026-12-01).
                    _store.SetLastLineCopyText(span.Text, span.LabelRows);
                    _liveCodeCopyRow = span.LabelRow;
                }

                _liveCodeSpan = -1;
            }
            else
            {
                WriteFlowLine(lines[i]);
                _liveCodeSpan = -1;
                if (span is not null && span.LabelRow == _liveCodeCopyRow)
                {
                    _store.MarkLastLineCodeBody();   // a body row of the block whose label holds the text (2026-12-01)
                }
                else
                {
                    _liveCodeCopyRow = -1;
                }
            }
        }

        if (final && _liveCodeSpan >= 0)
        {
            _store.EndGroup();
            _liveCodeSpan = -1;
        }
    }

    /// <summary>
    /// Whether a code block's label carries the ⧉ (2026-11-01, copy a code block): a closed block with lines, or once the reply is
    /// <paramref name="final"/> its unclosed last one too (CommonMark ends a block at the document's end). Never one still streaming.
    /// </summary>
    private static bool Copyable(CodeSpan span, bool final) => (!span.Open || final) && span.Text.Length > 0;

    /// <summary>Whether <paramref name="row"/> ends with the ⧉ <see cref="WithCopyGlyph"/> adds (2026-11-02): a line takes its block's text only then.</summary>
    private static bool HasCopyGlyph(IReadOnlyList<Segment> row) => row.Count > 0 && row[^1].Text == CodeFoldText.CopyTail;

    /// <summary><paramref name="row"/> with <see cref="CodeFoldText.CopyTail"/> after it in the label's dim style, when it fits the width the row was laid out at; else as it is (no row is added for it).</summary>
    private List<Segment> WithCopyGlyph(IReadOnlyList<Segment> row)
    {
        var segments = new List<Segment>(row);
        int cells = segments.Where(s => !s.IsControlCode && !s.IsLineBreak).Sum(s => TextCells.Width(s.Text));
        if (cells + TextCells.Width(CodeFoldText.CopyTail) <= BornWidth)
        {
            segments.Add(new Segment(CodeFoldText.CopyTail, Theme.DimText));
        }

        return segments;
    }

    /// <summary>
    /// The line just written copies <paramref name="copy"/> (2026-12-01, <c>/shell doctor</c>'s rows): its ⧉'s left click and a right-click on
    /// it (<see cref="Scrollback.SetLastLineRowCopy"/>), never a code block's for <c>/copy code</c>. Nothing with the pane off.
    /// </summary>
    public void MarkLastLineRowCopy(string copy)
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _store.SetLastLineRowCopy(copy);
        }
    }

    /// <summary>
    /// The line just written runs <paramref name="action"/> on a click on its text (2026-12-03, plan reactive-taco item #2: <c>/shell doctor</c>'s
    /// <c>+</c> note; <see cref="TryHitRowAction"/>; since 2026-12-03 its 🗑️ line too, which answers <c>/shell isolation purge</c> the same
    /// way). Nothing with the pane off.
    /// </summary>
    public void MarkLastLineRowAction(string action)
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _store.SetLastLineRowAction(action);
        }
    }

    /// <summary>
    /// A click on a line that runs a slash line (2026-12-03, plan reactive-taco item #2, the user's pick: the whole <c>+ add its folder …</c>
    /// note is the button): true with the line in <paramref name="line"/> when buffer cell (<paramref name="x"/>, <paramref name="y"/>) is the
    /// first <c>+</c> after the └ or anything after it up to the row's last drawn character; on a wrapped note's later rows, from its first drawn
    /// character. The └, the indent and the blanks past the text are false. Found by the characters drawn (a row is laid out anew on a resize),
    /// never a stored column. Since 2026-12-03 (the user's ask) a row with no └ opens at a <see cref="RowActionGlyphs"/> glyph that is its first
    /// drawn character: the doctor's <c>🗑️ purge the container (/shell isolation purge)</c> line. Since 2026-12-04 (the doctor's
    /// <c>└ try: /cmd echo hi</c> line, the user's ask) a row with a └ opens at the first character drawn after it, whatever it is: the
    /// <c>+</c> of the notes is always that one, so they read as before.
    /// </summary>
    public bool TryHitRowAction(int x, int y, out string line)
    {
        line = "";
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (StoreRowAt(y) is not int row || _store.RowActionAt(row, out bool first) is not { } action || !RowActionAtLocked(row, x, first))
            {
                return false;
            }

            line = action;
            return true;
        }
    }

    /// <summary>Whether column <paramref name="x"/> of store row <paramref name="row"/> is on the action's text (<see cref="TryHitRowAction"/>). Under the lock.</summary>
    private bool RowActionAtLocked(int row, int x, bool first)
    {
        var rows = _store.Rows(Width);
        if (x < 0 || row < 0 || row >= rows.Count)
        {
            return false;
        }

        int at = 0;
        int start = -1;
        int end = -1;
        bool tree = false;
        bool drawn = false;
        foreach (var segment in rows[row])
        {
            if (segment.IsControlCode || segment.IsLineBreak)
            {
                continue;
            }

            var e = System.Globalization.StringInfo.GetTextElementEnumerator(segment.Text);
            while (e.MoveNext())
            {
                string element = (string)e.Current;
                int cells = Math.Max(1, TextCells.Width(element));
                bool shows = element.Trim().Length > 0;
                tree |= element == "└";
                bool opens = first
                    ? start < 0 && (tree ? shows && element != "└" : !drawn && RowActionGlyphs.Contains(element, StringComparer.Ordinal))
                    : start < 0 && shows;
                if (opens)
                {
                    start = at;
                }

                if (start >= 0 && shows)
                {
                    end = at + cells;
                }

                drawn |= shows;
                at += cells;
            }
        }

        return start >= 0 && x >= start && x < end;
    }

    /// <summary>
    /// The glyphs a row action opens at (<see cref="TryHitRowAction"/>): the doctor's <c>+</c> note's (after its └) and, since 2026-12-03 (the
    /// user's ask), its 🗑️ purge line's (the row's first drawn character). Literals here, since the UI doesn't reference the shell's text; a test
    /// holds them to <c>ShellText.AddGlyph</c> and <c>ShellText.PurgeGlyph</c>.
    /// </summary>
    internal static readonly string[] RowActionGlyphs = ["+", "🗑️"];

    /// <summary>The last reply's code blocks start with the next write (2026-11-02, the copy-code findings): <see cref="CopyTextsOfLastReply"/> counts from here.</summary>
    public void MarkCopyFloor()
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _store.MarkCopyFloor();
        }
    }

    /// <summary>
    /// The last reply's code blocks as <c>/copy code</c> numbers them (2026-11-02, review P11-3 and the copy-code findings): every ⧉ the store
    /// holds from <see cref="MarkCopyFloor"/> on, in drawn order, then the live reply's closed blocks not committed with theirs yet, so a
    /// block closed under a streaming reply counts. Empty with the pane off.
    /// </summary>
    public IReadOnlyList<string> CopyTextsOfLastReply()
    {
        if (!Enabled)
        {
            return [];
        }

        lock (_gate)
        {
            var texts = new List<string>(_store.CopyTexts());
            if (_live is ReplyBlock reply)
            {
                var view = reply.LiveView();   // the spans the commit reads (CommitLiveRowsAt)
                foreach (var span in view.CodeSpans(RenderOptions.Create(_inner, _inner.Profile.Capabilities), LayoutWidth))
                {
                    bool uncommitted = span.LabelRow >= _liveCommitted;
                    bool openGroupBare = span.LabelRow == _liveCodeSpan && _store.CodeGroupOpen && !_store.CodeGroupCopied;
                    if (Copyable(span, final: false) && (uncommitted || openGroupBare))
                    {
                        texts.Add(span.Text);
                    }
                }
            }

            return texts;
        }
    }

    /// <summary>
    /// The ⧉ under buffer cell (<paramref name="x"/>, <paramref name="y"/>) (2026-11-01, copy a code block): true with what it copies in
    /// <paramref name="text"/> — a code block's source on its label, or since 2026-12-01 a <c>/shell doctor</c> row's full path or command,
    /// <paramref name="isRow"/> saying which (<see cref="Scrollback.GlyphCopyAt"/>). The glyph is found by the character drawn at the cell (a
    /// row is laid out anew on a resize, so never a stored column), the cell right after it counting too (<see cref="CopyGlyphAtLocked"/>).
    /// On a doctor's row its value counts as the ⧉ does (2026-12-24, the user's ask: a click on the path copies it, <see cref="RowCopyAtLocked"/>);
    /// a code label's other text stays the fold's. A ⧉ in a model's own text, on a line with neither text, copies nothing. False anywhere else.
    /// </summary>
    public bool TryHitCopyGlyph(int x, int y, out string text, out bool isRow)
    {
        text = "";
        isRow = false;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (StoreRowAt(y) is not int row || _store.GlyphCopyAt(row, out bool rows) is not { } copy || !(rows ? RowCopyAtLocked(row, x) : CopyGlyphAtLocked(row, x)))
            {
                return false;
            }

            isRow = rows;

            text = copy;
            return true;
        }
    }

    /// <summary>
    /// A right-click on buffer row <paramref name="y"/> (2026-12-01, the user's ask: anywhere on a code block copies it): true with what it
    /// copies in <paramref name="text"/> — the block's source on any of its rows, label, body or folded summary, padding past the text
    /// included, else a <c>/shell doctor</c> row's copy, <paramref name="isRow"/> saying which (<see cref="Scrollback.RightClickCopyAt"/>).
    /// The column is ignored. Rows of the live reply (in the slot, not the store) answer false, as every transcript hit test does.
    /// </summary>
    public bool TryHitRightClickCopy(int x, int y, out string text, out bool isRow)
    {
        _ = x;
        text = "";
        isRow = false;
        if (!Enabled)
        {
            return false;
        }

        lock (_gate)
        {
            if (StoreRowAt(y) is not int row || _store.RightClickCopyAt(row, out isRow) is not { } copy)
            {
                return false;
            }

            text = copy;
            return true;
        }
    }

    /// <summary>
    /// Whether the character drawn at column <paramref name="x"/> of store row <paramref name="row"/> is <see cref="CodeFoldText.CopyGlyph"/>,
    /// or (2026-12-01) the cell right after one: Windows Terminal draws ⧉ from a fallback font that spills past its cell to the right, so
    /// a click on its right half landed on nothing. That cell is the next element, or a blank past the row's end. The cell before the ⧉
    /// (the label's space) stays its own. Under the lock.
    /// </summary>
    private bool CopyGlyphAtLocked(int row, int x)
    {
        var rows = _store.Rows(Width);
        if (x < 0 || row < 0 || row >= rows.Count)
        {
            return false;
        }

        int at = 0;
        bool afterGlyph = false;
        foreach (var segment in rows[row])
        {
            if (segment.IsControlCode || segment.IsLineBreak)
            {
                continue;
            }

            var e = System.Globalization.StringInfo.GetTextElementEnumerator(segment.Text);
            while (e.MoveNext())
            {
                string element = (string)e.Current;
                int cells = TextCells.Width(element);
                bool glyph = string.Equals(element, CodeFoldText.CopyGlyph, StringComparison.Ordinal);
                if (x < at + Math.Max(1, cells))
                {
                    return glyph || (afterGlyph && x == at);
                }

                afterGlyph = glyph;
                at += cells;
            }
        }

        return afterGlyph && x == at;   // the blank just past a row that ends with the ⧉
    }

    /// <summary>
    /// Whether column <paramref name="x"/> of store row <paramref name="row"/>, a row marked to copy (<see cref="Scrollback.SetLastLineRowCopy"/>), is on
    /// its ⧉ or the value after it (2026-12-24, the user's ask): from the first ⧉ to the value's last character, the cell right after the ⧉ included as in
    /// <see cref="CopyGlyphAtLocked"/>. The value ends before two blanks in a row or at the row's end, so a path's single blanks (<c>Program Files</c>)
    /// are in and its padding and the columns after it are not. Found by the characters drawn: a row is laid out anew on a resize. Under the lock.
    /// </summary>
    private bool RowCopyAtLocked(int row, int x)
    {
        var rows = _store.Rows(Width);
        if (x < 0 || row < 0 || row >= rows.Count)
        {
            return false;
        }

        int at = 0;
        int start = -1;
        int end = -1;
        bool blank = false;
        foreach (var segment in rows[row])
        {
            if (segment.IsControlCode || segment.IsLineBreak)
            {
                continue;
            }

            var e = System.Globalization.StringInfo.GetTextElementEnumerator(segment.Text);
            while (e.MoveNext())
            {
                string element = (string)e.Current;
                int cells = Math.Max(1, TextCells.Width(element));
                if (start < 0)
                {
                    if (string.Equals(element, CodeFoldText.CopyGlyph, StringComparison.Ordinal))
                    {
                        start = at;
                        end = at + cells + 1;   // the cell after it: a fallback font draws the ⧉ over both
                    }
                }
                else if (element.Trim().Length > 0)
                {
                    end = Math.Max(end, at + cells);
                    blank = false;
                }
                else if (blank)
                {
                    return x >= start && x < end;
                }
                else
                {
                    blank = true;
                }

                at += cells;
            }
        }

        return start >= 0 && x >= start && x < end;
    }

    /// <summary>
    /// Rows <paramref name="from"/> to <paramref name="to"/> of a folding block (2026-09-26, a thinking block; a command's output since
    /// 2026-12-06) into the flow as a folded group (<see cref="Scrollback.BeginFoldedGroup(IReadOnlyList{Segment})"/>): its header row the
    /// summary, written as a code label is, every other row a member. The excess commit of a long block carries on in the same group at
    /// the next commit; <paramref name="final"/> (the slot is emptied) folds it to the block's own <see cref="IFoldingLiveBlock.Summary"/>.
    /// </summary>
    private void CommitFoldedRows(IFoldingLiveBlock block, List<SegmentLine> lines, int from, int to, bool final)
    {
        for (int i = from; i < to; i++)
        {
            if (i == 0)
            {
                var segments = new List<Segment>(lines[0]);
                StoreStarting(() => _store.BeginFoldedGroup(segments, Width, BornWidth));
                WriteSummaryRow(segments);
            }
            else if (_store.FoldedGroupOpen)
            {
                var segments = new List<Segment>(lines[i].Count + 1);
                segments.AddRange(lines[i]);
                segments.Add(Segment.LineBreak);
                EmitAs(segments, member: true);
            }
            else
            {
                WriteFlowLine(lines[i]);
            }
        }

        if (final)
        {
            EndFoldedGroup(block);
        }
    }

    /// <summary>The open folded group given its summary, the block's own (<see cref="IFoldingLiveBlock.Summary"/>), and ended: it folds. Nothing without one.</summary>
    private void EndFoldedGroup(IFoldingLiveBlock block)
    {
        if (!_store.FoldedGroupOpen)
        {
            return;
        }

        _store.SetFoldedGroupSummary(
            [new Segment(block.Summary(expanded: false), Theme.DimText)],
            [new Segment(block.Summary(expanded: true), Theme.DimText)],
            Width,
            BornWidth);
        _store.EndGroup();
    }

    /// <summary>The label row of a code block into the flow as its group's summary: stored by <see cref="Scrollback.BeginCodeGroup(int, IReadOnlyList{Segment})"/>, written and counted at the bottom.</summary>
    private void EmitCodeLabel(SegmentLine row, int keep, CodeSpan span, bool final)
    {
        // Its ⧉ and its text (2026-11-01, copy a code block) on a one-row label of a block that is closed, or ends a final reply.
        bool copy = Copyable(span, final);
        var segments = copy && span.LabelRows == 1 ? WithCopyGlyph(row) : new List<Segment>(row);
        StoreStarting(() => _store.BeginCodeGroup(keep, segments, Width, BornWidth));
        var collapsed = CodeSummary(segments, span, expanded: false, copy);
        _store.SetCodeGroupSummary(collapsed, CodeSummary(segments, span, expanded: true, copy), span.SourceLines, Width, BornWidth);
        // The text only with the folded summary's ⧉, the row shown by default (2026-11-02, review P1-2: a glyph that didn't fit left a number with none).
        _store.SetCodeGroupCopyText(copy && HasCopyGlyph(collapsed) ? span.Text : null);

        WriteSummaryRow(segments);
    }

    /// <summary>A store call that opens a summary, given the write's start (<see cref="_startsHere"/>, 2026-11-02) to take.</summary>
    private void StoreStarting(Action open)
    {
        _store.StartsMessage = _startsHere;
        try
        {
            open();
        }
        finally
        {
            _startsHere = _store.StartsMessage;
            _store.StartsMessage = false;
        }
    }

    /// <summary>The width the segments being written were rendered at (2026-10-29): <see cref="_bornWidth"/>, the window's without one.</summary>
    private int BornWidth => _bornWidth > 0 ? _bornWidth : Width;

    /// <summary>
    /// A group's summary row (a code label, a thinking header) the store already took, written and counted at the bottom — fitted as the
    /// store lays it out when it was written wider than the window (2026-10-29, the resize review); nothing while scrolled.
    /// </summary>
    private void WriteSummaryRow(List<Segment> row)
    {
        if (_top >= 0)
        {
            return;
        }

        foreach (var fitted in FitRow(row, Width, BornWidth))
        {
            var ended = new List<Segment>(fitted) { Segment.LineBreak };
            _inner.Write(new SegmentList(ended));
            Count(ended);
        }
    }

    /// <summary>
    /// The label row with its label's text replaced by <see cref="CodeFoldText.Summary"/>: the indent or the reply's glyph ahead of it kept
    /// (a ⧉ on the label, in its style, drops out with it), and with <paramref name="copy"/> the summary's own ⧉ after (2026-11-01) when it fits.
    /// </summary>
    private List<Segment> CodeSummary(IReadOnlyList<Segment> label, CodeSpan span, bool expanded, bool copy = false)
    {
        var result = label.TakeWhile(s => !s.Style.Equals(Theme.MarkdownCodeLabel)).ToList();
        result.Add(new Segment(CodeFoldText.Summary(span.Label, span.SourceLines, expanded), Theme.MarkdownCodeLabel));
        return copy ? WithCopyGlyph(result) : result;
    }

    /// <summary>Whether <paramref name="row"/> is a code label reading <paramref name="label"/>: its label-coloured text starts it.</summary>
    private static bool ReadsAs(SegmentLine row, string label)
    {
        string text = string.Concat(row.Where(s => s.Style.Equals(Theme.MarkdownCodeLabel)).Select(s => s.Text));
        return text.Length > 0 && label.StartsWith(text.TrimEnd(), StringComparison.Ordinal);
    }

    /// <summary>A partial flow row is ended (the block starts at column 0), the flow cursor with it — the store's open line too.</summary>
    private void EndFlowRow()
    {
        if (_top >= 0 ? _store.LastLineOpen : _col > 0)
        {
            Emit(new List<Segment> { Segment.LineBreak });
        }
    }

    /// <summary>One laid-out line into the flow, at the flow cursor (column 0), ended and counted.</summary>
    private void WriteFlowLine(SegmentLine line)
    {
        var segments = new List<Segment>(line.Count + 1);
        segments.AddRange(line);
        segments.Add(Segment.LineBreak);
        Emit(segments);
    }

    /// <summary>
    /// How many rows under the upper rule the terminal's cursor sits, as the LAST draw left it (the
    /// drawn overlay, never the requested one): the overlay's first row (0) without a slot, else the
    /// cursor's input row under the overlay's rows. What <see cref="Lift"/>, <see cref="Close"/> and
    /// <see cref="RedrawHint"/> count from.
    /// </summary>
    private int CursorDepth => !_drawnOverlay ? _cursorRow : _drawnInput ? _overlayRows + _cursorRow : 0;

    /// <summary>How many rows under the terminal's cursor the first row under the lower rule sits, as last drawn: over the rows under the cursor and the rule; the hint row there by default.</summary>
    private int FirstBarRowBelowCursor => _paneRows - 2 - BarRows - _stripRows - _scrollRows - CursorDepth;

    /// <summary>How many rows under the terminal's cursor the Status bar (the hint row until 2026-10-14) sits, as last drawn: under the Hints bar's row, or wherever <see cref="BarOrder"/> put it (2026-10-12).</summary>
    private int HintRowBelowCursor => RowBelowCursor(PaneBar.Status);

    /// <summary>How many rows under the terminal's cursor the Hints bar sits, as last drawn (2026-10-14): the first under the lower rule by default.</summary>
    private int HintsRowBelowCursor => RowBelowCursor(PaneBar.Hints);

    /// <summary>How many rows under the terminal's cursor the pane's last row sits, as last drawn: whichever row the order put last (the home bar by default, when drawn).</summary>
    private int LastRowBelowCursor => _paneRows - 2 - _stripRows - _scrollRows - CursorDepth;

    /// <summary>How many rows over the terminal's cursor the scroll's row sits (2026-10-01), as last drawn: over the upper rule, and the picture strip's rows with their rule when drawn.</summary>
    private int ScrollRowAboveCursor => CursorDepth + 1 + _stripRows + 1;

    /// <summary>How many rows under the terminal's cursor the performance bar sits, as last drawn (2026-10-12).</summary>
    private int PerfRowBelowCursor => RowBelowCursor(PaneBar.Perf);

    /// <summary>How many rows under the terminal's cursor the toolbar sits, as last drawn.</summary>
    private int ToolbarRowBelowCursor => RowBelowCursor(PaneBar.Toolbar);

    /// <summary>How many rows under the terminal's cursor the home bar sits, as last drawn (2026-10-12).</summary>
    private int HomeRowBelowCursor => RowBelowCursor(PaneBar.Home);

    /// <summary>
    /// How many rows under the terminal's cursor <paramref name="bar"/> sits, as last drawn (2026-10-12, Toolbar order): the first
    /// row under the lower rule and one more for each row drawn over it in <see cref="_drawnBars"/>.
    /// </summary>
    private int RowBelowCursor(PaneBar bar)
    {
        int down = FirstBarRowBelowCursor;
        foreach (var drawn in _drawnBars)
        {
            if (drawn == bar)
            {
                break;
            }

            down += drawn switch
            {
                PaneBar.Hints => _hintsRows,
                PaneBar.Toolbar => _toolbarRows,
                PaneBar.Perf => _perfRows,
                PaneBar.Home => _homeRows,
                _ => 1,
            };
        }

        return down;
    }

    /// <summary>
    /// The lower rule with <see cref="LowerRuleItems"/> at its right edge (2026-11-23, the jobs group; the processes' count since 2026-10-12,
    /// the bare rule until then and while none is answered): the items remembered for the tick and where each landed for
    /// <see cref="LowerRuleItemAt"/>. The items are in the upper rule's ⤡ style, <see cref="Theme.AccentSecondary"/> (2026-10-12, the user's
    /// ask), the rule around them in <see cref="Theme.PaneRule"/>, two rule glyphs (<see cref="LowerRuleGap"/>) between each two. The queued
    /// count (<see cref="LowerRuleKind.Queued"/>, 2026-11-26, the user's ask) is pinned at the left end instead, <c>─ ⏳ 2 queued </c>, the
    /// fill after it, in the same styles; since 2026-11-27 the pictures' timer (<see cref="LowerRuleKind.Pictures"/>) before it,
    /// <c>─ 🖼️  00:38 ── ⏳ 2 queued </c>, the two as the right items are spaced.
    /// </summary>
    private void WriteLowerRule(int width)
    {
        WriteLowerRuleRow(width);
        _inner.WriteLine();
    }

    /// <summary>The kinds pinned at the lower rule's left end, in their order (2026-11-27): the pictures' timer, then the queued count.</summary>
    private static bool IsLowerRuleLeft(LowerRuleKind kind) => kind is LowerRuleKind.Pictures or LowerRuleKind.Queued or LowerRuleKind.Timers;   // the timers after the queued count (2026-11-29)

    /// <summary><see cref="WriteLowerRule"/>'s row with no line break (2026-11-27), so <see cref="RedrawLowerRule"/> writes it in place.</summary>
    private void WriteLowerRuleRow(int width)
    {
        var items = _lowerRuleItems() ?? [];
        _drawnLowerRuleKey = LowerRuleKey(items);
        // The mark the upper rule took this frame (WriteUpperRule): a change since redraws both at the tick.
        var rule = _drawnRuleMark ?? Theme.PaneRule;
        var (kept, left) = LowerRuleFit(items, width);
        if (kept.Count == 0)
        {
            _lowerItemSpans = [];
            WriteRuleText(new string(RuleGlyph, Math.Max(0, width)), 0, width, rule);
            return;
        }

        var spans = new List<(LowerRuleKind, int, int)>(kept.Count);
        int at = 0;
        var right = kept;
        int lead = 0;
        while (lead < kept.Count && IsLowerRuleLeft(kept[lead].Kind))
        {
            lead++;
        }

        if (lead > 0)
        {
            // The left run (2026-11-26, the queued count; the pictures' timer before it since 2026-11-27): a glyph and a space, each item
            // with the gap between two, a space, then the fill.
            WriteRuleText(RuleGlyph + " ", 0, width, rule);
            at = 2;
            for (int i = 0; i < lead; i++)
            {
                if (i > 0)
                {
                    string between = " " + new string(RuleGlyph, LowerRuleGap) + " ";
                    WriteRuleText(between, at, width, rule);
                    at += between.Length;
                }

                int cells = TextCells.Width(kept[i].Text);
                spans.Add((kept[i].Kind, at, cells));
                _inner.Write(new RawText(kept[i].Text, Theme.AccentSecondary));
                at += cells;
            }

            right = kept.Skip(lead).ToList();
            if (right.Count == 0)
            {
                WriteRuleText(" " + new string(RuleGlyph, left), at, width, rule);
                _lowerItemSpans = [.. spans];
                return;
            }

            WriteRuleText(" ", at, width, rule);
            at++;
        }

        WriteRuleText(new string(RuleGlyph, left) + " ", at, width, rule);
        at += left + 1;
        for (int i = 0; i < right.Count; i++)
        {
            if (i > 0)
            {
                string between = " " + new string(RuleGlyph, LowerRuleGap) + " ";
                WriteRuleText(between, at, width, rule);
                at += between.Length;
            }

            int cells = TextCells.Width(right[i].Text);
            spans.Add((right[i].Kind, at, cells));
            _inner.Write(new RawText(right[i].Text, Theme.AccentSecondary));
            at += cells;
        }

        _lowerItemSpans = [.. spans];
        WriteRuleText(" " + RuleGlyph, at, width, rule);
    }

    /// <summary>The lower rule's row, under the input rows and over the first bar.</summary>
    private int LowerRuleRowBelowCursor => FirstBarRowBelowCursor - 1;

    /// <summary>
    /// The lower rule again, in place (2026-11-27, the pictures' timer): only its row, when only its items' texts moved, so a picture's
    /// clock costs one row a second, not the whole pane, as <see cref="RedrawHint"/> does for the hint row. Its click spans follow.
    /// </summary>
    private void RedrawLowerRule()
    {
        if (!_drawn || _batch > 0 || _modal > 0)
        {
            return;
        }

        int width = Width;
        RedrawRow(LowerRuleRowBelowCursor, () => WriteLowerRuleRow(width));
    }

    /// <summary>Whether the lower rule's items moved while the upper rule, the mark, the gradient and the buttons stayed as drawn (2026-11-27).</summary>
    private bool OnlyLowerRuleChanged() =>
        string.Equals(_ruleTitle(), _drawnRuleTitle, StringComparison.Ordinal)
        && Equals(RuleMarks.StyleFor(_ruleMark, Theme.PageGround, Theme.PageInk), _drawnRuleMark)
        && ReferenceEquals(Theme.RuleStops, _drawnRuleStops)
        && !RuleButtonsChanged()
        && LowerRuleMoved();

    /// <summary>Whether <see cref="LowerRuleItems"/>' texts aren't the drawn lower rule's.</summary>
    private bool LowerRuleMoved() => !string.Equals(LowerRuleKey(_lowerRuleItems() ?? []), _drawnLowerRuleKey, StringComparison.Ordinal);

    /// <summary>The rule glyphs between two items on the lower rule.</summary>
    public const int LowerRuleGap = 2;

    /// <summary>The items' texts as one string, so the tick sees any change (the download's spinner, a loop's <c>· ending</c>).</summary>
    private static string LowerRuleKey(IReadOnlyList<LowerRuleItem> items) =>
        string.Join("\u001f", items.Where(i => i.Text.Length > 0).Select(i => ((int)i.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + i.Text));

    /// <summary>
    /// Which kinds a narrow lower rule drops first (2026-11-23, the user's ask; the status bar's jobs joined on 2026-11-25): the seed (2026-12-30), the update's
    /// marker, the idle unload's last minute (2026-12-30) and the pin, the reflection, the speech and voice setups, the MCP wave, the download, the loop, the botchat's extras, the queued count
    /// (2026-11-26), the processes' count, and last the pictures' timer (2026-11-27, the user's call: the one sign a picture is under way,
    /// now that it's off the hint row) — those three only beside another item (<see cref="LowerRuleFit"/>); the camera never. Lower drops
    /// sooner; null is never dropped.
    /// </summary>
    public static int? LowerRuleDropRank(LowerRuleKind kind) => kind switch
    {
        LowerRuleKind.Seed => -1,   // 2026-12-30: a standing reminder, under the ranks that were pinned already
        LowerRuleKind.Update => 0,
        LowerRuleKind.IdleUnload => 1,   // 2026-12-30: beside the pin's; of two equal ranks the first item goes first, so 💤 before 📌
        LowerRuleKind.Pinned => 1,   // 2026-11-29: the pin's mark, a reminder (the pane names it too)
        LowerRuleKind.Pictures => 11,
        LowerRuleKind.Learning => 2,
        LowerRuleKind.Speech => 3,
        LowerRuleKind.Warmup => 3,   // 2026-12-02: a setup, as speech's is; a narrow window drops it early
        LowerRuleKind.Voice => 4,
        LowerRuleKind.Mcp => 5,
        LowerRuleKind.Download => 6,
        LowerRuleKind.Isolation => 6,   // 2026-11-30: a setup under way, as the download is
        LowerRuleKind.Loop => 7,
        LowerRuleKind.Extras => 8,
        LowerRuleKind.Queued => 9,
        LowerRuleKind.Processes => 10,
        LowerRuleKind.Timers => 12,   // 2026-11-29: last of all, a ringing timer being the one item you must see
        _ => null,
    };

    /// <summary>
    /// The lower rule's layout over <paramref name="width"/> cells (2026-11-23, the jobs group; <c>MarkerFit</c> until then): the items kept,
    /// in their order, and the rule glyphs at their left. Items are dropped whole by <see cref="LowerRuleDropRank"/> until
    /// <see cref="RuleTitleMinRule"/> glyphs stay at the left; an item is never cut, except <c>⚡ n</c>, <c>📷</c>, <c>⏳</c> or the pictures' timer left alone, which is
    /// <see cref="RuleWithTitle"/>'s fit as before. <c>⚡ n</c> goes only with another item beside it (2026-11-25: the camera, which is
    /// never dropped; else two that don't fit would leave the bare rule). Empty texts are skipped; nothing kept = the bare rule. The queued
    /// count (2026-11-26) is weighed with the rest, then drawn at the left end: <c>─ </c>, its text and a space, the fill (the returned
    /// <c>Left</c>) between it and the others, and the fill at least <see cref="RuleTitleMinRule"/> either way. Pure, pinned.
    /// </summary>
    public static (IReadOnlyList<LowerRuleItem> Kept, int Left) LowerRuleFit(IReadOnlyList<LowerRuleItem> items, int width)
    {
        ArgumentNullException.ThrowIfNull(items);
        var kept = items.Where(i => !string.IsNullOrEmpty(i.Text)).ToList();
        while (kept.Count > 0)
        {
            int left = width - LowerRuleUsed(kept);
            if (left >= RuleTitleMinRule)
            {
                return (kept, left);
            }

            int drop = -1;
            for (int i = 0; i < kept.Count; i++)
            {
                if (LowerRuleDropRank(kept[i].Kind) is int rank && (kept.Count > 1 || kept[i].Kind is not (LowerRuleKind.Processes or LowerRuleKind.Queued or LowerRuleKind.Pictures or LowerRuleKind.Timers)) && (drop < 0 || rank < LowerRuleDropRank(kept[drop].Kind)))
                {
                    drop = i;
                }
            }

            if (drop < 0)
            {
                break;
            }

            kept.RemoveAt(drop);
        }

        return kept.Count == 1 && FitRuleTitle(kept[0].Text, width) is var (fitted, cut)
            ? ([kept[0] with { Text = fitted }], cut)
            : ([], Math.Max(0, width));
    }

    /// <summary>
    /// The cells the lower rule's <paramref name="kept"/> items take beside the fill: each at the left end (the queued count, 2026-11-26; the
    /// pictures' timer, 2026-11-27) its text and three (<c>─ </c> before, a space after), and one more cell between two of them (the gap's
    /// <c> ── </c>); the others their texts, the gaps between them, a space either side and the last glyph.
    /// </summary>
    private static int LowerRuleUsed(List<LowerRuleItem> kept)
    {
        int used = 0;
        int rest = 0;
        int restCells = 0;
        int lefts = 0;
        foreach (var item in kept)
        {
            if (IsLowerRuleLeft(item.Kind))
            {
                used += TextCells.Width(item.Text) + 3 + (lefts++ > 0 ? LowerRuleGap - 1 : 0);
            }
            else
            {
                rest++;
                restCells += TextCells.Width(item.Text);
            }
        }

        return rest == 0 ? used : used + restCells + ((rest - 1) * (LowerRuleGap + 2)) + 3;   // a space either side, the last glyph
    }

    /// <summary>
    /// A stretch of a rule drawn from <paramref name="column"/> of a line <paramref name="fullWidth"/> cells wide (2026-11-01, the
    /// gradient rules): flat in <paramref name="flat"/> under a <c>/mark</c> or while this frame's <see cref="_drawnRuleStops"/> is null,
    /// else each run of <see cref="RuleGlyph"/> in <see cref="Theme.RuleRuns"/>' colors at its own column, so the input line's rules
    /// and the strip's sample one gradient across the window. Anything else in the text (the spaces around a title) stays flat.
    /// </summary>
    private void WriteRuleText(string text, int column, int fullWidth, Style flat)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (_drawnRuleMark is not null || _drawnRuleStops is not { } stops)
        {
            _inner.Write(new RawText(text, flat));
            return;
        }

        int i = 0;
        while (i < text.Length)
        {
            int start = i;
            bool glyphs = text[i] == RuleGlyph;
            while (i < text.Length && (text[i] == RuleGlyph) == glyphs)
            {
                i++;
            }

            string piece = text[start..i];
            if (glyphs)
            {
                foreach (var (runText, color) in Theme.RuleRuns(piece.Length, stops, column, fullWidth, RuleGlyph))
                {
                    _inner.Write(new RawText(runText, new Style(foreground: color)));
                }
            }
            else
            {
                _inner.Write(new RawText(piece, flat));
            }

            column += TextCells.Width(piece);
        }
    }

    /// <summary>
    /// The picture strip's rule (<see cref="StripRule"/>): the close × at its right in <see cref="Theme.DimText"/> as an
    /// overlay's; where it landed is kept for the hit test.
    /// </summary>
    private void WriteStripRule(int width)
    {
        var parts = StripRule(width);
        _stripCloseColumn = parts.CloseColumn;
        // The rule's own pieces shade along the gradient (2026-11-01) unless a /mark is up: the strip ignores a mark's color and stays
        // flat in the pane rule's then, so a marked window shows no gradient anywhere around the input line.
        int column = 0;
        foreach (var (text, style, rule) in new[] { (parts.Fill, Theme.PaneRule, true), (parts.Close, Theme.DimText, false), (parts.Tail, Theme.PaneRule, true) })
        {
            if (text.Length > 0)
            {
                if (rule)
                {
                    WriteRuleText(text, column, width, style);
                }
                else
                {
                    _inner.Write(new RawText(text, style));
                }
            }

            column += TextCells.Width(text);
        }

        _inner.WriteLine();
    }

    /// <summary>
    /// The picture strip's rule cut in the pieces <see cref="StripRule"/> draws in their own styles, left to right — the
    /// rule's <see cref="Fill"/>, the <see cref="Close"/> glyph and the rule's <see cref="Tail"/> — and the column the ×
    /// starts at (−1 = not drawn).
    /// </summary>
    public readonly record struct StripRuleParts(string Fill, string Close, string Tail, int CloseColumn)
    {
        /// <summary>The whole rule as one string.</summary>
        public string Text => Fill + Close + Tail;
    }

    /// <summary>
    /// The picture strip's rule of <paramref name="width"/> cells (2026-09-28, the user's layout): the close ×
    /// (<see cref="CloseGlyph"/>) at the right with a space either side — <c>────────── × ─</c>. The viewer's 🎞️ at its left
    /// went on 2026-11-25 (the user's ask: one 🎞️, the upper rule's, which closes and opens the strip). A width that cannot hold
    /// even the × is the bare rule. Pure, pinned.
    /// </summary>
    public static StripRuleParts StripRule(int width)
    {
        width = Math.Max(0, width);
        string tail = " " + RuleGlyph;
        int closeCells = TextCells.Width(CloseGlyph);
        int right = 1 + closeCells + TextCells.Width(tail);   // " × ─"
        return width - right >= 1
            ? new StripRuleParts(new string(RuleGlyph, width - right) + " ", CloseGlyph, tail, width - closeCells - TextCells.Width(tail))
            : new StripRuleParts(new string(RuleGlyph, width), "", "", -1);
    }

    /// <summary>
    /// The upper rule with <see cref="RuleTitle"/> at its right edge and, while something in the transcript folds and no
    /// overlay is up, ⤡ at its left (<see cref="UpperRule"/>) in <see cref="Theme.AccentSecondary"/>; the title, whether the button
    /// was wanted and where it landed are remembered for the tick and <see cref="TryHitFoldButton"/>. The strip's 🎞️
    /// (<see cref="StripToggle"/>, 2026-10-03) the same, for <see cref="TryHitStripToggle"/>. Under an overlay, where those two hide, its
    /// <see cref="RuleMessage"/> takes the left end in a style of its own, never the mark's or the gradient's (2026-12-30).
    /// </summary>
    private void WriteUpperRule(int width)
    {
        _drawnRuleTitle = _ruleTitle();
        _drawnFolds = FoldsWanted();
        _drawnStripToggle = StripToggleWanted();
        _drawnRuleMark = RuleMarks.StyleFor(_ruleMark, Theme.PageGround, Theme.PageInk);
        var rule = _drawnRuleMark ?? Theme.PaneRule;
        var message = _overlay?.Message;
        var parts = UpperRule(_drawnRuleTitle, _drawnFolds, width, _drawnStripToggle, message?.Drawn);
        _foldColumn = parts.FoldColumn;
        _stripToggleColumn = parts.StripColumn;
        _ruleTitleColumn = parts.TitleColumn;
        _ruleTitleCells = parts.TitleCells;
        WriteRuleText(parts.Lead, 0, width, rule);
        foreach (var text in new[] { parts.Button, parts.Strip })
        {
            if (text.Length > 0)
            {
                _inner.Write(new RawText(text, Theme.AccentSecondary));
            }
        }

        if (parts.Message.Length > 0)
        {
            _inner.Write(new RawText(parts.Message, message!.Style));
        }

        // The rest: the glyphs in the rule's style (a mark's, 2026-10-18; the gradient's, 2026-11-01), the session's name between them
        // in the theme's, or under a mark on a slab of the mark's color in the page's ground (2026-12-07, the user's ask, as Claude Code
        // draws its session label): StyleFor floors a mark at 4.5:1 against the page's ground, so the slab reads either way round.
        int restColumn = TextCells.Width(parts.Lead + parts.Button + parts.Strip + parts.Message);
        int restWidth = width - restColumn;
        if (FitRuleTitle(_drawnRuleTitle, restWidth) is var (fitted, left))
        {
            WriteRuleText(new string(RuleGlyph, left), restColumn, width, rule);
            _inner.Write(new RawText(" " + fitted + " ", _drawnRuleMark is { } mark
                ? new Style(foreground: Theme.PageGround, background: mark.Foreground)
                : Theme.PaneRule));
            WriteRuleText(RuleGlyph.ToString(), restColumn + left + 2 + TextCells.Width(fitted), width, rule);
        }
        else if (parts.Rest.Length > 0)
        {
            WriteRuleText(parts.Rest, restColumn, width, rule);
        }

        _inner.WriteLine();
    }

    /// <summary>The upper rule's ⤡ is wanted: something in the store folds (<see cref="Scrollback.AnyFolds"/>) and no overlay is up — under one they go, as the strip does.</summary>
    private bool FoldsWanted() => _overlay is null && _store.AnyFolds;

    /// <summary>The upper rule's <see cref="StripToggle"/> label, or null: one answered, no overlay up and room in the window for the strip it closes or brings back.</summary>
    private string? StripToggleWanted() =>
        _overlay is null && _stripToggle() is { Length: > 0 } label && StripFits(Width, Height, ReservedBarRowsFor(Height)) ? label : null;

    /// <summary>
    /// Whether the upper rule's buttons wanted now are not what the drawn rule shows: a run came to fold, or the last fold
    /// went; the strip got its first picture or lost its last, the setting flipped, the window's room for the strip changed (2026-10-03).
    /// </summary>
    private bool RuleButtonsChanged() => FoldsWanted() != _drawnFolds || !string.Equals(StripToggleWanted(), _drawnStripToggle, StringComparison.Ordinal);

    /// <summary>
    /// The upper rule cut in the pieces <see cref="UpperRule"/> draws in their own styles, left to right — the rule's
    /// <see cref="Lead"/>, the <see cref="Button"/> (⤡ and the space after it) and the <see cref="Rest"/>
    /// (<see cref="RuleWithTitle"/>'s) — and the column ⤡ is at (−1 = not drawn); the column the title starts at (−1 = none
    /// drawn) and its cells (2026-09-28, for <see cref="TryHitRuleTitle"/>).
    /// </summary>
    /// <remarks>
    /// <see cref="Strip"/> is the picture strip's 🎞️ and the space after it (2026-10-03, <see cref="StripToggle"/>), drawn between
    /// the <see cref="Button"/> and the <see cref="Rest"/>, at <see cref="StripColumn"/> (−1 = not drawn). <see cref="Message"/> is an overlay's
    /// response and the space after it (2026-12-30), in the buttons' place.
    /// </remarks>
    public readonly record struct UpperRuleParts(string Lead, string Button, string Rest, int FoldColumn, int TitleColumn = -1, int TitleCells = 0, string Strip = "", int StripColumn = -1, string Message = "")
    {
        /// <summary>The whole rule as one string.</summary>
        public string Text => Lead + Button + Strip + Message + Rest;
    }

    /// <summary>
    /// A pane's response for the upper rule (2026-12-30, the user's pick): a warning's and an error's glyph and color as in the transcript, the glyph's indent
    /// off; a notice without its <c>·</c>, in <see cref="Theme.AccentSecondary"/> as the lower rule's items are (the user's pick).
    /// </summary>
    public sealed record RuleMessage(MenuPane.NoticeKind Kind, string Text)
    {
        /// <summary>The text as the rule has it, spaced for this terminal's emoji (<see cref="TextCells.Spaced"/>): a rule never passes through <see cref="NarrowGaps"/>.</summary>
        public string Drawn => TextCells.Spaced(Kind switch
        {
            MenuPane.NoticeKind.Warning => TranscriptRenderer.WarningGlyph.TrimStart() + Text,
            MenuPane.NoticeKind.Error => TranscriptRenderer.ErrorGlyph.TrimStart() + Text,
            _ => Text,
        });

        /// <summary>The kind's style, the transcript's but for a notice's.</summary>
        public Style Style => Kind switch
        {
            MenuPane.NoticeKind.Warning => new Style(foreground: Theme.Warn),
            MenuPane.NoticeKind.Error => Theme.ErrorText,
            _ => Theme.AccentSecondary,
        };
    }

    /// <summary>What stands before a message on the upper rule: two rule glyphs and a space.</summary>
    private static readonly string s_messageLead = new string(RuleGlyph, 2) + " ";

    /// <summary>
    /// Whether <paramref name="message"/> (<see cref="RuleMessage.Drawn"/>) fits an upper rule of <paramref name="width"/> cells (2026-12-30): one line, the
    /// session's name whole and <see cref="RuleTitleMinRule"/> glyphs of rule left between them. Pure, pinned.
    /// </summary>
    public static bool MessageFitsRule(string message, string title, int width)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(title);
        return !string.IsNullOrWhiteSpace(message) && !message.Any(char.IsControl)
            && TextCells.Width(s_messageLead + message + " ") + RuleTitleMinRule + (title.Length > 0 ? TextCells.Width(title) + 3 : 0) <= width;
    }

    /// <summary>
    /// A pane's response as the upper rule would have it now, or null when it doesn't fit there (<see cref="MessageFitsRule"/>) and takes rows of the
    /// pane's own; for <see cref="ShowOverlay"/>.
    /// </summary>
    public RuleMessage? FitsRule(MenuPane.NoticeKind kind, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var message = new RuleMessage(kind, text);
        lock (_gate)
        {
            return MessageFitsRule(message.Drawn, _ruleTitle(), Width) ? message : null;
        }
    }

    /// <summary>
    /// The upper rule of <paramref name="width"/> cells (2026-09-28, the user's ask): with <paramref name="folds"/>,
    /// <see cref="FoldGlyph"/> after the rule's first glyph with a space either side, then <see cref="RuleWithTitle"/> over the
    /// rest — <c>─ ⤡ ──────── title ─</c>. Until 2026-09-29 it was the ↘️ ↖️ pair with the space at their left alone (Windows
    /// Terminal drew each emoji with room of its own at its right); the one-cell ⤡ has no such room, so it is spaced as the
    /// title is. With a <paramref name="strip"/> label (2026-10-03, the user's ask: the picture strip's 🎞️) it
    /// follows ⤡ with a space after it, or takes ⤡'s place without folds — <c>─ ⤡ 🎞️ ──────── title ─</c>,
    /// <c>─ 🎞️ ──────── title ─</c>. A width that cannot keep <see cref="RuleTitleMinRule"/> glyphs after the buttons drops
    /// the 🎞️ first, then ⤡; with neither it is <see cref="RuleWithTitle"/> alone. Pure, pinned. The private mark 🕶️ followed the buttons from
    /// 2026-11-25 until 2026-12-03 (the user's call: it leads the status bar's Status icons now, <see cref="App.ChatScreen.PrivateStrip"/>), and
    /// the shell-isolation mark from 2026-11-30 until 2026-12-02 (the toolbar's isolation item since). An overlay's <paramref name="message"/>
    /// (2026-12-30) stands where they would, after two glyphs — <c>── Memory mode: read-only ──────── title ─</c>; one that stopped fitting since
    /// its pane was laid out is cut, the title the way it always is.
    /// </summary>
    public static UpperRuleParts UpperRule(string title, bool folds, int width, string? strip = null, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        width = Math.Max(0, width);
        int messageRoom = width - TextCells.Width(s_messageLead) - 1 - RuleTitleMinRule;
        if (!string.IsNullOrEmpty(message) && messageRoom > 0)
        {
            string said = Fit(message, messageRoom) + " ";
            int saidCells = TextCells.Width(s_messageLead + said);
            var (column, cells) = TitleSpan(title, width - saidCells, saidCells);
            return new UpperRuleParts(s_messageLead, "", RuleWithTitle(title, width - saidCells), -1, column, cells, Message: said);
        }

        string lead = RuleGlyph + " ";
        string button = folds ? FoldGlyph + " " : "";
        string film = string.IsNullOrEmpty(strip) ? "" : strip + " ";
        if (film.Length > 0 && width - TextCells.Width(lead + button + film) < RuleTitleMinRule)
        {
            film = "";
        }

        if (button.Length > 0 && width - TextCells.Width(lead + button) < RuleTitleMinRule)
        {
            button = "";
        }

        if (button.Length == 0 && film.Length == 0)
        {
            var (plainColumn, plainCells) = TitleSpan(title, width, 0);
            return new UpperRuleParts("", "", RuleWithTitle(title, width), -1, plainColumn, plainCells);
        }

        int leadCells = TextCells.Width(lead);
        int used = leadCells + TextCells.Width(button) + TextCells.Width(film);
        var (titleColumn, titleCells) = TitleSpan(title, width - used, used);
        return new UpperRuleParts(
            lead,
            button,
            RuleWithTitle(title, width - used),
            button.Length > 0 ? leadCells : -1,
            titleColumn,
            titleCells,
            film,
            film.Length > 0 ? leadCells + TextCells.Width(button) : -1);
    }

    /// <summary>Where <see cref="RuleWithTitle"/> of <paramref name="width"/> cells, drawn from column <paramref name="offset"/>, puts its title: the column and the cells, (−1, 0) with none.</summary>
    private static (int Column, int Cells) TitleSpan(string title, int width, int offset) =>
        FitRuleTitle(title, width) is var (fitted, left) ? (offset + left + 1, TextCells.Width(fitted)) : (-1, 0);

    /// <summary>
    /// <see cref="RuleWithTitle"/>'s fit: the title cut to the room left after <see cref="RuleTitleMinRule"/> glyphs, and the rule
    /// glyphs at its left; null for an empty title or a width with no room for a one-cell title.
    /// </summary>
    private static (string Fitted, int Left)? FitRuleTitle(string title, int width)
    {
        int room = width - RuleTitleMinRule - 3;   // the space either side and the last glyph
        if (title.Length == 0 || room < 1)
        {
            return null;
        }

        string fitted = Fit(title, room);
        return (fitted, width - TextCells.Width(fitted) - 3);
    }

    /// <summary>The least rule glyphs kept at the left of a titled upper rule; a title that would leave fewer is cut, a width that cannot hold even a cut title gets the bare rule.</summary>
    public const int RuleTitleMinRule = 8;

    /// <summary>
    /// The upper rule of <paramref name="width"/> cells: bare for an empty <paramref name="title"/>,
    /// else the rule, a space, the title, a space and one last rule glyph at the edge —
    /// <c>──────── settings-layout-reorder ─</c> (2026-09-18, the user's picture). The title is cut
    /// with <see cref="Fit"/> so <see cref="RuleTitleMinRule"/> glyphs stay on the left; a width
    /// with no room for a one-cell title after them is the bare rule. Pinned.
    /// </summary>
    public static string RuleWithTitle(string title, int width)
    {
        ArgumentNullException.ThrowIfNull(title);
        return FitRuleTitle(title, width) is var (fitted, left)
            ? new string(RuleGlyph, left) + " " + fitted + " " + RuleGlyph
            : new string(RuleGlyph, Math.Max(0, width));
    }

    /// <summary>The title <see cref="RuleTitle"/> answers now is not the one on the drawn upper rule, or <see cref="LowerRuleItems"/>' not the lower one's (2026-10-12; the items since 2026-11-23).</summary>
    private bool RuleTitleChanged() =>
        !string.Equals(_ruleTitle(), _drawnRuleTitle, StringComparison.Ordinal)
        || !string.Equals(LowerRuleKey(_lowerRuleItems() ?? []), _drawnLowerRuleKey, StringComparison.Ordinal)
        || !Equals(RuleMarks.StyleFor(_ruleMark, Theme.PageGround, Theme.PageInk), _drawnRuleMark)   // a /mark (2026-10-18), or its page's shade (2026-11-17)
        || !ReferenceEquals(Theme.RuleStops, _drawnRuleStops);   // Gradient rules flipped or the palette changed (2026-11-01)

    private void WriteHintRow()
    {
        int max = HintRoom;
        if (StatusWhole() is { } whole)
        {
            // A picture on its way to the line (2026-09-28): the row is the drag's alone, in the strip button's style, no zones.
            // An alert (2026-10-01, the kill switch's first press) the same, in the warning's style.
            string shown = Fit(Spaced(whole), max);
            _inner.Write(new RawText(shown, _dragHint is not null ? Theme.AccentSecondary : _alertFlash ? Theme.Hint : Theme.WarnText));
            _inner.Write(EraseLineEnd);
            _shownHint = shown;
            _hintStrip = "";
            _hintStripColumn = 0;
            _trailerColumn = -1;
            _markColumn = -1;
            _unloadedColumn = -1;
            _hintKvColumn = -1;
            _hintKvCells = 0;
            _trailerEnd = int.MaxValue;
            _markEnd = int.MaxValue;
            _hintPathColumn = -1;
            _hintPathCells = 0;
            _usageColumn = -1;
            _usageCells = 0;
            _labelColumn = -1;
            _labelCells = 0;
            _tallyColumn = -1;
            _tallyCells = 0;
            return;
        }

        string mark = _trailerMark();
        _tallyColumn = -1;
        _tallyCells = 0;
        if (_busyLabel is { } sided && _hintLayout is { } busyLayout)
        {
            WriteBusySided(sided, busyLayout, max, mark);
        }
        else if (_busyLabel is { } label)
        {
            // The strip, then the frame in its own style, then the label and its count in what is
            // left ahead of the trailer — the same cut PinRight makes, in four styles; the trailer
            // gives way to the uncut left as PinRight's does (2026-09-28).
            string frame = Theme.SpinnerFrames[_frame % Theme.SpinnerFrames.Length];
            // The tally beside the label (2026-09-25), where the standing row would have it: not under an overlay's hint (nor
            // under the scroll's until 2026-10-01, when it went to a row of its own).
            string usage = !OverlayOnStatus ? _busyUsage() : "";
            var elapsed = _time.GetElapsedTime(_busySince);
            TimeSpan? step = _stageSince != _busySince && _stepClockShown() ? _time.GetElapsedTime(_stageSince) : null;
            // A label HideLabel takes (the ComfyUI generation's, 2026-11-27: its time is on the lower rule) goes, its clocks with it.
            bool hidden = _hideLabel(label);
            string shownBusy = hidden ? "" : BusyText(label, elapsed, step);
            // The way out named at the row's end (2026-10-04) while the screen's turn runs and no pane's keys stand there instead
            // (a pane's keys are the Hints bar's while it has a row, 2026-10-14).
            string hint = Spaced((OverlayOnStatus ? _overlay!.Hint : null) ?? (_stopHintShown() ? StopHint : ""));
            string unfitted = Unfitted(hint);
            string Unfitted(string shownHint) => " " + HintRow(Labelled(shownBusy, usage), shownHint);
            string labelled = " " + Labelled(shownBusy, usage);
            // Read once (2026-10-01): an embedded download's strip turns with the clock, and two reads astride a frame
            // would leave _hintStrip blank below — its 📥 dead to a click for the draw.
            string glyphs = _strip();
            string strip = StripPrefix(glyphs);
            string right = Trail(_trailer(), mark, max, TextCells.Width(strip) + TextCells.Width(frame) + TextCells.Width(unfitted));
            int leftMax = right.Length == 0 ? max : max - TextCells.Width(right) - TrailerGap;
            string prefix = Fit(strip, leftMax - TextCells.Width(frame));
            int restMax = leftMax - TextCells.Width(prefix) - TextCells.Width(frame);
            if (OverlayOnStatus && TextCells.Width(unfitted) > restMax)
            {
                // A pane's keys give way a piece at a time (2026-12-20), Esc last, where the cut took the row's end.
                unfitted = Unfitted(MenuFilter.Fitted(hint, restMax - (TextCells.Width(unfitted) - TextCells.Width(hint))));
            }

            string rest = Fit(unfitted, restMax);
            string left = prefix + frame + rest;
            string tail = right.Length == 0 ? "" : new string(' ', max - TextCells.Width(left) - TextCells.Width(right)) + right;
            _inner.Write(new RawText(prefix, Theme.Hint));
            _inner.Write(new RawText(frame, Theme.SpinnerStyle));
            WriteTrailed(rest + tail, mark);
            _shownHint = left + tail;
            // The strip's place (2026-09-24): column 0, as on the standing row — when the fit left it whole, a cut glyph being no button.
            _hintStrip = prefix == strip ? glyphs : "";
            _hintStripColumn = 0;
            _hintPathColumn = -1;   // the working directory is the standing row's alone
            _hintPathCells = 0;
            // The usage zone: the frame, the label and the tally after the prefix — when the fit kept them
            // whole. A tally the fit cut leaves the frame and whichever comes first — the label, or the tally
            // ahead of a trailing one.
            int zoneCells = restMax + TextCells.Width(frame);
            string zone = TextCells.Width(frame + unfitted) <= zoneCells || TextCells.Width(frame + labelled) < zoneCells ? frame + labelled : frame + " " + (hidden ? usage : BusyText(label, elapsed));
            RecordUsage(zone, TextCells.Width(prefix), 0, frame + unfitted, zoneCells);
            // The label's own place (2026-09-28, HintZone.Label): a label LabelZone takes (2026-10-01) stays where it stands, and its zone
            // takes the frame and the blank before it, when the fit kept it whole.
            string busyText = BusyText(label, elapsed);
            bool leading = !hidden && _labelZone(label);
            int labelWidth = TextCells.Width(busyText);
            bool labelWhole = leading && (TextCells.Width(unfitted) <= restMax || 1 + labelWidth <= restMax);
            _labelColumn = labelWhole ? TextCells.Width(prefix) : -1;
            _labelCells = labelWhole ? TextCells.Width(frame) + 1 + labelWidth : 0;
        }
        else
        {
            var laid = PlaceStanding(max);
            WriteHintText(laid, "");
            _shownHint = laid.Text;
            // Each part's zone where it was drawn whole, on either side (2026-10-13, the sides).
            ApplyHintZones(laid, max);
            // The usage zone: the tally where the screen's hint put it — nowhere under an overlay's hint, or when the exit hint
            // stands in its place (the timers too until 2026-10-13); a layout of text slots (the tests') has it found by its text.
            string usage = !OverlayOnStatus ? _usage() : "";
            if (laid.Find(HintPartKind.Usage) is null && usage.Length > 0 && laid.Parts.FirstOrDefault(part => part.Kind == HintPartKind.Text && part.Text.Contains(Spaced(usage), StringComparison.Ordinal)) is { Text.Length: > 0 } holder)
            {
                int at = holder.Text.IndexOf(Spaced(usage), StringComparison.Ordinal);
                bool drawn = holder.Whole;
                _usageColumn = drawn ? holder.Column + TextCells.Width(holder.Text[..at]) : -1;
                _usageCells = drawn ? TextCells.Width(Spaced(usage)) : 0;
            }

            _labelColumn = -1;
            _labelCells = 0;
        }

        if (_busyLabel is not null)
        {
            _trailerColumn = -1;
            _markColumn = -1;
            _unloadedColumn = -1;
            _hintKvColumn = -1;
            _hintKvCells = 0;
        }

        _inner.Write(EraseLineEnd);
    }

    /// <summary>
    /// Remembers where the usage zone landed for the hit tests (2026-09-21): <paramref name="usage"/>, the tally or the spinner with its label,
    /// <paramref name="ahead"/> cells into the row after <paramref name="offset"/> (what was written before the fitted text), or nowhere when
    /// there is none or <see cref="Fit"/> cut <paramref name="text"/> (of which it is a part) at <paramref name="cells"/> before its end — a
    /// cut part is no button. The queued part's twin until 2026-11-26, when the count went to the lower rule.
    /// </summary>
    private void RecordUsage(string usage, int offset, int ahead, string text, int cells)
    {
        int width = TextCells.Width(usage);
        bool whole = width > 0 && (TextCells.Width(text) <= cells || ahead + width < cells);
        _usageColumn = whole ? offset + ahead : -1;
        _usageCells = whole ? width : 0;
    }

    /// <summary>
    /// The toolbar (2026-09-21) on the cursor's row, at the hint row's width (the last column left
    /// empty, as every row leaves it — a full row would leave the terminal a wrap pending): the
    /// strip in the hint's style, the path dim after it; the strip as cut and the path's place
    /// remembered for <see cref="TryHitToolbar"/> — the path's column −1 when the row had no room for it.
    /// </summary>
    private void WriteToolbarRow(ToolbarParts toolbar, int width)
    {
        int cells = Math.Max(1, width - 1);
        // Terminal.app paints ⚙️ and 🛠️ over the cell after them: a space of their own keeps the strip's gaps (2026-10-06) — LayToolbar spaces it.
        var laid = LayToolbar(toolbar, cells);
        var placed = new List<ToolbarPlaced>();
        foreach (var (run, column, before) in laid.Placed(cells))
        {
            // The separators and the blanks between the groups dim, as the path's were (2026-10-13: either group may hold anything).
            _inner.Write(new RawText(before, Theme.DimText));
            int textColumn = column;
            switch (run.Kind)
            {
                case ToolbarItemKind.Glyph:
                    foreach (var (text, off) in ToolbarStripRuns(run.Text, run.Off))
                    {
                        _inner.Write(new RawText(text, off ? Theme.ToolbarOff : Theme.Hint));
                    }

                    break;
                case ToolbarItemKind.Path:
                    _inner.Write(new RawText(run.Text, Theme.DimText));
                    break;
                case ToolbarItemKind.Divider:
                    _inner.Write(new RawText(run.Text, Theme.TabSeparator));   // the tab strips' │ (later on 2026-10-13)
                    break;
                default:
                    WriteNamed(run.Text, run.Mark);
                    break;
            }

            placed.Add(new ToolbarPlaced(run.Kind, run.Text, textColumn, TextCells.Width(run.Text), run.Mark));
        }

        _inner.Write(EraseLineEnd);
        _shownToolbar = laid.Row(cells);
        _shownToolbarOff = toolbar.OffKey;
        _toolbarRuns = placed;
    }

    /// <summary>The model's name on the toolbar in the hint's style, its reasoning <paramref name="mark"/> at its end in the mark's own (later on 2026-10-12).</summary>
    private void WriteNamed(string named, string mark)
    {
        if (mark.Length == 0 || !named.EndsWith(mark, StringComparison.Ordinal))
        {
            _inner.Write(new RawText(named, Theme.Hint));
            return;
        }

        _inner.Write(new RawText(named[..^mark.Length], Theme.Hint));
        _inner.Write(new RawText(mark, Theme.TrailerMark));
    }

    /// <summary>
    /// The toolbar's strip as drawn (2026-10-03, the user's ask: a tool switch that is off sits on a dark slab, the one look
    /// that reads on a colour emoji — faint and a grey colour leave it as it was): runs of <paramref name="strip"/> in order,
    /// each glyph <paramref name="off"/> names (by its place among the glyphs, from 0) a run of its own on the slab, its
    /// variation selector with it (<see cref="TryStripGlyphAt"/>'s walk); the separators and every other glyph in the plain
    /// runs between. The cut's <c>…</c> is never on the slab. Pinned.
    /// </summary>
    public static IReadOnlyList<(string Text, bool Off)> ToolbarStripRuns(string strip, IReadOnlyList<int>? off)
    {
        ArgumentNullException.ThrowIfNull(strip);
        var runs = new List<(string Text, bool Off)>();
        if (off is null || off.Count == 0)
        {
            if (strip.Length > 0)
            {
                runs.Add((strip, false));
            }

            return runs;
        }

        int plainStart = 0;
        int glyph = 0;
        int i = 0;
        while (i < strip.Length)
        {
            TextCells.ElementWidth(strip, i, out int length);
            length = Math.Max(1, length);
            if (i + length < strip.Length && strip[i + length] is '\uFE0F' or '\uFE0E')
            {
                TextCells.ElementWidth(strip, i + length, out int selector);
                length += Math.Max(1, selector);
            }

            string element = strip.Substring(i, length);
            if (!string.IsNullOrWhiteSpace(element))
            {
                if (off.Contains(glyph) && element != "…" && !(element.Length == 1 && char.IsAscii(element[0])))   // nor the +N (2026-10-04)
                {
                    if (i > plainStart)
                    {
                        runs.Add((strip[plainStart..i], false));
                    }

                    runs.Add((element, true));
                    plainStart = i + length;
                }

                glyph++;
            }

            i += length;
        }

        if (plainStart < strip.Length)
        {
            runs.Add((strip[plainStart..], false));
        }

        return runs;
    }

    /// <summary>No toolbar drawn: nothing for the tick to compare, no zones for the hit test.</summary>
    private void ForgetToolbar()
    {
        _shownToolbar = null;
        _shownToolbarOff = "";
        _toolbarRuns = [];
    }

    /// <summary>
    /// <paramref name="text"/> in the hint style, its trailing <paramref name="mark"/> — the row
    /// ends with the mark whenever there is one (<see cref="Trail"/>) — in the mark's own.
    /// </summary>
    private void WriteTrailed(string text, string mark)
    {
        if (mark.Length == 0 || !text.EndsWith(mark, StringComparison.Ordinal))
        {
            _inner.Write(new RawText(text, Theme.Hint));
            return;
        }

        _inner.Write(new RawText(text[..^mark.Length], Theme.Hint));
        _inner.Write(new RawText(mark, Theme.TrailerMark));
    }

    /// <summary>The overlay's hint while one is open, else the screen's — scrolled too since 2026-10-01, the scroll's hint on a row of its own (<see cref="ScrolledRow"/>).</summary>
    private string StandingHint() => Spaced(OverlayOnStatus ? _overlay!.Hint : (_hintsRows == 0 ? _linkHint : null) ?? _hint());

    /// <summary>
    /// A hint's text with a space after each emoji the terminal paints over the cell after it (<see cref="TextCells.SpaceSelectorSequences"/>;
    /// Terminal.app and iTerm2, 2026-10-06, the user's report: <c>⚙️Settings · double-click to open</c> ran together), measured
    /// after, so the zones read the row as drawn. Unchanged elsewhere.
    /// </summary>
    private static string Spaced(string text) => TextCells.SpaceSelectorSequences(text, TextCells.NarrowSelectorSequences);

    /// <summary>
    /// A flow write's segments with <see cref="Spaced"/> text (later on 2026-10-06, the user's report: the transcript's <c>🛠️</c>
    /// ran into the tool's name in Terminal.app and iTerm2), before the store keeps them or the screen draws them, so a page
    /// back and a redraw show the same; control codes and pictures' segments pass as they are. The list itself where nothing is narrow.
    /// </summary>
    private static List<Segment> SpacedSegments(IEnumerable<Segment> segments)
    {
        var list = segments.ToList();
        if (!TextCells.NarrowSelectorSequences)
        {
            return list;
        }

        for (int i = 0; i < list.Count; i++)
        {
            var segment = list[i];
            if (!segment.IsControlCode && !segment.IsLineBreak && segment.Text.Contains('\uFE0F', StringComparison.Ordinal))
            {
                list[i] = new Segment(Spaced(segment.Text), segment.Style, segment.Link);
            }
        }

        return list;
    }

    /// <summary>The scroll's row (2026-10-01) on the cursor's row: <see cref="ScrolledRow"/> in the hint's style, the rest of the row erased; the text remembered for the tick.</summary>
    private void WriteScrollRow(int width)
    {
        string row = ScrollRowText(width - 1);
        _inner.Write(new RawText(row, Theme.Hint));
        _inner.Write(EraseLineEnd);
        _shownScroll = row;
    }

    /// <summary><see cref="RedrawHint"/> for the scroll's row (2026-10-01): its row again, in place, over the upper rule; nothing while none is drawn.</summary>
    private void RedrawScrollRow()
    {
        if (!_drawn || _batch > 0 || _modal > 0 || _scrollRows == 0)
        {
            return;
        }

        RedrawRow(-ScrollRowAboveCursor, () => WriteScrollRow(Width));
    }

    /// <summary>The count on the scroll's row is not the drawn one (a reply streaming on below, a write stored while scrolled).</summary>
    private bool ScrollRowChanged() => _scrollRows > 0 && !string.Equals(ScrollRowText(Width - 1), _shownScroll, StringComparison.Ordinal);

    /// <summary>
    /// The scroll's row: <see cref="ScrolledRow"/>, or under a find with nothing below (2026-10-07: a find holds the store's last
    /// window, where the row read "0 rows below") <see cref="FindAtTheEnd"/>, centered the same way.
    /// </summary>
    private string ScrollRowText(int cells)
    {
        int below = RowsBelowLocked();
        if (_find is null || below > 0)
        {
            var (message, messages) = MessageAtLocked();
            return ScrolledRow(below, cells, FreshRowsLocked(), message, messages);
        }

        string end = Fit(FindAtTheEnd, Math.Max(1, cells));
        return new string(' ', (Math.Max(1, cells) - TextCells.Width(end)) / 2) + end;
    }

    /// <summary>The scroll's row under a find at the transcript's last window (2026-10-07). Pinned.</summary>
    public const string FindAtTheEnd = "the end of the transcript";

    /// <summary>What a part of the laid hint row is (2026-10-13): a slot's kind, or the busy row's spinner with its label.</summary>
    private enum HintPartKind
    {
        Strip,
        Usage,
        Model,
        Path,
        Text,
        Spinner,
        Kv,   // 2026-12-05: the KV cache item, never cut
    }

    /// <summary>A part of the hint row before it is placed (2026-10-13): its text — the model's name, its <paramref name="Mark"/> apart until it is fitted.</summary>
    /// <remarks><paramref name="Keys"/> (2026-12-20): an open pane's keys, which give way a piece at a time (<see cref="MenuFilter.Fitted"/>), never cut at their end.</remarks>
    private readonly record struct HintPart(HintPartKind Kind, string Text, string Mark = "", bool Keys = false);

    /// <summary>A part where it was placed (2026-10-13): its first column and cells, its char index in the row's text, whether it was drawn whole, whether it ends the row.</summary>
    private readonly record struct HintPlacedPart(HintPartKind Kind, string Text, int Column, int Cells, int Index, bool Whole, bool Last, string Mark);

    /// <summary>The hint row laid out (2026-10-13): its text and its parts where they stand.</summary>
    private readonly record struct HintRowLaid(string Text, IReadOnlyList<HintPlacedPart> Parts)
    {
        /// <summary>The first part of <paramref name="kind"/>, or null.</summary>
        public HintPlacedPart? Find(HintPartKind kind)
        {
            foreach (var part in Parts)
            {
                if (part.Kind == kind)
                {
                    return part;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// The standing row's parts in their two groups (2026-10-12, Hint bar's order; the sides since 2026-10-13, the user's ask): each slot of
    /// <see cref="HintLayout"/> in its order, on the side it is pinned to (<see cref="HintSlot.Right"/>); the model at the right edge,
    /// ahead of anything else there, while no slot names it. Under an overlay or with no layout the strip and the hint,
    /// the model at the right, as the row always was.
    /// </summary>
    private (List<HintPart> Left, List<HintPart> Right) StandingParts()
    {
        string strip = _strip();
        var model = new HintPart(HintPartKind.Model, _trailer(), _trailerMark());
        var kv = new HintPart(HintPartKind.Kv, _statusKv());   // empty off the embedded server, and left out (2026-12-05)
        if (OverlayOnStatus || _hintLayout is not { } layout)
        {
            return ([new(HintPartKind.Strip, strip), new(HintPartKind.Text, StandingHint(), Keys: OverlayOnStatus)], [kv, model]);
        }

        var left = new List<HintPart>();
        var right = new List<HintPart>();
        bool modelSlot = false;
        foreach (var slot in layout())
        {
            if (slot.Kind == HintSlotKind.Spinner)
            {
                continue;   // the busy row's alone (later on 2026-10-13)
            }

            modelSlot |= slot.Kind == HintSlotKind.Model;
            var part = slot.Kind switch
            {
                HintSlotKind.Strip => new HintPart(HintPartKind.Strip, strip),
                HintSlotKind.Model => model,
                HintSlotKind.Kv => kv,
                HintSlotKind.Path => new HintPart(HintPartKind.Path, slot.Text ?? ""),
                HintSlotKind.Usage => new HintPart(HintPartKind.Usage, Spaced(slot.Text ?? "")),
                _ => new HintPart(HintPartKind.Text, Spaced(slot.Text ?? "")),
            };
            (slot.Right ? right : left).Add(part);
        }

        if (!modelSlot)
        {
            right.Insert(0, model);
        }

        return (left, right);
    }

    /// <summary>The standing row in <paramref name="max"/> cells (<see cref="LayParts"/> over <see cref="StandingParts"/>).</summary>
    private HintRowLaid PlaceStanding(int max)
    {
        var (left, right) = StandingParts();
        return LayParts(left, right, max);
    }

    /// <summary>
    /// The busy row's parts in their two groups (2026-10-13, the user's pick: the busy row follows the sides): each slot of
    /// <paramref name="layout"/> the busy row draws (the strip, the tally, the model, the working directory) on its side
    /// in its order. The spinner's frame and its label (none for a label <see cref="HideLabel"/> takes, 2026-11-27) stand where the
    /// <see cref="HintSlotKind.Spinner"/> slot does (later that day, the user's ask: the
    /// spinner a section of its own, movable), the way out (the overlay's keys or the stop hint) right after them (the user's pick); a
    /// layout without that slot has them lead the left, as before. The two groups alone since 2026-11-27 (the last-3 review's #44): the label
    /// after the tally went that day, and with it the parts its zone needed.
    /// </summary>
    private (List<HintPart> Left, List<HintPart> Right) BusyParts(string label, Func<IReadOnlyList<HintSlot>> layout, string frame)
    {
        string usage = !OverlayOnStatus ? _busyUsage() : "";
        var elapsed = _time.GetElapsedTime(_busySince);
        TimeSpan? step = _stageSince != _busySince && _stepClockShown() ? _time.GetElapsedTime(_stageSince) : null;
        string busyText = _hideLabel(label) ? "" : BusyText(label, elapsed, step);
        string unit = busyText.Length == 0 ? frame : frame + " " + busyText;
        var spinner = new HintPart(HintPartKind.Spinner, unit);
        // An open pane's keys while the Hints bar has no row; the stop hint otherwise (2026-10-14: the keys are the bar's).
        var hint = new HintPart(HintPartKind.Text, Spaced((OverlayOnStatus ? _overlay!.Hint : null) ?? (_stopHintShown() ? StopHint : "")), Keys: OverlayOnStatus);
        var left = new List<HintPart>();
        var right = new List<HintPart>();
        var model = new HintPart(HintPartKind.Model, _trailer(), _trailerMark());
        bool modelSlot = false;
        bool spinnerSlot = false;
        foreach (var slot in layout())
        {
            modelSlot |= slot.Kind == HintSlotKind.Model;
            if (slot.Kind == HintSlotKind.Spinner && !spinnerSlot)
            {
                spinnerSlot = true;
                (slot.Right ? right : left).AddRange([spinner, hint]);
                continue;
            }

            HintPart? part = slot.Kind switch
            {
                HintSlotKind.Strip => new HintPart(HintPartKind.Strip, _strip()),
                HintSlotKind.Usage => new HintPart(HintPartKind.Usage, usage),
                HintSlotKind.Model => model,
                HintSlotKind.Kv => new HintPart(HintPartKind.Kv, _statusKv()),   // under a reply too (2026-12-05)
                HintSlotKind.Path => new HintPart(HintPartKind.Path, slot.Text ?? ""),
                _ => null,
            };
            if (part is { } shown)
            {
                (slot.Right ? right : left).Add(shown);
            }
        }

        if (!modelSlot)
        {
            right.Insert(0, model);
        }

        if (!spinnerSlot)
        {
            left.InsertRange(0, [spinner, hint]);
        }

        return (left, right);
    }

    /// <summary>
    /// The busy row with a layout (2026-10-13, the user's pick: it follows the sides): <see cref="BusyParts"/> laid as the standing row is,
    /// the frame in the spinner's style; the strip answers where it was drawn whole (the queued part too until 2026-11-26), the spinner and its label are
    /// the usage zone (or the label's, <see cref="HintZone.Label"/>), the tally apart from them a usage zone of its own; the model and the
    /// working directory are no buttons under a reply.
    /// </summary>
    private void WriteBusySided(string label, Func<IReadOnlyList<HintSlot>> layout, int max, string mark)
    {
        string frame = Theme.SpinnerFrames[_frame % Theme.SpinnerFrames.Length];
        var (left, right) = BusyParts(label, layout, frame);
        var laid = LayParts(left, right, max);
        WriteHintText(laid, frame);
        _shownHint = laid.Text;
        ApplyHintZones(laid, max);
        _hintPathColumn = -1;   // no button under a reply, as the tool bar's path
        _hintPathCells = 0;
        _usageColumn = -1;
        _usageCells = 0;
        _labelColumn = -1;
        _labelCells = 0;
        if (laid.Find(HintPartKind.Spinner) is { Whole: true } spinner)
        {
            _usageColumn = spinner.Column;
            _usageCells = spinner.Cells;
            if (!_hideLabel(label) && _labelZone(label))
            {
                _labelColumn = spinner.Column;
                _labelCells = spinner.Cells;
            }
        }

        if (laid.Find(HintPartKind.Usage) is { Whole: true } tally)
        {
            _tallyColumn = tally.Column;
            _tallyCells = tally.Cells;
        }
    }

    /// <summary>The strip, the model and its mark and the working directory's zones where <paramref name="laid"/> drew them whole (2026-10-13: on either side).</summary>
    private void ApplyHintZones(HintRowLaid laid, int max)
    {
        var strip = laid.Find(HintPartKind.Strip);
        _hintStrip = strip is { Whole: true } s ? s.Text : "";
        _hintStripColumn = strip?.Column ?? 0;
        var tally = laid.Find(HintPartKind.Usage);
        _usageColumn = tally is { Whole: true } u ? u.Column : -1;
        _usageCells = tally is { Whole: true } ? tally.Value.Cells : 0;
        _trailerColumn = -1;
        _trailerEnd = int.MaxValue;
        _markColumn = -1;
        _unloadedColumn = -1;
        _hintKvColumn = -1;
        _hintKvCells = 0;
        _markEnd = int.MaxValue;
        if (laid.Find(HintPartKind.Model) is { Whole: true } model)
        {
            // The last part runs to the edge (the row's last cell is never drawn), as the trailer always did.
            _trailerColumn = model.Column;
            _trailerEnd = model.Last ? int.MaxValue : model.Column + model.Cells;
            if (model.Mark.Length > 0 && model.Text.EndsWith(model.Mark, StringComparison.Ordinal))
            {
                _markColumn = model.Column + model.Cells - TextCells.Width(model.Mark);
                _unloadedColumn = UnloadedColumnOf(model.Mark, model.Column + model.Cells);
                _markEnd = _trailerEnd;
            }
        }

        if (laid.Find(HintPartKind.Kv) is { Whole: true } kv)
        {
            _hintKvColumn = kv.Column;   // the KV cache item's own cells (2026-12-05)
            _hintKvCells = kv.Cells;
        }

        var path = laid.Find(HintPartKind.Path);
        _hintPathColumn = path is { Whole: true } pa ? pa.Column : -1;
        _hintPathCells = path is { Whole: true } ? (path.Value.Last ? Math.Max(path.Value.Cells, max - path.Value.Column) : path.Value.Cells) : 0;
    }

    /// <summary>
    /// <paramref name="laid"/>'s text in the hint style (2026-10-13): <paramref name="frame"/> at the spinner's start in the spinner's
    /// style, the model's reasoning mark in the mark's own, wherever they stand.
    /// </summary>
    private void WriteHintText(HintRowLaid laid, string frame)
    {
        string text = laid.Text;
        var spans = new List<(int Index, int Length, Style Style)>();
        foreach (var part in laid.Parts)
        {
            if (part.Kind == HintPartKind.Spinner && frame.Length > 0 && Holds(part.Index, frame))
            {
                spans.Add((part.Index, frame.Length, Theme.SpinnerStyle));
            }
            else if (part.Kind is HintPartKind.Model or HintPartKind.Path && part.Mark.Length > 0 && part.Text.EndsWith(part.Mark, StringComparison.Ordinal)
                && Holds(part.Index + part.Text.Length - part.Mark.Length, part.Mark))   // the path's isolation mark too (2026-12-03)
            {
                spans.Add((part.Index + part.Text.Length - part.Mark.Length, part.Mark.Length, Theme.TrailerMark));
            }
        }

        int at = 0;
        foreach (var (index, length, style) in spans.OrderBy(s => s.Index))
        {
            if (index < at)
            {
                continue;
            }

            if (index > at)
            {
                _inner.Write(new RawText(text[at..index], Theme.Hint));
            }

            _inner.Write(new RawText(text.Substring(index, length), style));
            at = index + length;
        }

        if (at < text.Length)
        {
            _inner.Write(new RawText(text[at..], Theme.Hint));
        }

        bool Holds(int index, string what) =>
            index >= 0 && index + what.Length <= text.Length && string.CompareOrdinal(text, index, what, 0, what.Length) == 0;
    }

    /// <summary>
    /// The hint row's two groups in <paramref name="max"/> cells (later on 2026-10-12; the sides since 2026-10-13, the user's ask): the left
    /// group from column 0 and the right ending on the last cell, <see cref="HintSeparator"/> between the parts of a group and
    /// <see cref="TrailerGap"/> at least between the groups. What gives way when the row is too narrow, in the user's order: the model's
    /// name and the working directory first, wherever they are pinned — the name (its mark never cut) fitted to what all but the path
    /// leaves, half the row at most at the right as ever (<see cref="Trail"/>), then the path to what is left, each cut to eight cells
    /// and then gone (<see cref="FitName"/>, <see cref="FitPath"/>); then the right group from its inner end (whole parts go, the first kept
    /// one maybe cut from the front, no button then); then the left group from its end (<see cref="Fit"/>). Pure.
    /// </summary>
    private static HintRowLaid LayParts(List<HintPart> leftParts, List<HintPart> rightParts, int max)
    {
        var left = leftParts.Where(Present).ToList();
        var right = rightParts.Where(Present).ToList();
        bool nameRight = right.Any(part => part.Kind == HintPartKind.Model);
        FitText(HintPartKind.Model, (part, room) => FitTrailer(part.Text, part.Mark, nameRight ? Math.Min(max / 2, room) : room), withoutPath: true);
        FitText(HintPartKind.Path, (part, room) => FitPath(part.Text, room), withoutPath: false);

        bool cutFirst = false;
        bool spinnerRight = right.Any(part => part.Kind == HintPartKind.Spinner);
        if (spinnerRight)
        {
            // The spinner kept last (later on 2026-10-13, the user's pick): the right group's other parts go first from its inner
            // end, then the left gives way (below, as Fit cuts it); the spinner itself is cut from its end only when it alone is too wide.
            // A pane's keys beside it give way a piece at a time before a part goes (2026-12-20), and go last.
            while (right.Count > 1 && Measure(withoutPath: false) > max && !FitKeys(right, max - Measure(withoutPath: false)))
            {
                int inner = right.FindIndex(part => part.Kind != HintPartKind.Spinner && !part.Keys);
                right.RemoveAt(inner >= 0 ? inner : right[0].Kind == HintPartKind.Spinner ? 1 : 0);
            }

            if (TextCells.Width(JoinParts(right)) > max)
            {
                var only = right.Single(part => part.Kind == HintPartKind.Spinner);
                right = [only with { Text = Fit(only.Text, max) }];
                left.Clear();
                cutFirst = true;
            }
        }

        string leftText = JoinParts(left);
        if (right.Count > 0 && !spinnerRight)
        {
            int room = max - TextCells.Width(leftText) - (left.Count == 0 ? 0 : TrailerGap);
            right = room < 1 ? [] : FitRightParts(right, room, out cutFirst);
        }

        string rightText = JoinParts(right);
        int leftCells = right.Count == 0 ? max : max - TextCells.Width(rightText) - (left.Count == 0 ? 0 : TrailerGap);
        if (left.FindIndex(part => part.Kind == HintPartKind.Spinner) is var at0 and > 0 && TextCells.Width(JoinParts(left.Take(at0 + 1))) >= leftCells)
        {
            // A spinner pinned late in the left group (later on 2026-10-13) is kept last there too: the cut, from the end, would reach
            // it, so the parts after it go whole, then those before it from the nearest, until it ends within the room.
            int spinnerAt = at0;
            left.RemoveRange(spinnerAt + 1, left.Count - spinnerAt - 1);
            while (spinnerAt > 0 && TextCells.Width(JoinParts(left)) > leftCells)
            {
                left.RemoveAt(--spinnerAt);
            }

            leftText = JoinParts(left);
        }

        if (left.FindIndex(part => part.Kind == HintPartKind.Kv) is var kvAt and >= 0 && TextCells.Width(JoinParts(left.Take(kvAt + 1))) > leftCells)
        {
            // A KV item pinned left (2026-12-05, review #11) goes whole, never cut mid-word ("8-bi"), as the right group keeps it: the list and
            // the text agree again, since the placed parts below walk the list for the click zones.
            left.RemoveAt(kvAt);
            leftText = JoinParts(left);
        }

        if (TextCells.Width(leftText) > leftCells && FitKeys(left, leftCells - TextCells.Width(leftText)))
        {
            leftText = JoinParts(left);
        }

        string fitted = Fit(leftText, Math.Max(0, leftCells));
        string text = rightText.Length == 0 ? fitted : fitted + new string(' ', Math.Max(0, max - TextCells.Width(fitted) - TextCells.Width(rightText))) + rightText;

        var placed = new List<HintPlacedPart>(left.Count + right.Count);
        int ahead = 0;
        int index = 0;
        for (int i = 0; i < left.Count; i++)
        {
            if (i > 0)
            {
                ahead += TextCells.Width(HintSeparator);
                index += HintSeparator.Length;
            }

            var part = left[i];
            int cells = TextCells.Width(part.Text);
            placed.Add(new HintPlacedPart(part.Kind, part.Text, ahead, cells, index, Whole(ahead, part.Text, leftText, leftCells), right.Count == 0 && i == left.Count - 1, part.Mark));
            ahead += cells;
            index += part.Text.Length;
        }

        int column = max - TextCells.Width(rightText);
        int at = text.Length - rightText.Length;
        for (int i = 0; i < right.Count; i++)
        {
            if (i > 0)
            {
                column += TextCells.Width(HintSeparator);
                at += HintSeparator.Length;
            }

            var part = right[i];
            int cells = TextCells.Width(part.Text);
            placed.Add(new HintPlacedPart(part.Kind, part.Text, column, cells, at, !(i == 0 && cutFirst), i == right.Count - 1, part.Mark));
            column += cells;
            at += part.Text.Length;
        }

        return new HintRowLaid(text, placed);

        static bool Present(HintPart part) => part.Text.Length > 0 || (part.Kind == HintPartKind.Model && part.Mark.Length > 0);

        // The pane's keys in a group made shorter by the cells the row lacks (2026-12-20, `over` negative); false with none there, or no room for Esc.
        static bool FitKeys(List<HintPart> group, int over)
        {
            int i = group.FindIndex(part => part.Keys);
            if (i < 0)
            {
                return false;
            }

            int room = TextCells.Width(group[i].Text) + over;
            string shown = room > 0 ? MenuFilter.Fitted(group[i].Text, room) : "";
            if (shown.Length == 0 || TextCells.Width(shown) > room)
            {
                return false;
            }

            group[i] = group[i] with { Text = shown };
            return true;
        }

        // A text part fitted to the room the rest of the row leaves it (a stand-in of one cell measures where it goes); gone when empty.
        void FitText(HintPartKind kind, Func<HintPart, int, string> fit, bool withoutPath)
        {
            foreach (var group in new[] { left, right })
            {
                int i = group.FindIndex(part => part.Kind == kind);
                if (i < 0)
                {
                    continue;
                }

                var part = group[i];
                group[i] = part with { Text = "x" };
                int rest = Measure(withoutPath) - 1;
                string shown = fit(part, max - rest);
                if (shown.Length == 0)
                {
                    group.RemoveAt(i);
                }
                else
                {
                    group[i] = part with { Text = shown };
                }
            }
        }

        int Measure(bool withoutPath)
        {
            var l = withoutPath ? left.Where(part => part.Kind != HintPartKind.Path).ToList() : left;
            var r = withoutPath ? right.Where(part => part.Kind != HintPartKind.Path).ToList() : right;
            return TextCells.Width(JoinParts(l)) + TextCells.Width(JoinParts(r)) + (l.Count > 0 && r.Count > 0 ? TrailerGap : 0);
        }
    }

    private static string JoinParts(IEnumerable<HintPart> parts) => string.Join(HintSeparator, parts.Select(part => part.Text));

    /// <summary>
    /// The right group in <paramref name="room"/> cells (2026-10-13): whole parts kept from its outer (right) end; the first that does not
    /// fit is cut from the front (a path as <see cref="FitPath"/> cuts it, the model gone) — <paramref name="cutFirst"/> — and everything before it goes.
    /// </summary>
    private static List<HintPart> FitRightParts(List<HintPart> parts, int room, out bool cutFirst)
    {
        cutFirst = false;
        if (TextCells.Width(JoinParts(parts)) <= room)
        {
            return parts;
        }

        var kept = new List<HintPart>();
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            var candidate = new List<HintPart> { parts[i] };
            candidate.AddRange(kept);
            if (TextCells.Width(JoinParts(candidate)) <= room)
            {
                kept = candidate;
                continue;
            }

            int left = room - (kept.Count == 0 ? 0 : TextCells.Width(JoinParts(kept)) + TextCells.Width(HintSeparator));
            string cut = left < 1 ? "" : parts[i].Kind switch
            {
                HintPartKind.Path => FitPath(parts[i].Text, left),
                HintPartKind.Model => "",
                HintPartKind.Kv => "",   // whole or gone, never cut to "bit" (2026-12-05)
                _ => FitTail(parts[i].Text, left),
            };
            if (cut.Length > 0)
            {
                kept.Insert(0, parts[i] with { Text = cut });
                cutFirst = true;
            }

            break;
        }

        return kept;
    }

    /// <summary>
    /// The model's name and its <paramref name="mark"/> in <paramref name="room"/> cells (2026-10-13, <see cref="Trail"/>'s fit with its room
    /// given): the name as <see cref="FitName"/> fits it ahead of the mark, which is never cut; the mark alone with no name, where it fits.
    /// </summary>
    private static string FitTrailer(string trailer, string mark, int room)
    {
        if (trailer.Length == 0)
        {
            return TextCells.Width(mark) <= room ? mark : "";
        }

        int markCells = mark.Length == 0 ? 0 : TextCells.Width(mark) + MarkSeparator.Length;
        string name = FitName(trailer, room - markCells);
        return name.Length == 0 ? "" : TrailerText(name, mark);
    }

    /// <summary>Whether <paramref name="text"/>, <paramref name="ahead"/> cells into <paramref name="row"/>, is whole once the row is cut to <paramref name="cells"/> (<see cref="RecordUsage"/>'s rule).</summary>
    private static bool Whole(int ahead, string text, string row, int cells) =>
        ahead >= 0 && (TextCells.Width(row) <= cells || ahead + TextCells.Width(text) < cells);

    /// <summary>
    /// The hint row again, in place: down from the cursor's row over the rows under it and the
    /// lower rule, and back — to the cell on the input row when one is shown, else to the overlay's
    /// first row with the cursor left hidden (a menu lists voices under its own spinner).
    /// </summary>
    private void RedrawHint()
    {
        if (!_drawn || _batch > 0 || _modal > 0)
        {
            return;
        }

        RedrawRow(HintRowBelowCursor, WriteHintRow);
    }

    /// <summary><see cref="RedrawHint"/> for the Hints bar (2026-10-14): its row again, in place; nothing while none is drawn.</summary>
    private void RedrawHints()
    {
        if (!_drawn || _batch > 0 || _modal > 0 || _hintsRows == 0)
        {
            return;
        }

        RedrawRow(HintsRowBelowCursor, WriteHintsRow);
    }

    /// <summary>
    /// The Hints bar after its text may have changed (2026-10-14), under the gate: the whole pane again when its row comes or goes
    /// (true), else its row again in place when the text moved. Nothing while lifted, batched or modal: the draw that ends them reads it.
    /// </summary>
    private bool RefreshHintsLocked()
    {
        if (!_drawn || _batch > 0 || _modal > 0)
        {
            return false;
        }

        if (HintsRowsFor(Height) != _hintsRows)
        {
            Redraw();
            return true;
        }

        // A collapse due with the row still wanted (a turn's end with the keys back) is spent here: the natural moment passed,
        // and a flag left standing would take the row at some later, unnatural one — when the hint goes mid-typing.
        _hintsCollapseDue = false;
        if (HintsChanged())
        {
            RedrawHints();
        }

        return false;
    }

    /// <summary>
    /// The Hints bar's row (2026-10-14, the user's picks: one hint, the ladder's, plain and dim, cut at the edge; the kill switch's
    /// alert in the warning's style): blank while the row is held with nothing to say. The text remembered for the tick.
    /// </summary>
    private void WriteHintsRow()
    {
        string? text = HintsText();
        string shown = Fit(Spaced(text ?? ""), Math.Max(1, Width - 1));
        bool alert = text is not null && _alertHint is not null && !_alertFlash && string.Equals(text, _alertHint, StringComparison.Ordinal);
        _inner.Write(new RawText(shown, alert ? Theme.WarnText : Theme.Hint));
        _inner.Write(EraseLineEnd);
        _shownHints = shown;
        if (text is not null)
        {
            _hintsQuietSince = 0;   // a hint: no quiet to count
        }
    }

    /// <summary><see cref="RedrawHint"/> for the toolbar (2026-09-21): its row again, in place, one under the hint row; nothing while none is drawn.</summary>
    private void RedrawToolbar()
    {
        if (!_drawn || _batch > 0 || _modal > 0 || _toolbarRows == 0 || _toolbar() is not { } toolbar)
        {
            return;
        }

        RedrawRow(ToolbarRowBelowCursor, () => WriteToolbarRow(toolbar, Width));
    }

    /// <summary><see cref="RedrawHint"/> for the performance bar (2026-09-29): its row again, in place, the pane's last; nothing while none is drawn.</summary>
    private void RedrawPerf()
    {
        if (!_drawn || _batch > 0 || _modal > 0 || _perfRows == 0 || _perf(Math.Max(1, Width - 1)) is not { } row)
        {
            return;
        }

        RedrawRow(PerfRowBelowCursor, () => WritePerfRow(row));
    }

    /// <summary><see cref="RedrawHint"/> for the home bar (2026-10-12): its row again, in place, the pane's last; nothing while none is drawn.</summary>
    private void RedrawHome()
    {
        if (!_drawn || _batch > 0 || _modal > 0 || _homeRows == 0 || _home(Math.Max(1, Width - 1)) is not { } row)
        {
            return;
        }

        RedrawRow(HomeRowBelowCursor, () => WriteHomeRow(row));
    }

    /// <summary>The home bar's row on the cursor's row: its runs in their styles, the rest of the row erased; the key and the spans remembered for the tick and the clicks.</summary>
    private void WriteHomeRow(UI.HomeRow row)
    {
        foreach (var segment in row.Segments)
        {
            _inner.Write(new RawText(segment.Text, segment.Style));
        }

        _inner.Write(EraseLineEnd);
        _shownHome = row.Key;
        _homeSpans = row.Spans;
    }

    /// <summary>The performance bar's row on the cursor's row: its runs in their styles, the rest of the row erased; the text remembered for the tick.</summary>
    private void WritePerfRow(UI.PerfRow row)
    {
        foreach (var segment in row.Segments)
        {
            _inner.Write(new RawText(segment.Text, segment.Style));
        }

        _inner.Write(EraseLineEnd);
        _shownPerf = row.Text;
    }

    /// <summary>The row <paramref name="down"/> rows under the cursor's (over it when negative: the scroll's row, 2026-10-01) written again by <paramref name="write"/>, the cursor back where it was.</summary>
    private void RedrawRow(int down, Action write)
    {
        // One frame (2026-09-29): the cursor's hide, the trip down and back and the row itself.
        BeginSync();
        try
        {
            _inner.Cursor.Show(false);
            _inner.Cursor.Move(down < 0 ? CursorDirection.Up : CursorDirection.Down, Math.Abs(down));
            ColumnZero();
            write();
            _inner.Cursor.Move(down < 0 ? CursorDirection.Down : CursorDirection.Up, Math.Abs(down));
            ColumnZero();
            if (_drawnOverlay && !_drawnInput)
            {
                return;
            }

            _inner.Cursor.Move(CursorDirection.Right, TextCells.Width(InputLine.PromptGlyph) + _cursorCell);
            _inner.Cursor.Show(true);
        }
        finally
        {
            EndSync();
        }
    }

    private void OnTick()
    {
        TickOnce();
        bool? hover;
        lock (_gate)
        {
            hover = HoverChangeLocked();
        }

        AskHover(hover);
    }

    /// <summary>
    /// Whether the reader should be asked for the mouse's moves (2026-11-01, one owner of the switch): while the companion stands, the
    /// store holds a link or an overlay has targets (2026-11-07), never after the pane's end. The new value when it differs from the last one asked, else null. Under the lock;
    /// the caller asks after leaving it (<see cref="AskHover"/>), as the reader on a Mac writes under its own lock.
    /// </summary>
    private bool? HoverChangeLocked()
    {
        bool wanted = !_disposed && Enabled && (_companion is not null || _store.AnyLinks || _overlay?.Aim is { Targets.Count: > 0 });
        if (wanted == _hoverAsked)
        {
            return null;
        }

        _hoverAsked = wanted;
        if (wanted)
        {
            // Asked for afresh (2026-11-07, the code review): focus taken as here, since a terminal may not report focus coming back while reporting
            // was off, and a lost-focus left from then would keep the slab hidden for good.
            Volatile.Write(ref _focusLost, 0);
        }

        return wanted;
    }

    /// <summary>The reader asked for hover or told to stop, when <paramref name="change"/> says so. Outside the lock.</summary>
    private void AskHover(bool? change)
    {
        if (change is bool on)
        {
            Hover?.Invoke(on);
        }
    }

    /// <summary>
    /// The hover hint worked out for the tick (2026-11-01, clickable links and paths): the link under the pointer's last cell handed to
    /// <see cref="LinkHint"/>, looked up again only when the pointer, the store's rows, the scroll, the layout, the size or the flow's
    /// end moved. Null under a reply or an overlay (neither shows it), with no link stored, before any move, or off a link. Under the lock.
    /// </summary>
    private void LinkHintLocked()
    {
        if (!_hoverAsked || _linkHintMaker is not { } maker || _busyLabel is not null || _overlay is not null
            || Volatile.Read(ref _pointerMoves) == 0 || !_store.AnyLinks)
        {
            _linkLookedUp = null;
            _linkHint = null;
            return;
        }

        long at = Volatile.Read(ref _pointerAt);
        var inputs = (at, _store.Rows(Width).Count, _top, _layoutVersion, Width, Height, _row, _col, _drawnScrolled);
        if (inputs == _linkLookedUp)
        {
            return;   // nothing moved: the hint stands
        }

        _linkLookedUp = inputs;
        int windowTop = _geometry?.WindowTop() ?? 0;
        _linkHint = StoreRowAtScreen((int)(uint)at - windowTop) is int row && LinkAtLocked(row, (int)(at >> 32)) is { } target
            ? maker(target)
            : null;
    }

    private void TickOnce()
    {
        TickLockedOnce();
        if (Interlocked.Exchange(ref _overlayResized, 0) == 1)
        {
            OverlayResized?.Invoke();   // outside the lock: the reader lays its pane out on its own task (2026-11-02, review P7-3)
        }

        if (SizeSettled())
        {
            WindowSettled?.Invoke();
        }
    }

    /// <summary>
    /// Told once the window changed size and has held the new one for a tick (2026-12-26, the user's ask: the welcome splash fitted again
    /// on a resize), so a drag is one call, not one per step; while an overlay, a batch or a prompt holds the pane it waits for a later
    /// tick. Outside the lock; must not block.
    /// </summary>
    public Action? WindowSettled { get; set; }

    // The window's size as the last tick saw it, and a change of it WindowSettled was not told of yet (2026-12-26).
    private int _seenWidth;
    private int _seenHeight;
    private bool _sizeMoved;

    /// <summary>
    /// Whether <see cref="WindowSettled"/> is due now, taken. By the sizes this tick and the last saw, not the resize branch of
    /// <see cref="TickLockedOnce"/>: a draw ahead of the tick can take the resize (<see cref="MarkBuilt"/>), and that branch never runs.
    /// </summary>
    private bool SizeSettled()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }

            int w = Width;
            int h = Height;
            if (w != _seenWidth || h != _seenHeight)
            {
                _seenWidth = w;
                _seenHeight = h;
                _sizeMoved = true;
                return false;
            }

            if (!_sizeMoved || !_drawn || _batch > 0 || _modal > 0 || _overlay is not null)
            {
                return false;
            }

            _sizeMoved = false;
            return true;
        }
    }

    /// <summary>
    /// Told after the tick rebuilt the screen at a new size with an overlay open (2026-11-02, review P7-3): the screen posts
    /// <see cref="InputEvent.Resize"/> to the pane's reader (<see cref="KeySource.Post"/>), so the overlay lays itself out at the new size
    /// with no key. Outside the lock.
    /// </summary>
    public Action? OverlayResized { get; set; }

    /// <summary>
    /// Run on each tick while the pane is drawn and not batched or modal (2026-12-07, <c>Sessions › Tab title</c>): the screen sets the terminal
    /// tab's title again when its text moved (a rename, the model's title, a botchat's cast). Under the pane's lock; must not block.
    /// </summary>
    public Action? TitleSync { get; set; }

    // Set by the tick's resize with an overlay open, taken by TickOnce once it left the lock.
    private int _overlayResized;

    private void TickLockedOnce()
    {
        lock (_gate)
        {
            CloseLeakedFrames();
            if (_disposed || !_drawn || _batch > 0 || _modal > 0)
            {
                return;
            }

            if (_alertHint is not null && _time.GetUtcNow().UtcTicks >= _alertUntil)
            {
                // An alert that has lapsed (2026-10-01): the row is its own again; the branches below may draw over it.
                _alertHint = null;
                _alertUntil = 0;
                RedrawHint();
            }

            // The address under the pointer (2026-11-01): worked out before the branches, so whichever draws the bars draws it.
            LinkHintLocked();

            // The terminal tab's title follows the session's name (2026-12-07, Sessions › Tab title): asked here, inside the pane's lock, so a
            // title written as an escape never lands between two writes of a frame.
            TitleSync?.Invoke();

            int w = Width;
            int h = Height;
            if (w != _builtWidth || h != _builtHeight || w != _lastWidth || h != _lastHeight)
            {
                // The alternate buffer is not reflowed: the screen is rebuilt from the store — the
                // window again, or the flow's tail — from the top row (a move past it stops there).
                // Against the built size, not the last draw's (2026-10-29): a draw at the new size before
                // this tick must not hide the change. The climb still starts from where that draw put the pane.
                // Against the last draw's too (the resize review): A built, a draw at B, back at A — that draw left B's rows.
                DiagnosticLog.Debug(Category, ResizedLogLine(_builtWidth, _builtHeight, w, h));
                BeginSync();
                Lift(erase: false);   // erased once, below, from the top row (2026-11-02, review P8-7: the lift erased too)
                _inner.Cursor.Move(CursorDirection.Up, Math.Max(h, _lastHeight));
                ColumnZero();
                _inner.Write(EraseDown);
                _blank = true;
                _row = 0;
                _col = 0;
                _lineFull = false;
                MarkBuilt(w, h);
                HideHoverLocked();   // the old size's target is on another row now (2026-11-07, the code review); the next move finds it again
                Draw();
                EndSync();
                if (_overlay is not null)
                {
                    Volatile.Write(ref _overlayResized, 1);
                }

                return;
            }

            // The pointer on another row (2026-11-07): those rows again, in place.
            TrackHoverLocked();

            if (!ReferenceEquals(Theme.Current, _seenPalette))
            {
                // Another palette (2026-10-29, the resize review): the containers written under it, wrapped meanwhile, may render again.
                if (_seenPalette is not null && !Theme.Current.Equals(_seenPalette))
                {
                    _store.MarkPending();
                }

                _seenPalette = Theme.Current;
            }

            if (_store.Pending)
            {
                // The writes a re-layout left wrapped for want of time, rendered now the size holds (2026-10-29, the resize review): the
                // window drawn again only when one is in it (2026-11-02, review P7-7, OnRelaid's judgment).
                _store.RenderPending();
            }

            if (_windowStale)
            {
                // The window stale (2026-11-02, review P7-4: a write laid out at another width while scrolled, then back, moved the top
                // with nothing drawn, and clicks hit a row off): drawn again, ahead of a growing reply's branch, which returns on every
                // tick it grows. The draw takes the live block with it.
                BeginSync();
                Lift();
                Draw();
                EndSync();
                return;
            }

            if (_liveDirty)
            {
                if (_busyLabel is not null)
                {
                    _frame++;
                }

                if (_drawnScrolled)
                {
                    // Scrolled: the block is not drawn; its rows count on the scroll's row (the busy row's frame moves on its own).
                    RemeasureLiveLocked();
                    _liveDirty = false;
                    RedrawScrollRow();
                    if (_busyLabel is not null)
                    {
                        RedrawHint();
                    }

                    if (OnlyLowerRuleChanged())
                    {
                        RedrawLowerRule();   // the pictures' clock goes on while the user reads back (2026-11-27)
                    }

                    return;
                }

                // The reply grew since the last layout: the whole pane again, the spinner's frame with
                // it — painted over the old frame, never erased first (Overpaint).
                BeginSync();
                Overpaint();
                EndSync();
                return;
            }

            if (OnlyLowerRuleChanged())
            {
                // Only the lower rule's items moved (2026-11-27, the pictures' clock each second): that row alone, then the tick goes on.
                RedrawLowerRule();
            }

            if (RuleTitleChanged() || RuleButtonsChanged())
            {
                // The session's name landed or went (the model's title arrives off-thread), the running processes' count on
                // the lower rule moved (2026-10-12), or the
                // rule's ⤡ came or went (a run came to fold, the last fold went; 2026-09-28), or its
                // 🎞️ (the strip closed or back, the setting flipped; 2026-10-03): the whole pane
                // again, as a grown reply gets — the rule is drawn in every state.
                if (_busyLabel is not null)
                {
                    _frame++;
                }

                BeginSync();
                Lift();
                Draw();
                EndSync();
                return;
            }

            HintsIdleCheck();
            int hints = HintsRowsFor(h);
            if (hints != _hintsRows || ToolbarRowsFor(h, hints) != _toolbarRows || PerfRowsFor(h, hints) != _perfRows || HomeRowsFor(h, hints) != _homeRows || !Bars(_barOrder()).SequenceEqual(_drawnBars))
            {
                // The Hints bar (2026-10-14), the toolbar, the performance bar or the home bar came or went (a hint, the screen's
                // settings, a window at the edge), or their order changed (Toolbar order, 2026-10-12): the whole pane again — its
                // shape changed.
                if (_busyLabel is not null)
                {
                    _frame++;
                }

                BeginSync();
                Lift();
                Draw();
                EndSync();
                return;
            }

            if (StripChanged())
            {
                // A picture came, the highlight moved, the setting flipped: the whole pane again — the strip's rows
                // are part of its shape.
                if (_busyLabel is not null)
                {
                    _frame++;
                }

                BeginSync();
                Lift();
                Draw();
                EndSync();
                return;
            }

            if (ToolbarChanged())
            {
                // The working directory changed under it: the row again, in place.
                RedrawToolbar();
            }

            if (PerfChanged())
            {
                // A new reading: the row again, in place.
                RedrawPerf();
            }

            if (HomeChanged())
            {
                // A device changed, a click's mark came or went: the row again, in place.
                RedrawHome();
            }

            if (ScrollRowChanged())
            {
                // The count below moved with nothing redrawing it (a safety net: the writes that change it redraw it).
                RedrawScrollRow();
            }

            if (HintsChanged())
            {
                // Another hint on the row the Hints bar holds (2026-10-14): the row again, in place.
                RedrawHints();
            }

            if (_busyLabel is not null)
            {
                _frame++;
                RedrawHint();
                return;
            }

            if (HintChanged())
            {
                RedrawHint();
            }
        }
    }

    /// <summary>
    /// The Hints bar's idle timeout (2026-10-14): while it has a hint, or a key was pressed, the clock starts again; at rest, with
    /// neither for <see cref="HintsIdle"/>, a held blank row is due to go — the tick's shape check then lifts and draws without it.
    /// Never under a reply (the row held blank through a turn comes back to the keys at its end in place) nor under <c>always</c>.
    /// </summary>
    private void HintsIdleCheck()
    {
        long now = _time.GetUtcNow().UtcTicks;
        if (_hintsRows == 0 || HintsText() is not null || _busyLabel is not null)
        {
            _hintsQuietSince = 0;
            return;
        }

        // The quiet starts at the first tick that sees it (a lifted or modal stretch skips the tick, so a time the hint was
        // last seen could be long past by then and the row would go the moment its hint did).
        if (_hintsQuietSince == 0)
        {
            _hintsQuietSince = now;
        }

        if (HintsBarMode.Resolve(_hintsBar()) == HintsBarStyle.Auto && now - _hintsQuietSince >= HintsIdle.Ticks)
        {
            _hintsCollapseDue = true;
        }
    }

    /// <summary>The Hints bar's text now is not the drawn one, its row standing (a presence change is <see cref="HintsRowsFor"/> against the drawn rows).</summary>
    private bool HintsChanged() =>
        _hintsRows > 0 && !string.Equals(Fit(Spaced(HintsText() ?? ""), Math.Max(1, Width - 1)), _shownHints, StringComparison.Ordinal);

    /// <summary>
    /// The Status bar's whole text while it stands in for the sections (2026-10-14: the drag, a flash, and the kill switch's alert
    /// while the Hints bar has no row to put it on), or null.
    /// </summary>
    private string? StatusWhole() => _dragHint ?? (_alertHint is { } alert && (_alertFlash || _hintsRows == 0) ? alert : null);

    /// <summary>The toolbar <see cref="Toolbar"/> answers now is not the drawn one (its text, or its off slabs since 2026-10-03 — a presence change is <see cref="ToolbarRowsFor"/> against the drawn rows).</summary>
    private bool ToolbarChanged() => _toolbarRows > 0 && _toolbar() is { } toolbar
        && (!string.Equals(LayToolbar(toolbar, Math.Max(1, Width - 1)).Row(Math.Max(1, Width - 1)), _shownToolbar, StringComparison.Ordinal)
            || !string.Equals(toolbar.OffKey, _shownToolbarOff, StringComparison.Ordinal));

    /// <summary>The performance bar <see cref="Perf"/> answers now is not the drawn one (its text — a presence change is <see cref="PerfRowsFor"/> against the drawn rows).</summary>
    private bool PerfChanged() => _perfRows > 0 && _perf(Math.Max(1, Width - 1)) is { } row && !string.Equals(row.Text, _shownPerf, StringComparison.Ordinal);

    /// <summary>The home bar <see cref="Home"/> answers now is not the drawn one (its key — a presence change is <see cref="HomeRowsFor"/> against the drawn rows).</summary>
    private bool HomeChanged() => _homeRows > 0 && _home(Math.Max(1, Width - 1)) is { } row && !string.Equals(row.Key, _shownHome, StringComparison.Ordinal);

    /// <summary>The standing hint (the overlay's while one is open) with the trailer is not what the hint row shows.</summary>
    private bool HintChanged() =>
        !string.Equals(StatusWhole() is { } whole ? Fit(Spaced(whole), Math.Max(1, Width - 1)) : PlaceStanding(Math.Max(1, Width - 1)).Text, _shownHint, StringComparison.Ordinal);

    private void ColumnZero() => _inner.Cursor.Move(CursorDirection.Left, Width);

    /// <summary>
    /// Where the pane's frames are held back and let go as one write (2026-09-29, the user's report of the rows flickering
    /// at a turn's end): <see cref="FrameWriter"/> in the app, null (no holding) in the tests.
    /// </summary>
    public IFrameHold? Frames { get; set; }

    // How many synchronized frames are open (BeginSync/EndSync nest: a row rewritten inside a batch's frame).
    private int _syncDepth;

    /// <summary>
    /// A synchronized frame's start: the output held (<see cref="Frames"/>) and, on the outermost, the terminal told to
    /// hold its screen — a nested frame writes no code, since the terminal's end is not counted.
    /// </summary>
    private void BeginSync()
    {
        Frames?.Hold();
        if (_syncDepth++ == 0)
        {
            _inner.Write(SyncBegin);
            SyncPageBackgroundLocked();
        }
    }

    /// <summary>
    /// The terminal's default background brought in step with <see cref="PageBackground"/> (a theme change, a profile's load
    /// or a flip of <c>Themed background</c> shows on the next frame): OSC 11 for a new colour, OSC 111 when it turns null.
    /// Only in the alternate buffer; nothing when the answer is the one last written.
    /// </summary>
    private void SyncPageBackgroundLocked()
    {
        if (!_inAlternate)
        {
            return;
        }

        Color? wanted = _pageBackground();
        if (wanted != _pageBackgroundSent)
        {
            _inner.Write(wanted is { } color ? new ControlCode(PageBackgroundSequence(color)) : PageBackgroundReset);
            _pageBackgroundSent = wanted;
        }

        // The text and cursor colour after the page's (2026-11-16, the daylight themes), the same way.
        Color? text = _pageText();
        if (text != _pageTextSent)
        {
            _inner.Write(text is { } ink ? new ControlCode(PageTextSequence(ink)) : PageTextReset);
            _pageTextSent = text;
        }
    }

    /// <summary>The matching end: the terminal's end on the outermost, then the held output let go.</summary>
    private void EndSync()
    {
        if (_syncDepth == 0)
        {
            return;
        }

        if (--_syncDepth == 0)
        {
            _inner.Write(SyncEnd);
        }

        Frames?.Release();
    }

    /// <summary>
    /// A frame left open by a draw that threw (2026-09-29): with no batch or modal running none should be, and a held
    /// writer would keep everything from the screen from then on — closed here, on the tick.
    /// </summary>
    private void CloseLeakedFrames()
    {
        if (_syncDepth == 0 || _batch > 0 || _modal > 0)
        {
            return;
        }

        DiagnosticLog.Debug(Category, $"{_syncDepth} synchronized frame(s) left open; closed.");
        while (_syncDepth > 0)
        {
            EndSync();
        }
    }

    /// <summary>At most <paramref name="cells"/> cells of <paramref name="text"/>, an ellipsis when cut. Pinned.</summary>
    public static string Fit(string text, int cells)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (cells <= 0)
        {
            return "";
        }

        if (TextCells.Width(text) <= cells)
        {
            return text;
        }

        if (cells == 1)
        {
            return "…";
        }

        int end = 0;
        int used = 0;
        while (end < text.Length)
        {
            int w = TextCells.ElementWidth(text, end, out int length);
            if (used + w > cells - 1)
            {
                break;
            }

            used += w;
            end += Math.Max(1, length);
        }

        return text[..end] + "…";
    }

    /// <summary>
    /// The toolbar's strip in <paramref name="cells"/>: whole when it fits, else as many whole glyphs as fit and nothing after them; empty
    /// where not even one fits. The glyphs are the strip's, one blank between. (A cut strip ended on <c>…</c> until 2026-10-04, then on a
    /// <c>+N</c> for the N left off until later on 2026-10-13, when the user had the glyphs a narrow row leaves off simply go, as the home
    /// bar's chips do.) Pinned.
    /// </summary>
    public static string FitStrip(string strip, int cells)
    {
        ArgumentNullException.ThrowIfNull(strip);
        if (TextCells.Width(strip) <= cells)
        {
            return strip;
        }

        string[] glyphs = strip.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int keep = glyphs.Length - 1; keep > 0; keep--)
        {
            string shown = string.Join(' ', glyphs, 0, keep);
            if (TextCells.Width(shown) <= cells)
            {
                return shown;
            }
        }

        return "";
    }

    /// <summary>
    /// <paramref name="path"/> with <paramref name="home"/> (the user's profile folder) as <c>~</c> (2026-10-04, the UI review: the
    /// profile's <c>C:\Users\name</c> took the toolbar's room and said nothing): <c>~\Repo\app</c>; the path as it is outside it or
    /// with no home. Ignores case, as Windows paths do. Pure; pinned.
    /// </summary>
    public static string HomeTilde(string path, string? home)
    {
        ArgumentNullException.ThrowIfNull(path);
        string root = (home ?? "").TrimEnd('\\', '/');
        if (root.Length == 0 || !path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        if (path.Length == root.Length)
        {
            return "~";
        }

        return path[root.Length] is '\\' or '/' ? "~" + path[root.Length..] : path;
    }

    /// <summary>
    /// <see cref="Fit"/>'s mirror: at most <paramref name="cells"/> cells of the END of
    /// <paramref name="text"/>, an ellipsis ahead of it when cut — a path keeps its innermost
    /// folders (the banner's working directory, 2026-09-18). Pinned.
    /// </summary>
    public static string FitTail(string text, int cells)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (cells <= 0)
        {
            return "";
        }

        if (TextCells.Width(text) <= cells)
        {
            return text;
        }

        if (cells == 1)
        {
            return "…";
        }

        int start = text.Length;
        int used = 0;
        while (start > 0)
        {
            int length = TextCells.ElementLengthBefore(text, start);
            int w = TextCells.ElementWidth(text, start - length, out _);
            if (used + w > cells - 1)
            {
                break;
            }

            used += w;
            start -= length;
        }

        return "…" + text[start..];
    }

    /// <summary>Pre-rendered segments written as they are.</summary>
    private sealed class SegmentList : IRenderable
    {
        private readonly List<Segment> _segments;

        public SegmentList(List<Segment> segments)
        {
            _segments = segments;
        }

        public Measurement Measure(RenderOptions options, int maxWidth) => new(0, maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => _segments;
    }

    /// <summary>A batch's end (<see cref="Batch"/>), once.</summary>
    private sealed class Scope : IDisposable
    {
        public static readonly Scope None = new(null);

        private Action? _onDispose;

        public Scope(Action? onDispose)
        {
            _onDispose = onDispose;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _onDispose, null)?.Invoke();
        }
    }
}

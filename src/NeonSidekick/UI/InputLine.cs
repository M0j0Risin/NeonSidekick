using System.Text;
using NeonSidekick.Files;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>How a read of the input line ended.</summary>
public abstract record InputResult
{
    private InputResult()
    {
    }

    /// <summary>
    /// Enter on a non-blank line; <see cref="Text"/> has trailing whitespace trimmed and every
    /// token expanded (an image's to its <c>[Image #n]</c> label); <see cref="Images"/> are the
    /// pictures those labels name, in the order they stand in the text.
    /// </summary>
    public sealed record Submitted(string Text, IReadOnlyList<ImageAttachment> Images) : InputResult
    {
        public Submitted(string text)
            : this(text, [])
        {
        }
    }

    /// <summary>ESC on an empty line.</summary>
    public sealed record Cancelled : InputResult;

    /// <summary>No keyboard: stdin is redirected, or a scripted console ran dry.</summary>
    public sealed record EndOfInput : InputResult;

    /// <summary>
    /// The push-to-talk key on an empty line, or a MIDI button's talk (2026-12-26). <see cref="Released"/> can fire only for a talk that lasts
    /// while its button is held: the listen ends as it does.
    /// </summary>
    public sealed record PushToTalk(CancellationToken Released = default) : InputResult;

    /// <summary>The wake token fired; <see cref="Draft"/> is whatever was on the line (the caller ignores the wake unless it is empty).</summary>
    public sealed record WakeWord(string Draft) : InputResult;

    /// <summary>The alert token fired (a timer expired); <see cref="Draft"/> is whatever was on the line and comes back on the next read.</summary>
    public sealed record Alert(string Draft) : InputResult;

    /// <summary>Ctrl+C with nothing to copy, stop or cancel, and the <c>interrupt</c> hook declining it: the second press within the window, the app should exit (since 2026-09-17).</summary>
    public sealed record Exit : InputResult;

    /// <summary>
    /// A double-click on the pane's hint row (2026-09-18): <see cref="Hit"/>
    /// says which part — a speech glyph, the model trailer or the row itself (the screen switches the
    /// feature off, opens the model picker or the settings); <see cref="Draft"/> is whatever was on
    /// the line and comes back on the next read.
    /// </summary>
    public sealed record HintRow(string Draft, ScreenPane.HintHit Hit) : InputResult;

    /// <summary>
    /// A double-click on the pane's toolbar (2026-09-21): <see cref="Hit"/>
    /// says which part — a pane glyph, the path or the blanks (the screen opens the pane, the
    /// folder picker, or the settings as for the hint row's blanks — the last since later that
    /// day); <see cref="Draft"/> as <see cref="HintRow"/>'s.
    /// </summary>
    public sealed record ToolbarRow(string Draft, ScreenPane.ToolbarHit Hit) : InputResult;

    /// <summary>
    /// A click on the draft row's emoji button (2026-10-11, <see cref="ScreenPane.EmojiButton"/>): the screen opens its emoji
    /// picker and puts the pick at the chat editor's cursor (<see cref="Editor.InsertAtCursor"/>); <see cref="Draft"/> as
    /// <see cref="HintRow"/>'s.
    /// </summary>
    public sealed record EmojiButton(string Draft) : InputResult;

    /// <summary>
    /// A double-click on the session's name at the upper rule's right edge (2026-09-28, the user's ask): the screen opens
    /// the rename box, as a bare <c>/sessions title</c> does; <see cref="Draft"/> as <see cref="HintRow"/>'s.
    /// </summary>
    public sealed record RuleTitle(string Draft) : InputResult;

    /// <summary>
    /// A double-click on an item of the lower rule's jobs group (2026-11-23, the user's ask, <see cref="ScreenPane.LowerRuleItems"/>; the
    /// processes' count since 2026-10-12 and the update's marker since 2026-11-04 had a result each): the screen opens <c>/process</c> or
    /// <c>/update</c>, or cancels the download or the pictures; <see cref="Draft"/> as <see cref="HintRow"/>'s.
    /// </summary>
    public sealed record LowerRuleItem(LowerRuleKind Kind, string Draft) : InputResult;

    /// <summary>
    /// A path's link chord-clicked in the transcript (2026-11-01, clickable links and paths): the screen runs <c>/tree</c> on
    /// <see cref="Path"/> (a full path), the file at the cursor; <see cref="Draft"/> as <see cref="HintRow"/>'s. Only from the chat line's
    /// own read: any other read (a typed yes/no) would take it for a no.
    /// </summary>
    public sealed record BrowsePath(string Path, string Draft) : InputResult;

    /// <summary>
    /// A transcript line's action clicked (2026-12-03, plan reactive-taco item #2: <c>/shell doctor</c>'s <c>+</c> note): the screen runs
    /// <see cref="Line"/> as a typed command; <see cref="Draft"/> as <see cref="BrowsePath"/>'s. Only from the chat line's own read.
    /// </summary>
    public sealed record RunLine(string Line, string Draft) : InputResult;

    /// <summary>
    /// A command chord on the chat line (2026-09-30, the user's ask: <see cref="Keys.ShortcutLine"/>): <see cref="Line"/> is
    /// the command it stands for, run as the typed one; <see cref="Draft"/> as <see cref="HintRow"/>'s. <see cref="Midi"/> (2026-11-12):
    /// a MIDI button's line, flashed as it runs.
    /// </summary>
    public sealed record Shortcut(string Draft, string Line, bool Midi = false) : InputResult;
}

/// <summary>
/// The hand-written input line: the draft, a cursor, editing at the cursor and a session history.
/// Spectre's <c>TextPrompt</c> is not an option: its read loop swallows a bare ESC and it converts
/// through <c>TypeConverter</c> (reflection).
///
/// <para>The line draws nothing itself: every change hands the whole draft and the cursor to the
/// <see cref="ScreenPane"/>. With the pane on the screen the draft word-wraps over the pane's input
/// rows (<see cref="InputLayout"/>), the pane growing upward; without it the draft is one row that
/// scrolls horizontally (<see cref="Layout"/>), drawn where the cursor is, as it always was. Either
/// way no row ever fills the console's width (<see cref="AvailableCells"/>), so the terminal never
/// soft-wraps one — a cursor-left never climbs back over a wrapped line — and the redraws are
/// relative cursor moves plus <see cref="RawText"/>. On Enter the whole text is rendered once more
/// as a normal markup line, which may wrap, and that line is the transcript's record of what the
/// user said.</para>
///
/// <para>Keys: printable inserts; Backspace, Delete, Left, Right, Home, End edit; Up/Down walk the
/// history with the unsent draft kept at the bottom — but on the pane, while the draft wraps over
/// more than one row and the caret is not on the first (Up) or last (Down) row, they move the caret
/// a row instead (2026-09-21, the user's ask; <see cref="ScreenPane.TryStepInputRow"/>), keeping
/// the column of the first press as a goal across the run, Shift extending the selection, and a line
/// just recalled from the history walks on until it is edited; Enter submits, and on the chat line
/// (<c>multiline</c>) Ctrl+Enter or Shift+Enter types a line break instead (2026-09-22, 2026-12-06; <see cref="Keys.IsLineBreak"/>;
/// a field takes it as Enter); <b>ESC clears the line, and on an
/// empty line reports <see cref="InputResult.Cancelled"/> — it never quits</b>; no single key does (the
/// chat line's <c>softEscape</c> hook is asked first, so a spoken tail is stopped ahead of both).
/// Ctrl+C (since 2026-09-17) copies the selection when there is one, else asks the chat line's
/// <c>interrupt</c> hook — the screen stops the tail with it, or arms a two-press exit and shows the
/// hint — and reports <see cref="InputResult.Exit"/> only when the hook declines (the second press);
/// with no hook (a settings field) it is ESC. Ctrl+X (since 2026-09-25) cuts the selection — copied,
/// then removed; kept when the copy fails — and does nothing without one. No key
/// is special-cased before the printable branch.
/// The push-to-talk key, when one is passed, is reported only from an <em>empty</em> line and only
/// as a bare key: a key that types a character is never a push-to-talk key.</para>
///
/// <para>Selection: a stretch between an <em>anchor</em> and the cursor, made by Shift+Left / Right /
/// Home / End, by Ctrl+A (everything), or by a drag from a left click on the pane's rows (the app
/// holds the mouse for the whole screen; Shift+drag stays the terminal's own copy-selection, which
/// the app never sees). A wheel notch over the screen scrolls the pane's transcript region
/// (<see cref="ScreenPane.ScrollWheel"/>), PgUp / PgDn a page, Ctrl+End is the bottom again
/// (<see cref="ScreenPane.ScrollToEnd"/>, 2026-09-17); none touches the draft. Delete and Backspace remove the selection, a typed character or a right-click
/// paste replaces it, an unshifted Left / Right collapses to its start / end, Home, End, Up, Down or
/// a click drop it. The pane draws it in <see cref="Theme.SelectedText"/>.</para>
///
/// <para>Paste: the terminal's paste arrives as one <see cref="InputEvent.Paste"/> (a burst of key
/// records, <see cref="PasteBurst"/>) and a right click reads the clipboard; both land on the line
/// through the same rule and <b>neither ever sends</b>: a line break inside a paste is a
/// <c>'\n'</c> in the draft, never Enter. On the chat line (<c>multiline</c>) the block keeps its
/// line breaks (<see cref="PasteText.Normalize"/>) and, past <see cref="PasteBlocks.InlineMaxLines"/>
/// lines or <see cref="PasteBlocks.InlineMaxChars"/> characters, is held in <see cref="Pastes"/>
/// behind one token drawn as <c>[📋 #1 +49 lines]</c>; Enter expands the tokens into the
/// text that is sent and the transcript keeps the labels. A settings field flattens a paste to one
/// paragraph (<see cref="PasteText.Flatten"/>).</para>
///
/// <para>Images: a file dropped on the window is a paste of its path, and on the chat line a paste
/// that is nothing but image file paths, one or several (<see cref="ImageFile.TryPastedPaths"/>), is
/// read there and then (<see cref="ImageFile.Load"/> each, the hint row busy meanwhile) and held in
/// <see cref="Pastes"/> behind a token per file drawn as <c>[🖼️ #1]</c>, a space between; Enter hands the pictures over
/// in <see cref="InputResult.Submitted.Images"/> beside the text, in which the label stands. A
/// file that cannot be attached is one notice (the sentence from <see cref="ImageFile"/>) and its
/// path lands as text. A picture on the clipboard comes the same way through the line's own paste —
/// a right click, Ctrl+V where the terminal lets the chord through (Windows Terminal keeps it and
/// pastes text only), Alt+V — which takes the picture first (<c>clipboardImage</c>, named
/// <see cref="ImageFile.ClipboardName"/>) and the text otherwise; a settings field never takes a
/// picture. An Alt-only chord is never a typed character, so Alt+V does not type a <c>v</c>. A picture on the screen
/// — a tile of the ComfyUI picture strip, a picture in the transcript — dragged with the left button and let go on the
/// input rows comes the same way too (2026-09-28): its file as a dropped one, or its bytes as a clipboard picture when
/// it has no file (<see cref="PictureFile"/>), at the cursor; the hint row says <see cref="DropOnLineHint"/> while the
/// drag lasts, and a release anywhere else is nothing.</para>
/// </summary>
public sealed partial class InputLine
{
    /// <summary>The prompt glyph, in <see cref="Theme.User"/>. Pinned by tests.</summary>
    public const string PromptGlyph = "› ";

    /// <summary>What a wrapped continuation row starts with: the glyph's width in spaces. Pinned by tests.</summary>
    public const string ContinuationIndent = "  ";

    private readonly ScreenPane _pane;
    private readonly KeySource _keys;
    private readonly Func<string?>? _clipboard;
    private readonly Func<byte[]?>? _clipboardImage;
    private readonly Func<string, MentionResult>? _mentions;
    private readonly Func<IReadOnlyList<CompletionItem>>? _commands;
    private readonly Func<string, string, ArgumentList>? _arguments;
    private readonly Func<IReadOnlyList<CompletionItem>>? _skills;
    private readonly Func<IReadOnlyList<CompletionItem>>? _tools;
    private readonly Func<IReadOnlyList<CompletionItem>>? _connections;
    private readonly Func<IReadOnlyList<CompletionItem>>? _workflows;
    private readonly Func<IReadOnlyList<CompletionItem>>? _shares;
    private readonly INoticeSink? _notices;
    private readonly Func<string, bool>? _copy;

    /// <summary>What a masked read draws for each character (one cell). Pinned.</summary>
    public const char MaskGlyph = '•';
    private readonly DoubleClick _hintClicks;
    /// <summary>
    /// The history, oldest first: each line and whether it is a draft set aside (<see cref="RememberDraft"/>: ESC, or a draft a saved prompt
    /// replaced), held for Up and never stored. Each entry carries its own mark since 2026-10-16 (the Web UI's copy leaves every such draft out,
    /// not just the last one, which was all the old flag could tell). Behind <see cref="_historyGate"/>: the idle read, the live line under a
    /// reply, the voice, <c>/clear history</c> and the Web UI's request threads (a page's line is remembered as the page sends it) all change it.
    /// The newest <see cref="HistoryCap"/> entries, drafts among them, the oldest dropped past it (2026-10-17, the user's call: it grew
    /// for the whole run until then); since 2026-12-07 the newest <see cref="HistoryCap"/> of each kind, the private conversation's
    /// (<see cref="PrivateMark.Added"/>) and the rest (<see cref="TrimToCap"/>).
    /// </summary>
    private readonly List<HistoryEntry> _history = new();

    /// <summary>
    /// One history entry: the line, whether it is a draft set aside, and how a private conversation touched it (2026-11-25, the
    /// private-conversations plan): <see cref="PrivateMark.Added"/> went in while private, <see cref="PrivateMark.SentDraft"/> was a draft set aside
    /// earlier and sent while private, so <see cref="ForgetPrivate"/> takes the first out and makes the second a draft again.
    /// </summary>
    private readonly record struct HistoryEntry(string Text, bool Draft, PrivateMark Private = PrivateMark.None);

    /// <summary>How a private conversation touched a history entry.</summary>
    private enum PrivateMark : byte
    {
        None,
        Added,
        SentDraft,
    }

    /// <summary>
    /// Whether the conversation is private right now (2026-11-25; one read since 2026-11-26, the review's fix): read once per line inside the history's
    /// lock, and that one read both tags the line and keeps it from <see cref="Remembered"/>, so no line is ever unstored and untagged, or stored and
    /// tagged, whichever thread adds it and whenever the switch flips. The screen's <c>() => _private.IsPrivate</c>; lock order: the history's
    /// lock, then <see cref="App.PrivateConversation"/>'s, which never calls in here under its own. Null = never private.
    /// </summary>
    public Func<bool>? IsPrivateNow { get; set; }

    /// <summary>
    /// The lines a switch to private deleted from the store tagged as the private conversation's (2026-11-26), so its end takes them out of Up too:
    /// one entry per deleted row, matched by text, the newest untagged entry that isn't a draft first, so an older conversation's line with the
    /// same words stays.
    /// </summary>
    public void TagAsPrivate(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        lock (_historyGate)
        {
            foreach (string line in lines)
            {
                for (int i = _history.Count - 1; i >= 0; i--)
                {
                    var entry = _history[i];
                    if (entry.Private == PrivateMark.None && !entry.Draft && string.Equals(entry.Text, line, StringComparison.Ordinal))
                    {
                        _history[i] = entry with { Private = PrivateMark.Added };
                        break;
                    }
                }
            }
        }
    }

    /// <summary>
    /// A private conversation's lines dropped from Up (2026-11-25): those it added go, a draft set aside before it and sent during it is a draft again,
    /// and the chat row's walk forgets the line it holds. Never a reload: with <c>Interface › Message history</c> off it would empty the earlier lines too.
    /// How many entries went.
    /// </summary>
    public int ForgetPrivate()
    {
        int removed;
        lock (_historyGate)
        {
            removed = _history.RemoveAll(e => e.Private == PrivateMark.Added);
            for (int i = 0; i < _history.Count; i++)
            {
                if (_history[i].Private == PrivateMark.SentDraft)
                {
                    _history[i] = _history[i] with { Draft = true, Private = PrivateMark.None };
                }
            }
        }

        _chat?.ForgetWalk();
        return removed;
    }

    /// <summary>
    /// The most entries of each kind the history holds, the private conversation's and the rest (twice this in all, 2026-12-07): the stored
    /// history's cap, so the two never drift apart (2026-10-17).
    /// </summary>
    public const int HistoryCap = Sessions.SessionStore.CommandHistoryCap;
    private readonly Lock _historyGate = new();
    private readonly PasteBlocks _pastes = new();

    /// <summary>A line drawn where the cursor is (a pass-through pane over <paramref name="console"/>); <paramref name="copyToClipboard"/> as the pane ctor's.</summary>
    public InputLine(IAnsiConsole console, KeySource keys, Func<string, bool>? copyToClipboard = null)
        : this(console as ScreenPane ?? new ScreenPane(console ?? throw new ArgumentNullException(nameof(console)), null, TimeProvider.System), keys, copyToClipboard: copyToClipboard)
    {
    }

    /// <summary>
    /// A line drawn by <paramref name="pane"/>: on its input rows when the pane is on the screen.
    /// <paramref name="clipboard"/> is the text the line's own paste (a right click — the app holds
    /// the mouse for the whole screen since 2026-09-17, so the terminal never pastes — Ctrl+V, Alt+V)
    /// puts on the line; null = nothing. <paramref name="clipboardImage"/> is the picture the same paste
    /// takes first, as an image file's bytes (<see cref="WindowsClipboard.TryReadImage"/> in the app);
    /// null = a picture is never looked for.
    /// <paramref name="notices"/> is where the line says why a dropped or pasted image was not attached;
    /// null = a path just lands as text, a picture is dropped quietly.
    /// <paramref name="mentions"/> answers the @-mention list (<c>WorkingDirectory.Complete</c> in
    /// the app: the text after the <c>@</c> in, the matching paths out); null = no list ever.
    /// <paramref name="commands"/> is the command list's source (<c>SlashCommands.Completions</c>:
    /// the base commands with their summaries), read when a <c>/</c>word is typed at the start of
    /// the draft; <paramref name="arguments"/> the argument list's (<c>ChatScreen.ArgumentChoices</c>:
    /// the command word as typed and the argument text so far in, the candidates out — already
    /// narrowed, the whole argument each, since the source knows which commands take what; or,
    /// for a command whose argument is a sandbox path, the <c>@</c>-mention shape, <see cref="ArgumentList.IsPathList"/>,
    /// drawn and applied as the <c>@</c> list is — the folder mode included), read
    /// when something is typed after a <c>/</c>word; null = that list never opens.
    /// <paramref name="skills"/> is the <c>#</c>-mention list's source (2026-09-17; <c>ChatScreen.HashChoices</c>:
    /// the loaded skills with their descriptions, empty while the setting is off), read when a
    /// <c>#</c>word is under the cursor and narrowed here; a pick writes <c>#name</c> and a space —
    /// text, nothing seeded; null = that list never opens.
    /// <paramref name="tools"/> is the <c>$</c>-mention list's source (2026-09-19; <c>ChatScreen.DollarChoices</c>:
    /// the tools the next turn offers with their descriptions, empty while the setting is off), read
    /// when a <c>$</c>word is under the cursor and narrowed here; a pick writes <c>$name</c> and a
    /// space — text, nothing seeded; null = that list never opens.
    /// <paramref name="connections"/> is the <c>%</c>-mention list's source (later on 2026-09-23; <c>ChatScreen.PercentChoices</c>:
    /// the SQL connections of <c>sql.json</c> with their server, database and description, empty while the setting or the
    /// SQL tools are off), the <c>$</c> shape: a pick writes <c>%name</c> and a space; null = that list never opens.
    /// <paramref name="workflows"/> is the <c>*</c>-mention list's source (<c>^</c> from later still on 2026-09-24 until 2026-12-29; <c>ChatScreen.StarChoices</c>:
    /// the ComfyUI workflows the model is offered with their family, shape and size, empty while the setting is off or the
    /// image tools are not offered), the same shape: a pick writes <c>*name</c> and a space; null = that list never opens.
    /// <paramref name="shares"/> is the <c>^</c>-mention list's source (<c>*</c> from 2026-10-01, when the UNC shares left the database
    /// connections' <c>%</c>, until 2026-12-29; <c>ChatScreen.CaretChoices</c>: the offered shares of <c>unc.json</c> with their root and description,
    /// empty while the setting or the UNC tools are off), the same shape: a pick writes <c>^name</c> and a space; null = that list never opens.
    /// <paramref name="copyToClipboard"/> is what Ctrl+C over a selection writes the selected text
    /// with (2026-09-17; <see cref="WindowsClipboard.TrySetText"/> in the app, the same writer as
    /// <c>/copy</c>'s; tests record the text), true on success; null = every copy fails and says so.
    /// </summary>
    public InputLine(ScreenPane pane, KeySource keys, Func<string?>? clipboard = null, INoticeSink? notices = null, Func<byte[]?>? clipboardImage = null, Func<string, MentionResult>? mentions = null, Func<IReadOnlyList<CompletionItem>>? commands = null, Func<string, string, ArgumentList>? arguments = null, Func<IReadOnlyList<CompletionItem>>? skills = null, Func<IReadOnlyList<CompletionItem>>? tools = null, Func<string, bool>? copyToClipboard = null, Func<IReadOnlyList<CompletionItem>>? connections = null, Func<IReadOnlyList<CompletionItem>>? workflows = null, Func<IReadOnlyList<CompletionItem>>? shares = null)
    {
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));
        _clipboard = clipboard;
        _clipboardImage = clipboardImage;
        _mentions = mentions;
        _commands = commands;
        _arguments = arguments;
        _skills = skills;
        _tools = tools;
        _connections = connections;
        _workflows = workflows;
        _shares = shares;
        _notices = notices;
        _copy = copyToClipboard;
        _hintClicks = new DoubleClick(pane.Time);
    }

    /// <summary>Ctrl+C over a selection when the clipboard would not take it. Pinned.</summary>
    public const string CopyFailedNotice = "Could not write the selection to the clipboard; try again.";

    /// <summary>The hint row's flash after a copy (2026-10-04, the UI review): <c>copied 142 characters</c>. Pinned.</summary>
    public static string CopiedFlash(int characters) =>
        "copied " + characters.ToString(System.Globalization.CultureInfo.InvariantCulture) + (characters == 1 ? " character" : " characters");

    /// <summary>
    /// The hint row's flash after a row's copy (2026-12-01, <c>/shell doctor</c>'s ⧉ and right-click): <c>copied</c> and the text itself, cut in
    /// the middle to <paramref name="room"/> cells (the hint row's, <see cref="ScreenPane.HintRoom"/>), so a cut path still shows its file name.
    /// Pinned.
    /// </summary>
    public static string CopiedTextFlash(string text, int room)
    {
        ArgumentNullException.ThrowIfNull(text);
        const string lead = "copied ";
        return lead + App.UsageText.CutMiddle(text, Math.Max(1, room - lead.Length));
    }

    /// <summary>The hint row's label while a dropped image is read. Pinned.</summary>
    public const string ReadingImage = "reading image…";

    /// <summary>The hint row while several dropped files are read.</summary>
    public static string ReadingImages(int count) => $"reading {count} images…";

    /// <summary>
    /// The hint row while a picture is dragged off the strip or the transcript (2026-09-28, the user's wording: "🖼 drop on
    /// line", a space between the glyph and the words). The glyph carries U+FE0F so Windows Terminal draws it as the two
    /// cells <see cref="TextCells"/> counts, as the strip's 🎞️ does.
    /// </summary>
    public const string DropOnLineHint = "🖼️ drop on line";

    /// <summary>
    /// Submitted lines this session, oldest first; consecutive duplicates collapsed. A collapsed paste is its token here (the block is in
    /// <see cref="Pastes"/>). A copy, taken under the lock (2026-10-16): the list changes on other threads.
    /// </summary>
    public IReadOnlyList<string> History => HistorySnapshot();

    /// <summary>How many lines the history holds now.</summary>
    public int HistoryCount
    {
        get
        {
            lock (_historyGate)
            {
                return _history.Count;
            }
        }
    }

    /// <summary>
    /// The history's lines, oldest first, as a copy (2026-10-16); without <paramref name="includeDrafts"/> the drafts set aside are left out —
    /// the Web UI's copy, since a draft thrown away (a password in the wrong box) is never stored and so never leaves this machine either.
    /// </summary>
    public IReadOnlyList<string> HistorySnapshot(bool includeDrafts = true)
    {
        lock (_historyGate)
        {
            return [.. _history.Where(e => includeDrafts || !e.Draft).Select(e => e.Text)];
        }
    }

    /// <summary>
    /// The draft the last Enter at the idle line submitted, in its token form (2026-10-16): what the screen puts back on the row when the
    /// message is withdrawn. It used to read the history's last line, which a Web UI line remembered meanwhile could have become.
    /// </summary>
    public string? LastSubmittedDraft { get; private set; }

    /// <summary>The long pastes of this session, behind the tokens the drafts hold.</summary>
    public PasteBlocks Pastes => _pastes;

    /// <summary>Adds a line the user did not type (a spoken one) to the history, with the same de-duplication as Enter.</summary>
    public void Remember(string text) => Add(text, keep: true);

    /// <summary>
    /// A draft ESC cleared, to the history in memory alone (2026-10-05, the code review and the user's call): Up brings it back this
    /// session, but <see cref="Remembered"/> is not told, so <c>Interface › Message history</c> never writes a line the user threw away (a
    /// pasted token, a password in the wrong box). Sent after all (Up, Enter), it is told then.
    /// True when it added an entry (2026-11-29, the line's undo): an empty text or a repeat of the newest line adds none, and an undo of
    /// the clear takes back only an entry it added (<see cref="TakeBackDraft"/>).
    /// </summary>
    internal bool RememberDraft(string text) => Add(text, keep: false);

    /// <summary>
    /// The draft ESC (or a saved prompt's fill) remembered, taken back by an undo of that step (2026-11-29, the line's undo): the newest
    /// entry goes while it is still that memory-only draft, so Up does not first show the very text the undo put on the line. A line
    /// sent or remembered since leaves it alone. Draft entries are never stored, so nothing stored changes. An entry the add trimmed
    /// off at the cap is not restored.
    /// </summary>
    internal void TakeBackDraft(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (_historyGate)
        {
            if (_history.Count > 0 && _history[^1].Draft && string.Equals(_history[^1].Text, text, StringComparison.Ordinal))
            {
                _history.RemoveAt(_history.Count - 1);
            }
        }
    }

    // True only from the new-entry branch (2026-11-29): RememberDraft's caller marks its undo step by it.
    private bool Add(string text, bool keep)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return false;
        }

        bool tell, added = false;
        lock (_historyGate)
        {
            bool isPrivate = IsPrivateNow?.Invoke() == true;
            if (_history.Count > 0 && string.Equals(_history[^1].Text, text, StringComparison.Ordinal))
            {
                // The same line again: a held draft now sent is stored now, the de-duplication having kept it from being added twice.
                tell = keep && _history[^1].Draft;
                if (tell)
                {
                    // A draft set aside while private stays the private conversation's (2026-11-26): its end takes it out, not back to a draft.
                    var mark = !isPrivate ? PrivateMark.None : _history[^1].Private == PrivateMark.Added ? PrivateMark.Added : PrivateMark.SentDraft;
                    _history[^1] = new HistoryEntry(text, false, mark);
                }
            }
            else
            {
                _history.Add(new HistoryEntry(text, !keep, isPrivate ? PrivateMark.Added : PrivateMark.None));
                TrimToCap();
                tell = keep;
                added = true;
            }

            // A private line is never stored (the same read that tagged it).
            tell &= !isPrivate;
        }

        // Told outside the lock (2026-10-16): the listener writes SQLite, and may read the history itself.
        if (tell)
        {
            Remembered?.Invoke(text);
        }

        return added;
    }

    /// <summary>
    /// Each kind capped by itself (2026-12-07, the user's find: with the usual full history, ↑ never brought back a line typed while private): at most
    /// <see cref="HistoryCap"/> entries that aren't <see cref="PrivateMark.Added"/>, the oldest of them dropped past it, and at most
    /// <see cref="HistoryCap"/> private ones, the oldest private dropped. A private line never pushes an earlier one out, so the private
    /// conversation's end, which takes them out, leaves the history as it was before (the 2026-11-26 rule's purpose: it dropped the private
    /// conversation's own first, which with a full history was every private line, at once).
    /// </summary>
    private void TrimToCap()
    {
        int added = _history.Count(e => e.Private == PrivateMark.Added);
        Drop(added - HistoryCap, e => e.Private == PrivateMark.Added);
        // Counted after the first drop (2026-12-08, review fix #25): the history less the stale private count left the regular lines over the cap.
        int regular = _history.Count(e => e.Private != PrivateMark.Added);
        Drop(regular - HistoryCap, e => e.Private != PrivateMark.Added);

        void Drop(int count, Predicate<HistoryEntry> kind)
        {
            for (int i = 0; count > 0 && i < _history.Count;)
            {
                if (kind(_history[i]))
                {
                    _history.RemoveAt(i);
                    count--;
                }
                else
                {
                    i++;
                }
            }
        }
    }

    /// <summary>
    /// Told each line the history gained — typed, sent from under a reply or spoken — after the de-duplication, so never
    /// a repeat of the line before (2026-09-25, <c>Interface › Message history</c>: the screen stores it). Null = nobody listens.
    /// </summary>
    public Action<string>? Remembered { get; set; }

    /// <summary>
    /// The history replaced by <paramref name="lines"/>, oldest first, a line equal to the one before it skipped
    /// (2026-09-25: the profile's stored history at startup and after a switch, empty after <c>/clear history</c>), the newest
    /// <see cref="HistoryCap"/> kept. <see cref="Remembered"/> is not told. A walk under way keeps its drafts, and its line is found again among the new
    /// ones; at a profile switch the caller ends it (<see cref="DropWalk"/>).
    /// </summary>
    public void ReplaceHistory(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var fresh = new List<HistoryEntry>();
        foreach (string line in lines)
        {
            if (line.Length > 0 && (fresh.Count == 0 || !string.Equals(fresh[^1].Text, line, StringComparison.Ordinal)))
            {
                fresh.Add(new HistoryEntry(line, false));
            }
        }

        if (fresh.Count > HistoryCap)
        {
            fresh.RemoveRange(0, fresh.Count - HistoryCap);
        }

        lock (_historyGate)
        {
            _history.Clear();
            _history.AddRange(fresh);
        }
    }

    /// <summary>
    /// The chat line's history walk ended, the drafts it set aside gone (2026-12-28, the last-10 review's #13): a profile switch, or one profile's drafts
    /// would be a Down away in the next. The draft on the row stays.
    /// </summary>
    public void DropWalk() => _chat?.DropWalk();

    /// <summary>
    /// What two hint-row clicks must share to pair (<see cref="DoubleClick.Second"/>): the zone, or
    /// for a strip glyph its column past every zone's number (2026-09-18; <c>2 + column</c> until the
    /// queued zone, when the first glyph's key was the trailer's). Pinned.
    /// </summary>
    public static int HintPairKey(ScreenPane.HintHit hit) => hit.Zone switch
    {
        ScreenPane.HintZone.Strip => 8 + hit.Column,
        ScreenPane.HintZone.Path => ScreenPane.HintPathKey,   // later on 2026-10-12: its number would be the strip's first column's
        ScreenPane.HintZone.Kv => ScreenPane.HintKvKey,   // 2026-12-04: its number would be the strip's third column's
        ScreenPane.HintZone.HintsBar => ScreenPane.HintsBarKey,   // 2026-12-18: its number would be the strip's fourth column's
        ScreenPane.HintZone.Unloaded => ScreenPane.HintUnloadedKey,   // 2026-12-31: its number would be the strip's fifth column's
        _ => (int)hit.Zone,
    };

    /// <summary>The hint-pair key of a click off an open pane under a typed value (later on 2026-09-18): below every zone's number, and never the pairing's own −1.</summary>
    public const int OutsidePairKey = -2;

    /// <summary>
    /// What two toolbar clicks must share to pair (2026-09-21), in the hint pairing's own key space:
    /// below <see cref="OutsidePairKey"/>, never the pairing's −1 and never a <see cref="HintPairKey"/>
    /// value — the path, the blanks (their own key since later that day: a pair there is
    /// <c>/settings</c>, as the hint row's blanks are), then one key per glyph column. Pinned.
    /// </summary>
    public static int ToolbarPairKey(ScreenPane.ToolbarHit hit) => hit.Zone switch
    {
        ScreenPane.ToolbarZone.Path => -3,
        ScreenPane.ToolbarZone.Row => -4,
        ScreenPane.ToolbarZone.Model => ScreenPane.ToolbarModelKey,   // 2026-10-12
        ScreenPane.ToolbarZone.Mark => ScreenPane.ToolbarMarkKey,     // later on 2026-10-12
        ScreenPane.ToolbarZone.Kv => ScreenPane.ToolbarKvKey,         // 2026-12-04
        ScreenPane.ToolbarZone.Perf => ScreenPane.PerfBarKey,         // 2026-12-18, each bar's blanks their own
        ScreenPane.ToolbarZone.Home => ScreenPane.HomeBarKey,
        ScreenPane.ToolbarZone.Unloaded => ScreenPane.ToolbarUnloadedKey,   // 2026-12-31: 💤, apart from the icon
        _ => -5 - hit.Column,
    };

    /// <summary>
    /// What two clicks on a transcript picture must share to pair (later on 2026-09-24): the picture's id, far below every
    /// toolbar key (<see cref="ToolbarPairKey"/> goes down one per column), so no two parts ever share one. Pinned.
    /// </summary>
    public static int PicturePairKey(int id) => -1_000_000 - id;

    /// <summary>
    /// What two clicks on the upper rule's session name must share to pair (2026-09-28): between the toolbar's keys (a column
    /// each, down from −5) and the pictures' (<see cref="PicturePairKey"/>, from −1 000 000 down), so it is no other part's. The fixed
    /// keys beside it (<see cref="ScreenPane.ToolbarModelKey"/> −500 002, <see cref="ScreenPane.HintPathKey"/> −500 003,
    /// <see cref="ScreenPane.ToolbarMarkKey"/> −500 004, <see cref="ScreenPane.HintTimersKey"/> −500 005, <see cref="ScreenPane.ToolbarKvKey"/>
    /// −500 006, <see cref="ScreenPane.HintKvKey"/> −500 007, <see cref="ScreenPane.HintsBarKey"/> −500 008, <see cref="ScreenPane.PerfBarKey"/>
    /// −500 009, <see cref="ScreenPane.HomeBarKey"/> −500 010, <see cref="ScreenPane.HintUnloadedKey"/> −500 011,
    /// <see cref="ScreenPane.ToolbarUnloadedKey"/> −500 012) are each their own; the off-pane hint
    /// keys sit at −300 000 and −400 000, the lower rule's at −600 000 (2026-11-24, the last-7 review's #18). Pinned.
    /// </summary>
    public const int RuleTitlePairKey = -500_000;

    /// <summary>
    /// What two clicks on a lower rule item must share to pair (2026-11-23, the jobs group): <c>-600_000 - kind</c>, a band of its own
    /// (2026-11-24, the last-7 review's #18: beside <see cref="RuleTitlePairKey"/> at <c>-500_000 - kind</c>, the update's, the loop's and the
    /// download's keys were the toolbar's model, the hint row's path and the toolbar's mark, so a click on one and then the other paired). Pinned.
    /// </summary>
    public static int LowerRulePairKey(LowerRuleKind kind) => -600_000 - (int)kind;

    /// <summary>
    /// What two clicks on the draft must share to pair into a word's selection (2026-09-30, <see cref="DraftWords"/>): the
    /// word's start, far above every <see cref="HintPairKey"/> (a zone, or eight plus a strip column), so no part shares one. Pinned.
    /// </summary>
    public static int DraftWordPairKey(int wordStart) => 1_000_000 + wordStart;

    /// <summary>
    /// What two clicks on the completion list must share to pair into its pick (2026-10-14, the user's ask: the list took no click): the
    /// match's index, above every <see cref="DraftWordPairKey"/> a draft holds, so a press on the list and one on the draft never pair. Pinned.
    /// </summary>
    public static int ListPairKey(int index) => 2_000_000 + index;

    /// <summary>
    /// What two clicks on the draft's gutter (the prompt glyph, or a continuation row's indent) must share to pair into the whole
    /// draft's selection (2026-10-12, the user's ask): above every <see cref="HintPairKey"/> and below <see cref="DraftWordPairKey"/>'s
    /// first, so a press on the glyph and one on the first letter never pair. Pinned.
    /// </summary>
    public const int DraftGutterPairKey = 500_000;

    /// <summary>What a double-click on a transcript picture does with its id (later on 2026-09-24): the screen's opener; null = nothing.</summary>
    public Action<int>? OpenPicture { get; set; }

    /// <summary>
    /// What a chord-click on a web link in the transcript does with its address (2026-11-01, clickable links and paths): the screen's
    /// opener, which ends no read and leaves the draft as it is; null = nothing (the click goes on to the fold toggle).
    /// </summary>
    public Action<string>? OpenLink { get; set; }

    /// <summary>
    /// What a click on a code block's ⧉ in the transcript does with the block's source (2026-11-01, copy a code block): the screen's
    /// copy, which ends no read and leaves the draft as it is; null = nothing (the click goes on to the fold toggle). Since 2026-12-01 also a
    /// right-click anywhere on a block, and a <c>/shell doctor</c> row's ⧉ or right-click, the second argument true for a row's copy (its flash
    /// shows the text, a code block's its length).
    /// </summary>
    public Action<string, bool>? CopyCode { get; set; }

    /// <summary>
    /// Whether a slash command's argument is a path its own file or folder list completes (2026-09-30): there a mention character stays
    /// the argument list's, since the command takes a bare path; anywhere else in a command's text a mention completes as in a
    /// message. The screen's <c>ChatScreen.TakesPathArgument</c>; null = none is. It is given the line up to the cursor, not the command's word
    /// (2026-12-14), so a sub-command such as <c>/code audit</c> is judged as itself.
    /// </summary>
    public Func<string, bool>? PathArgument { get; set; }

    /// <summary>
    /// A custom command's argument hint for the line up to the cursor (2026-12-23, the user's call, the completion review's #23): the screen's
    /// answer while the cursor is in a custom command's arguments (<c>/review &lt;subject&gt; ["style"]</c>), shown on the Hints bar while no list
    /// is open (<see cref="ScreenPane.SetArgumentHint"/>); null = none.
    /// </summary>
    public Func<string, string?>? ArgumentHint { get; set; }

    /// <summary>
    /// What a click on a picture strip tile does with its id (2026-09-28, the user's ask: a click selects it, a double-click
    /// selects and opens it): the screen highlights it and moves an open viewer to it; null = nothing. Called on every click
    /// on a tile, the first of a double-click included, ahead of the pairing.
    /// </summary>
    public Action<int>? SelectPicture { get; set; }

    /// <summary>What a click on the picture strip's close × does (2026-09-28, <see cref="ScreenPane.TryHitStripClose"/>): the screen puts the strip away until the 🎞️ brings it back; null = nothing.</summary>
    public Action? CloseStrip { get; set; }

    /// <summary>What a click on the picture strip's ‹ (−1) or › (+1) does (2026-10-10, <see cref="ScreenPane.TryHitStripArrow"/>): the screen steps the highlight as ← / → on an empty line do; null = nothing.</summary>
    public Action<int>? StepStrip { get; set; }

    /// <summary>What one click on a toolbar glyph does (2026-10-04, the UI review): the screen flashes the glyph's note on the hint row; null = nothing. The second click of a pair still ends the read.</summary>
    public Action<ScreenPane.ToolbarHit>? ToolbarNote { get; set; }

    /// <summary>What a click on the upper rule's 🎞️ does (2026-10-03, <see cref="ScreenPane.TryHitStripToggle"/>): the screen closes its strip, or brings the closed one back; null = nothing.</summary>
    public Action? ToggleStrip { get; set; }

    /// <summary>
    /// The picture behind an id (<see cref="ScreenPane.PictureAt"/>'s, the strip's and the transcript's alike) for a drag
    /// that ends on the input rows (2026-09-28, the user's ask: "drag one of the images from the ComfyUI picture strip on to
    /// the chat line to include the image in the prompt just like if we dragged it from the desktop or pasted it"): its
    /// file when it has one, its bytes when not. Null — no hook, or an id the screen does not know — and the drop is nothing.
    /// </summary>
    public Func<int, DroppedPicture?>? PictureFile { get; set; }

    /// <summary>
    /// What a dropped or pasted <c>.pdf</c> path becomes (2026-10-14, the PDF plan's phase 3): the screen's loader, which reads the file,
    /// checks it and starts its text's read in the background, answering the attachment at once (or the sentence why not, the path
    /// then staying text). Null — headless, a field, a test without one — and a PDF's path is text, as before.
    /// </summary>
    public Func<string, (ImageAttachment? Document, string? Error)>? DocumentLoader { get; set; }

    /// <summary>
    /// The sent line as the transcript keeps it, in <paramref name="style"/> (<see cref="UserLineStyle"/>) (2026-10-04, the UI review: always bold in the
    /// secondary colour until then, whatever a theme's <c>user</c> style said): <c>quiet</c> the glyph in <see cref="Theme.User"/> and the
    /// words in <see cref="Theme.Body"/>, <c>slab</c> the whole on <see cref="Theme.MenuHighlight"/>'s fill, <c>bold</c> the whole in
    /// <see cref="Theme.User"/>. A second line starts under the first's words. <paramref name="glyph"/> (2026-10-12) opens it,
    /// <see cref="UserGlyph"/>'s, <see cref="PromptGlyph"/> when null; the second line's indent is its width in spaces.
    /// </summary>
    public static string SubmittedMarkup(string text, string? style = null, string? glyph = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        glyph ??= PromptGlyph;
        string indent = glyph == PromptGlyph ? ContinuationIndent : new string(' ', TextCells.Width(glyph));
        string words = text.Replace("\n", "\n" + indent, StringComparison.Ordinal);
        return UserLineStyle.Resolve(style) switch
        {
            UserLineStyle.Bold => Theme.StyleMarkup(Theme.User, glyph + words),
            UserLineStyle.Slab => Theme.StyleMarkup(Theme.MenuHighlight, glyph + words),
            _ => Theme.StyleMarkup(Theme.User, glyph) + Theme.StyleMarkup(Theme.Body, words),
        };
    }

    /// <summary>
    /// What a sent line opens with in the transcript (2026-10-12, the user's ask): the user avatar and a space when there is one
    /// (<see cref="Settings.AppSettingsData.UserAvatar"/>, <see cref="Emojis.AvatarRules"/>; three cells), else <see cref="PromptGlyph"/>.
    /// With no user avatar but a <paramref name="model"/> one, the prompt takes three cells too (2026-12-28, <see cref="TranscriptRenderer.Marked"/>).
    /// The input row itself keeps <see cref="PromptGlyph"/>. Pure.
    /// </summary>
    public static string UserGlyph(string? avatar, string? model) =>
        Emojis.AvatarRules.Normalize(avatar) is { Length: > 0 } face ? face + " " : TranscriptRenderer.Marked(PromptGlyph, model);

    /// <summary>
    /// The previews of a sent line's collapsed pastes (<see cref="PasteBlocks.Previews"/>) as one
    /// text under it: a single block is its preview alone (it sits right under its label); two or
    /// more are each headed by their label, so the reader knows where one ends. Empty when there
    /// is nothing to show.
    /// </summary>
    public static string PreviewText(IReadOnlyList<(string Label, string Preview)> previews)
    {
        ArgumentNullException.ThrowIfNull(previews);
        if (previews.Count == 1)
        {
            return previews[0].Preview;
        }

        var text = new StringBuilder();
        foreach (var (label, preview) in previews)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append(label).Append('\n').Append(preview);
        }

        return text.ToString();
    }

    /// <summary>The transcript's preview under a sent line (<see cref="PreviewText"/>): every line under the glyph (<see cref="ContinuationIndent"/>), dim. Escaped.</summary>
    public static string PreviewMarkup(string preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return string.Concat("[", Theme.ToHex(Theme.Dim), "]", Markup.Escape(ContinuationIndent + preview.Replace("\n", "\n" + ContinuationIndent, StringComparison.Ordinal)), "[/]");
    }

    /// <summary>
    /// Reads one line. <paramref name="initialText"/> is shown and editable (settings fields);
    /// <paramref name="remember"/> false keeps the line out of <see cref="History"/>;
    /// <paramref name="allowEmpty"/> lets Enter submit an empty line (clearing a URL is a meaningful
    /// act in a settings field, and never in chat); <paramref name="pushToTalk"/>, when set, makes
    /// that key on an empty line return <see cref="InputResult.PushToTalk"/> (settings fields never
    /// pass it). <paramref name="wake"/>, when it fires, ends the row and returns
    /// <see cref="InputResult.WakeWord"/> with the draft; it is the wake-word listener's signal and
    /// never throws. <paramref name="alert"/> does the same with <see cref="InputResult.Alert"/> (a
    /// timer expired, or the spoken tail under the line ended and the loop re-arms the microphone;
    /// the wake wins when both fired, its hit is waiting and the alert keeps).
    /// <paramref name="escapeCancels"/> makes ESC end the read with <see cref="InputResult.Cancelled"/>
    /// at once, draft or not (a settings value: the saved one is kept); the chat line's ESC clears
    /// the draft first and cancels only from an empty row. <paramref name="multiline"/> is the chat
    /// line's paste rule (line breaks kept, long blocks behind a token); off, a paste is one paragraph.
    /// <paramref name="mentions"/> turns the @-mention list on (the chat line on the pane; null =
    /// off, every other read): an <c>@</c>word under the cursor lists the working directory's
    /// matches above the row (<see cref="MentionCompleter"/>); Up/Down move the highlight, Enter
    /// and Tab apply it — Enter never sends while the list is open — and ESC closes the list,
    /// the draft kept; the value says what applying a folder does. The list is derived from the
    /// draft after every edit, never from the key (a fast <c>@a</c> arrives as one paste), and
    /// closed by every exit of the read. What is sent is the literal text, <c>@path</c> included.
    /// The same switch turns on the command list (a <c>/</c>word at the start of the draft lists
    /// the base commands, <see cref="MentionCompleter.TryFindCommand"/>) and the argument list (the
    /// text after a <c>/</c>word, <see cref="MentionCompleter.TryFindArgument"/>: a skill name, on |
    /// off, a profile, a timer to stop …) when the line has their sources; a pick writes the word
    /// and a space, and a word typed in full closes its list so Enter sends
    /// (<see cref="MentionCompleter.Matches"/>).
    /// <paramref name="pastePreview"/> is how many lines of each collapsed paste the transcript shows
    /// under the sent line (<see cref="PasteBlocks.Preview"/>, drawn by <see cref="PreviewMarkup"/>);
    /// 0 keeps the label alone (every read but the chat line).
    /// <paramref name="softEscape"/> is asked on every ESC before the key does anything else, on
    /// this task: true means the key was spent (the screen stops the spoken tail with it) and the
    /// read goes on with the draft and any open list untouched; false or null is ESC as ever —
    /// close the list, clear the draft, or <see cref="InputResult.Cancelled"/> from an empty row.
    /// It never touches the console and never throws; a settings field never passes it.
    /// <paramref name="interrupt"/> is asked on a Ctrl+C with no selection to copy (2026-09-17), on
    /// this task, the same contract: true means the key was spent (the screen stops the spoken
    /// tail with it, or arms its two-press exit and shows the hint) and the read goes on with the
    /// draft and any open list untouched; false ends the read as <see cref="InputResult.Exit"/>;
    /// null (a settings field) makes the key ESC.
    /// <paramref name="intercept"/> is asked once per Enter with the text about to be sent (the
    /// pastes expanded), on this task, ahead of the transcript row and the history (2026-09-18):
    /// null means send as typed; a string means the line is swallowed — never committed, never
    /// remembered — and the string is the draft, the cursor at its end, the read going on. The hook
    /// may read the keys itself (the screen opens a pane on it: the typo intercept) since the read
    /// is not reading while it awaits; it gets <paramref name="cancellationToken"/>, never the wake
    /// or alert token, so an alert firing while it is up cannot decide the line. A settings field
    /// never passes it.
    /// The pane's hint row has a meaning (2026-09-18; under the <c>Mouse in menus</c> setting and
    /// a <c>hintDoubleClick</c> flag until 2026-09-21, on every read since — a menu's slot never
    /// draws the row, so its reads never see a hit): two left clicks on it within <see cref="DoubleClick.Interval"/>
    /// end the read as <see cref="InputResult.HintRow"/> with the draft (the screen opens the
    /// settings and reads again with it — nothing committed, nothing remembered); a first click there
    /// is nothing, and a key, a wheel notch or a click anywhere else ends the pair. A pair on the
    /// scroll's hint (<see cref="ScreenPane.HintZone.Scrolled"/>, later on 2026-09-18) never ends the
    /// read: it is the bottom again, as Ctrl+End, the draft kept. Under a menu's typed-value slot
    /// two left clicks off the pane (<see cref="ScreenPane.TryHitOutside"/>) are
    /// <see cref="ScreenPane.Dismiss"/> and the ESC key (later on 2026-09-18).
    /// <paramref name="beforeCommit"/> (2026-09-18) runs once per Enter that sends, after the intercept
    /// let the line through and ahead of the transcript row and the history — the screen wipes the
    /// welcome splash with it, so the sent line lands under the banner. An empty Enter and an
    /// intercepted line never reach it; a settings field never passes it.
    /// <paramref name="replay"/> (2026-09-18) is the events of a queued line — what the watcher took
    /// off its buffer while a reply ran, its Enter last — handled first, exactly as if typed now:
    /// the paste arm, the characters, the Enter arm with the intercept, the transcript row, the
    /// history. While any is pending the console and the wake / alert tokens are not looked at,
    /// so the line goes whole; a run without an Enter leaves its text as the draft and the read goes on.
    /// <paramref name="emptyArrow"/> (2026-09-19) is asked on a plain Left or Right — no Shift, Ctrl
    /// or Alt — over an empty draft (nothing to move, no selection to make), on this task, with −1
    /// for Left and +1 for Right: true means the key was spent (the screen turns the welcome splash
    /// to the previous or next picture; the pane's own draw puts the row back) and the read goes on;
    /// false or null is the key as ever, which on an empty draft is nothing. A settings field never passes it.
    /// <paramref name="emptyDelete"/> (2026-09-24, the user's ask) is asked the same way on a plain Delete over an
    /// empty draft, with whether the event just before it was a Delete it spent — the "twice in a row" is the
    /// line's to say, since the screen never sees the keys in between: true means the key was spent (the screen
    /// arms, or deletes the profile's splash picture on screen), false or null the key as ever.
    /// <paramref name="emptyEnter"/> (later still on 2026-09-24, the picture strip) is asked on an Enter that has nothing
    /// to send over an empty draft — a row of spaces is not asked (and <paramref name="allowEmpty"/> off): true means the key was spent (the screen opens the highlighted
    /// picture) and the read goes on; false or null the key as ever — the blank draft cleared.
    /// <paramref name="mask"/> (later on 2026-09-23, the SQL tab's <c>SQL set password</c>) draws every character as
    /// <see cref="MaskGlyph"/> — the cursor, the selection and the editing keys as ever — never remembers the line, and
    /// never copies a selection of it (Ctrl+C over one is the copy-failed notice, not the secret on the clipboard).
    /// <paramref name="editor"/> (2026-09-25) is the editor the read feeds: the chat line passes <see cref="Chat"/>, whose
    /// draft, cursor and tokens outlive the read (the key watcher edits them under a reply) and <paramref name="initialText"/>
    /// is ignored; null (every other read) starts a fresh one over <paramref name="initialText"/>. A sent line empties it.
    /// <paramref name="shortcuts"/> (2026-09-30, the user's ask) is the chat line's: a command chord (<see cref="Keys.ShortcutLine"/>:
    /// Ctrl+Alt+C, N or S, and the pane chords later that day) ends the read as <see cref="InputResult.Shortcut"/> with the draft, and the screen runs the command.
    /// Every other read leaves the chords alone.
    /// <paramref name="pushToTalkOverDraft"/> (2026-10-02, the chat line's under <c>STT destination</c> <c>draft</c>) lets the
    /// <paramref name="pushToTalk"/> key end the read with text on the row too, the draft kept in the editor; off, the key
    /// on a draft is ignored as ever.
    /// <paramref name="emptySpace"/> (2026-10-09, the user's ask: Space plays and pauses a <c>/read</c> reading) is asked on a
    /// plain Space over an empty draft, before the character is typed: true means the key was spent, false or null types the space as ever.
    /// <paramref name="take"/> (2026-10-09, the user's ask: <c>Queue mode</c> <c>manual</c> queues a message typed at the idle line) is asked
    /// once per Enter that would send, after the intercept let the line through and ahead of <paramref name="beforeCommit"/>, with the line
    /// as the watcher would hand it back (<see cref="SubmittedLine"/>): true means the screen took it — it is remembered as a sent line is,
    /// the row empties, nothing is committed and the read goes on; false or null sends it as ever. A masked read never asks it.
    /// <paramref name="button"/> (2026-12-26) is asked for a MIDI button's action the line can't do itself, on this task: whether a talk may listen over
    /// the draft (false: it said why not), an <c>esc</c> with neither a voice nor a list to end, and <c>play-pause</c>.
    /// <paramref name="refuseAttachment"/> (2027-01-01) is called in place of a picture or PDF landing on the line, pasted or dropped: the reader says why.
    /// Throws <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> fires.
    /// </summary>
    public async Task<InputResult> ReadAsync(string initialText = "", bool remember = true, bool allowEmpty = false, ConsoleKey? pushToTalk = null, CancellationToken cancellationToken = default, CancellationToken wake = default, CancellationToken alert = default, bool escapeCancels = false, bool multiline = false, MentionFolderAction? mentions = null, int pastePreview = 0, Func<bool>? softEscape = null, Func<bool>? interrupt = null, Func<string, CancellationToken, Task<string?>>? intercept = null, Action? beforeCommit = null, IReadOnlyList<InputEvent>? replay = null, Func<int, bool>? emptyArrow = null, bool mask = false, Func<bool, bool>? emptyDelete = null, Func<bool>? emptyEnter = null, Editor? editor = null, bool shortcuts = false, bool pushToTalkOverDraft = false, Func<bool>? emptySpace = null, Func<SubmittedLine, bool>? take = null, bool replayOneStep = false, Func<ButtonAction, bool>? button = null, Action? refuseAttachment = null)
    {
        ArgumentNullException.ThrowIfNull(initialText);

        // A MIDI button's Esc or command never closes a field being typed in (2026-12-28, the last-10 review's #42): what was typed went with it.
        using var pedal = escapeCancels ? _pane.SuppressPedal() : null;
        // The chat line's own editor carries its draft from read to read (2026-09-25); any other read starts one over initialText.
        var line = editor ?? new Editor(this, initialText);
        line.Begin(new ReadOptions(false, remember, allowEmpty, pushToTalk, escapeCancels, multiline, mentions, pastePreview, softEscape, interrupt, intercept, beforeCommit, emptyArrow, mask, emptyDelete, emptyEnter, shortcuts, pushToTalkOverDraft, emptySpace, take, button, refuseAttachment));

        using var linked = wake.CanBeCanceled || alert.CanBeCanceled ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, wake, alert) : null;
        var readToken = linked?.Token ?? cancellationToken;
        // A queued line's events, ahead of the console (2026-09-18).
        var pending = replay is { Count: > 0 } ? new Queue<InputEvent>(replay) : null;

        _pane.BeginInput(chat: ReferenceEquals(line, _chat));   // the input buttons only on the chat editor's row (review #43)
        _hintClicks.Reset();
        try
        {
            line.Redraw();

            while (true)
            {
                InputEvent? input;
                bool replayEnds = false;
                if (pending is { Count: > 0 })
                {
                    if (replayOneStep)
                    {
                        line.BeginQuietReplay();   // review #101: a /draft file or a photo's path is one undo step, not one per key
                    }

                    input = pending.Dequeue();
                    replayEnds = replayOneStep && pending.Count == 0;
                }
                else
                {
                    try
                    {
                        // A command chord in a typed value under its pane (2026-10-01, the user's ask: as everywhere else) is done
                        // in place, or every level closes through the ESC key's own path and the screen runs it
                        // (KeySource.ReadPaneInputAsync). The chat line's reads (shortcuts) take their chord as a result of their own.
                        input = shortcuts
                            ? await _keys.ReadInputAsync(readToken).ConfigureAwait(false)
                            : await _keys.ReadPaneInputAsync(_pane, readToken).ConfigureAwait(false);
                    }
                    catch (InvalidOperationException)
                    {
                        line.EndRow();
                        return new InputResult.EndOfInput();
                    }
                }

                if (input is null)
                {
                    line.EndRow();
                    cancellationToken.ThrowIfCancellationRequested();
                    if (wake.IsCancellationRequested)
                    {
                        return new InputResult.WakeWord(line.Text);
                    }

                    if (alert.IsCancellationRequested)
                    {
                        return new InputResult.Alert(line.Text);
                    }

                    return new InputResult.EndOfInput();
                }

                var fed = await line.FeedAsync(input, cancellationToken).ConfigureAwait(false);
                if (replayEnds)
                {
                    line.EndQuietReplay();
                }

                if (fed is EditOutcome.End end)
                {
                    return end.Result;
                }
            }
        }
        finally
        {
            // Every exit — Enter, ESC, the wake word, an alert, no keyboard, cancellation — takes the list with it.
            line.CloseList();
        }
    }

    /// <summary>
    /// The chat line's editor, one for the session (2026-09-25): the idle read passes it (<c>editor:</c>) and the key
    /// watcher feeds it under a reply, so the draft, its cursor and its tokens carry across a turn. See <see cref="Editor"/>.
    /// </summary>
    public Editor Chat => _chat ??= new Editor(this, "");

    private Editor? _chat;

    /// <summary>The line a live Enter hands back (2026-09-25): <paramref name="draftText"/> (trimmed, the token form) with its expansion, pictures and pane label.</summary>
    internal SubmittedLine Line(string draftText) =>
        new(draftText, _pastes.Expand(draftText).TrimEnd(), _pastes.ImagesIn(draftText), SubmittedLine.OneRow(_pastes.Display(draftText)));

    /// <summary>
    /// A line taken under a reply, sent at the idle line (2026-09-25; the queued events were replayed through a read
    /// before): <paramref name="beforeCommit"/>, then the transcript's <c>›</c> row with the start of each collapsed
    /// paste under it (<paramref name="pastePreview"/> lines) — the idle Enter's commit — and the result that Enter
    /// returns. The history has it already (<see cref="Editor.Accept"/>). The chat draft is untouched; the caller
    /// redraws it (<see cref="Editor.Redraw"/>), the commit having emptied the row.
    /// </summary>
    public InputResult.Submitted Send(SubmittedLine line, Action? beforeCommit = null, int pastePreview = 0)
    {
        ArgumentNullException.ThrowIfNull(line);
        beforeCommit?.Invoke();
        // A phone line's own › row (2026-11-16, #39): its labels and its typed text, since its draft holds no paste token for the photo.
        _pane.CommitInput(line.Shown ?? _pastes.Display(line.Draft), line.Shown is null ? PreviewText(_pastes.Previews(line.Draft, pastePreview)) : "");
        return new InputResult.Submitted(line.Text, line.Images);
    }

    /// <summary>
    /// What a paste becomes on the line (the text to insert; empty for nothing): the chat line (<paramref name="multiline"/>)
    /// keeps the block's line breaks, holds a long block behind a token and reads a dropped image file into one; a field
    /// takes one paragraph.
    /// </summary>
    private async Task<string> PasteBlockAsync(string pasted, bool multiline, bool command = false)
    {
        string block = multiline ? PasteText.Normalize(pasted) : PasteText.Flatten(pasted);
        if (block.Length == 0)
        {
            return "";
        }

        // A PDF is an attachment only on a message's line (2026-10-14, the PDF plan's gap 42): dropped on a /command line (/print, /open,
        // /pdf, /view, /read) it stays its path, as it always was, since a command keeps no attachment.
        bool documents = DocumentLoader is not null && !command;
        if (multiline && ImageFile.TryPastedPaths(block, out var paths, documents))
        {
            // One token per file, a space between; a file that cannot be read stays as its
            // path (the notice says why), so nothing dropped is lost from the line.
            var pieces = new List<string>(paths.Count);
            using (_pane.BeginBusy(paths.Count == 1 ? ReadingImage : ReadingImages(paths.Count)))
            {
                foreach (var path in paths)
                {
                    string? error = null;
                    if (documents && PdfFile.IsPdfPath(path))
                    {
                        // A PDF (2026-10-14): attached at once, its text read in the background; the send waits for it.
                        var (document, refused) = await Task.Run(() => DocumentLoader!(path)).ConfigureAwait(false);
                        if (document is not null)
                        {
                            pieces.Add(_pastes.AddDocument(document).ToString());
                            continue;
                        }

                        if (refused is not null)
                        {
                            _notices?.Notice(refused);
                        }

                        pieces.Add(_pastes.Literals(path));
                        continue;
                    }

                    var image = await Task.Run(() => ImageFile.Load(path, out error)).ConfigureAwait(false);
                    if (image is not null)
                    {
                        pieces.Add(_pastes.AddImage(image, sourcePath: path).ToString());
                    }
                    else
                    {
                        if (error is not null)
                        {
                            _notices?.Notice(error);
                        }

                        pieces.Add(_pastes.Literals(path));
                    }
                }
            }

            return string.Join(' ', pieces);
        }

        // A picture on a host nobody configured stays text, and the line says why (2026-10-22, review K7, the fix plan's D13).
        if (multiline && ImageFile.UnknownUncHost(block, documents) is { } host)
        {
            _notices?.Notice(Unc.UncText.PasteNotOpened(host));
        }

        // A private-use glyph left on the line is a literal token (2026-10-04): the draft never reads it as a paste; a held block keeps it as it is.
        return multiline && PasteBlocks.Collapses(block) ? _pastes.Add(block).ToString() : _pastes.Literals(block);
    }

    /// <summary>
    /// Where Home takes the cursor (2026-10-04, the UI review: the help said "line" and the key went to the draft's start): the start of
    /// the cursor's line of a multi-line draft (after the <c>'\n'</c> before it), or, already there, the draft's start. A one-line draft
    /// is unchanged: its start.
    /// </summary>
    public static int LineHome(string text, int cursor)
    {
        ArgumentNullException.ThrowIfNull(text);
        cursor = Math.Clamp(cursor, 0, text.Length);
        int start = cursor == 0 ? 0 : text.LastIndexOf('\n', cursor - 1) + 1;
        return start == cursor ? 0 : start;
    }

    /// <summary>Where End takes the cursor (2026-10-04): the end of the cursor's line (before the next <c>'\n'</c>), or, already there, the draft's end.</summary>
    public static int LineEnd(string text, int cursor)
    {
        ArgumentNullException.ThrowIfNull(text);
        cursor = Math.Clamp(cursor, 0, text.Length);
        int end = text.IndexOf('\n', cursor);
        end = end < 0 ? text.Length : end;
        return end == cursor ? text.Length : end;
    }

    /// <summary>Cells the text may use on a row of <paramref name="width"/> (after the glyph or the indent): one is kept spare so the last cell never triggers a pending wrap.</summary>
    public static int AvailableCells(int width) => Math.Max(1, width - TextCells.Width(PromptGlyph) - 1);

    /// <summary>
    /// The single-row layout (the pane-less console): the slice of <paramref name="text"/> to show
    /// in <paramref name="availableCells"/> cells so that the cursor (a UTF-16 index) is visible,
    /// and the cursor's cell within that slice. When the text fits it is returned whole. The slice
    /// never splits a wide character or a surrogate pair, and the cursor is kept at least one cell
    /// inside the right edge. The pane's own rows are <see cref="InputLayout.Wrap"/>.
    /// </summary>
    public static (string Visible, int CursorCell) Layout(string text, int cursor, int availableCells)
    {
        ArgumentNullException.ThrowIfNull(text);
        cursor = Math.Clamp(cursor, 0, text.Length);
        availableCells = Math.Max(1, availableCells);

        // A pasted line break has no row of its own here: it shows as a space.
        text = text.Replace('\n', ' ');
        if (TextCells.Width(text) <= availableCells)
        {
            return (text, TextCells.Width(text[..cursor]));
        }

        // Advance the start until the cells from it to the cursor leave room for the cursor itself.
        int start = 0;
        while (start < cursor && TextCells.Width(text[start..cursor]) > availableCells - 1)
        {
            TextCells.ElementWidth(text, start, out int len);
            start += len;
        }

        // Then take as many whole elements as fit.
        int end = start;
        int cells = 0;
        while (end < text.Length)
        {
            int w = TextCells.ElementWidth(text, end, out int len);
            if (cells + w > availableCells)
            {
                break;
            }

            cells += w;
            end += len;
        }

        return (text[start..end], TextCells.Width(text[start..cursor]));
    }
}

/// <summary>
/// A picture on the screen as a drop on the chat line reads it (2026-09-28, <see cref="InputLine.PictureFile"/>): its
/// <paramref name="Name"/>, the file it came from when there is one — read as a dropped file is — and its
/// <paramref name="Bytes"/> for when there is none, read as a clipboard picture is.
/// </summary>
public sealed record DroppedPicture(string Name, string? Path, byte[] Bytes);

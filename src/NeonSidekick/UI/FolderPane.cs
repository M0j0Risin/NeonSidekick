using NeonSidekick.Files;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>
/// How <see cref="FolderPane.BrowseAsync"/> reads the pane (2026-12-05: 🌳 Tree and 💎 Vault, <c>/tree</c> and <c>/browse</c> merged, the
/// user's ask): its strip label and hint; <see cref="Open"/> for Enter on a file (the line it answers on the path row, an error in the error
/// colour); <see cref="Delete"/> for Del (null: Del does nothing), its <c>Removed</c> taking the row out of the tree; <see cref="Mention"/>
/// the <c>@ mention</c> button and Alt+M; <see cref="ShowSizes"/> a file row's size; <see cref="ExpandCap"/> the rows ⊞ expand all stops at.
/// </summary>
public sealed record FolderBrowse(string Title, string Hint, Func<string, CancellationToken, Task<(string Line, bool Error)>> Open)
{
    public Func<string, CancellationToken, Task<(string Line, bool Error, bool Removed)>>? Delete { get; init; }

    public bool Mention { get; init; }

    public bool ShowSizes { get; init; }

    public int ExpandCap { get; init; } = 500;

    /// <summary>The strip's buttons: ⊟ and ⊞, then <c>@ mention</c> when <see cref="Mention"/>. Pure.</summary>
    public IReadOnlyList<string> Buttons => Mention
        ? [FolderText.CollapseAllButton, FolderText.ExpandAllButton, FolderText.MentionButton]
        : [FolderText.CollapseAllButton, FolderText.ExpandAllButton];
}

/// <summary>
/// The folder picker under <c>/cwd browse</c> (2026-09-21, the user's ask): a <see cref="FolderTree"/>
/// on the bottom pane — the strip with its one button, the highlighted node's path, then the
/// tree's visible rows in a viewport — read until a folder is chosen or the pane backs out.
/// Not a <see cref="MenuPane"/> page: that list is flat and spends ←/→ and Space on tabs and
/// toggles; here they open and close nodes. What the two share (the pointer row, the viewport,
/// the more row, the strip's layout and hit test, the double-click's pairing) is reused.
/// <para>
/// Keys: ↑/↓, PgUp/PgDn, Home/End move; → opens a node (or steps to its first child once open),
/// ← closes it (or steps to its parent once closed); Space toggles; Enter chooses the highlighted
/// folder; <c>-</c> collapses every node; a letter or digit jumps to the next name starting with
/// it; ESC and Ctrl+C choose nothing. Mouse (while the pane holds it): a left click on the
/// glyph's side of a row toggles that node, on the name moves the cursor there — a second on the
/// same row within <see cref="DoubleClick.Interval"/> toggles it too (Explorer's double-click,
/// the user's call later on 2026-09-21 over the app's double-click-picks: only Enter chooses, so
/// a folder is never picked by a slip of the mouse); one on the strip's button collapses all;
/// the × and two off the pane close; the wheel moves the cursor a row per notch.
/// </para>
/// <para>
/// <c>/browse</c> (2026-10-09, the user's ask) reads the same pane over a tree made <c>withFiles</c> (<see cref="BrowseAsync"/>): its own
/// title and hint, Enter on a file opening it (the line it answers on the path row, the pane staying), Enter on a folder its toggle.
/// Since 2026-12-05 that is <c>/tree</c>'s 🌳 Tree and <c>/vault</c>'s 💎 Vault (<see cref="FolderBrowse"/>): ⊞ expand all (<c>+</c>), the
/// files' sizes, Del deleting a row after the screen's question, and on 🌳 the <c>@ mention</c> button and Alt+M, which close the pane with
/// the row's path for the input line.
/// </para>
/// </summary>
public sealed class FolderPane
{
    /// <summary>The overlay rows above the first tree row: the strip and the path row.</summary>
    public const int HeaderRows = 2;

    private const int DefaultHeight = MenuPane.DefaultHeight;

    private readonly ScreenPane _pane;
    private readonly KeySource _keys;
    private readonly Action<bool>? _mouse;
    private readonly DoubleClick _clicks;
    private FolderTree? _tree;
    private int _cursor;
    private int _first;
    private int _shown;
    private string? _status;
    private bool _statusIsNote;
    private string _title = FolderText.Title;
    private string _hint = FolderText.Hint;
    private IReadOnlyList<string> _buttons = [FolderText.CollapseAllButton];
    private FolderBrowse? _browse;

    /// <param name="mouse">Takes (true) or hands back (false) the console's mouse; null when the screen has none to take.</param>
    public FolderPane(ScreenPane pane, KeySource keys, Action<bool>? mouse = null)
    {
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));
        _mouse = mouse;
        _clicks = new DoubleClick(pane.Time);
    }

    /// <summary>The pane can host the picker: the screen has the bottom pane.</summary>
    public bool Enabled => _pane.Enabled;

    /// <summary>The strip: the label and the one button, a dim bar before it. Pinned.</summary>
    public static string StripMarkup() => StripMarkup(FolderText.Title);

    /// <summary>The strip under <paramref name="title"/> with the picker's one button.</summary>
    public static string StripMarkup(string title) => StripMarkup(title, [FolderText.CollapseAllButton]);

    /// <summary>The strip under <paramref name="title"/> with <paramref name="buttons"/> (2026-12-05: 🌳's three, 💎's two). Pinned.</summary>
    public static string StripMarkup(string title, IReadOnlyList<string> buttons) => InfoPane.TabStripMarkup(title, [], -1, buttons, new HashSet<int>());

    /// <summary>Whether column <paramref name="x"/> of the strip is the button (<see cref="InfoPane.TabAt"/>'s layout). Pure.</summary>
    public static bool ButtonAt(int x) => ButtonAt(FolderText.Title, x);

    /// <summary>Whether column <paramref name="x"/> of the strip under <paramref name="title"/> is the button. Pure.</summary>
    public static bool ButtonAt(string title, int x) => ButtonAt(title, [FolderText.CollapseAllButton], x) == 0;

    /// <summary>Which of <paramref name="buttons"/> column <paramref name="x"/> of the strip is on; null for none. Pure.</summary>
    public static int? ButtonAt(string title, IReadOnlyList<string> buttons, int x) => InfoPane.TabAt(title, buttons, x);

    /// <summary>
    /// Shows <paramref name="tree"/> with row <paramref name="cursor"/> highlighted and reads
    /// keys until Enter (the highlighted node's full path), ESC, the token, or the end of input
    /// (null); on every path the pane is closed, or the one it opened over handed back (2026-10-14).
    /// </summary>
    /// <remarks><paramref name="fromLine"/> (2026-12-20): opened by a command, so the hint's Esc closes; over another pane it goes back to it.</remarks>
    public Task<string?> PickAsync(FolderTree tree, int cursor, CancellationToken cancellationToken, bool fromLine = false) =>
        RunAsync(tree, cursor, FolderText.Title, fromLine ? MenuFilter.Closing(FolderText.Hint) : FolderText.Hint, browse: null, cancellationToken);

    /// <summary>
    /// <c>/tree</c>'s and <c>/vault</c>'s reading of the pane (2026-10-09 as <c>/browse</c>, the user's ask; 2026-12-05 🌳 and 💎):
    /// <paramref name="tree"/> (made <c>withFiles</c>) with row <paramref name="cursor"/> highlighted, Enter on a file handing its full path
    /// to <see cref="FolderBrowse.Open"/> — the line it answers shown on the path row, in the error colour when <c>Error</c> — and the pane
    /// staying open, so another can be opened; Enter on a folder opens or closes it as Space does. Every other key is the picker's, plus
    /// <c>+</c>, Del and Alt+M. Answers the mentioned row's full path (a folder's ending in a separator), null on every other close; the
    /// pane is closed on every path, or the one it opened over handed back (2026-10-14).
    /// </summary>
    public Task<string?> BrowseAsync(FolderTree tree, int cursor, FolderBrowse browse, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(browse);
        return RunAsync(tree, cursor, browse.Title, browse.Hint, browse, cancellationToken);
    }

    private async Task<string?> RunAsync(FolderTree tree, int cursor, string title, string hint, FolderBrowse? browse, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tree);
        if (!Enabled)
        {
            throw new InvalidOperationException("The folder pane needs the bottom pane.");
        }

        _tree = tree;
        _title = title;
        _hint = hint;
        _browse = browse;
        _buttons = browse?.Buttons ?? [FolderText.CollapseAllButton];
        _cursor = Clamp(cursor);
        _first = 0;
        _status = null;
        _clicks.Reset();
        // The pane under this one, if any (2026-10-14: /settings' working-directory browse over its menu): handed back as it was
        // when this closes, its height and all, instead of the input line for a frame.
        var under = _pane.CurrentOverlay;
        _mouse?.Invoke(true);
        try
        {
            Show();
            while (true)
            {
                if (_pane.DismissedByChord)
                {
                    return null;   // pressed in a pane opened over this one (2026-12-19): this one closes too, and the chord runs
                }

                // A command chord (2026-10-01, the user's ask: as everywhere else) is done in place, or nothing is picked as
                // on ESC and the screen runs it (KeySource.ReadPaneInputAsync).
                var input = await _keys.ReadPaneInputAsync(_pane, cancellationToken).ConfigureAwait(false);
                if (input is null)
                {
                    return null;
                }

                if (input is InputEvent.Resize)
                {
                    Show();   // laid out at the window's new size with no key (2026-11-02, review P7-3)
                    continue;
                }

                if (input is InputEvent.Click click)
                {
                    if (click.Button != MouseButton.Left)
                    {
                        _clicks.Reset();
                        continue;
                    }

                    if (_pane.TryHitClose(click.X, click.Y))
                    {
                        return null;
                    }

                    if (!_pane.TryHitOverlay(click.X, click.Y, out int at))
                    {
                        // Two off the pane within the interval close it, like every pane's — on the
                        // same part (later on 2026-09-21), the dismiss keeping it for the screen's
                        // close-or-switch; a gap is nothing.
                        if (!_pane.TryHitOutside(click.X, click.Y))
                        {
                            _clicks.Reset();
                        }
                        else if (_clicks.Second(_pane.OutsideKey(click.X, click.Y), click.At))
                        {
                            _pane.Dismiss(click.X, click.Y);
                            return null;
                        }

                        continue;
                    }

                    if (at == 0)
                    {
                        _clicks.Reset();
                        switch (ButtonAt(_title, _buttons, click.X))
                        {
                            case 0:
                                CollapseAll();
                                break;
                            case 1:
                                ExpandAll();
                                break;
                            case 2 when Mentioned() is { } mention:
                                return mention;
                        }
                    }
                    else if (at - HeaderRows is int i && i >= 0 && i < _shown)
                    {
                        if (_pane.DropsStaleClick(click, at, _clicks))
                        {
                            continue;
                        }

                        int row = _first + i;
                        var node = tree.Visible[row];
                        if (click.X < FolderText.NameColumn(node.Depth))
                        {
                            // The glyph's side: the node opens or closes, the cursor comes along.
                            _clicks.Reset();
                            _cursor = row;
                            Toggle();
                        }
                        else
                        {
                            // The name: the cursor; a second click on the same row within the interval is Enter (2026-10-14, the user's
                            // ask: it opened or closed the node alone): the picker's pick, /tree's file opened, /tree's folder opened
                            // or closed. The picker's folders open and close on the glyph's side, Space and the arrows.
                            MoveTo(row);
                            if (_clicks.Second(row, click.At))
                            {
                                if (browse is null)
                                {
                                    return node.Path;
                                }

                                await EnterAsync(browse, cancellationToken).ConfigureAwait(false);
                            }
                        }
                    }
                    else if (at - HeaderRows == _shown && _shown < tree.Visible.Count)
                    {
                        // The more row (2026-10-14, the user's ask): its ▲ a page up, its ▼ (or the count after it) a page down, as the keys.
                        _clicks.Reset();
                        if (MenuPane.MoreStep(click.X, MenuPane.NoPointer, _first, _shown, tree.Visible.Count) is int dir)
                        {
                            MoveTo(Clamp(_cursor + dir * Math.Max(1, _shown)));
                        }
                    }
                    else
                    {
                        _clicks.Reset();
                    }

                    continue;
                }

                if (input is InputEvent.Drag or InputEvent.Release or InputEvent.Paste)
                {
                    // A jiggle between the two presses of a double-click keeps the pair, as does the release between
                    // them (2026-09-28, the button's release became an event); a paste has nowhere to land.
                    continue;
                }

                _clicks.Reset();
                if (input is InputEvent.Wheel wheel)
                {
                    MoveTo(Clamp(_cursor - wheel.Notches));
                    continue;
                }

                if ((input as InputEvent.Key)?.Info is not { } k || Keys.IsCancel(k) || Keys.IsInterrupt(k))
                {
                    return null;
                }

                if (k.Key == ConsoleKey.Enter)
                {
                    if (browse is null)
                    {
                        return tree.Visible.Count == 0 ? null : tree.Visible[_cursor].Path;
                    }

                    await EnterAsync(browse, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                // Alt+M (2026-12-05, the user's pick): the row as a mention, ahead of the letter jump, an Alt chord never typing a letter.
                if (browse is { Mention: true } && k.Key == ConsoleKey.M && (k.Modifiers & ConsoleModifiers.Alt) != 0 && (k.Modifiers & ConsoleModifiers.Control) == 0)
                {
                    if (Mentioned() is { } mention)
                    {
                        return mention;
                    }

                    continue;
                }

                if (browse?.Delete is { } delete && k.Key == ConsoleKey.Delete)
                {
                    await DeleteAsync(delete, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (browse is not null && k.KeyChar == FolderText.ExpandAllKey)
                {
                    ExpandAll();
                    continue;
                }

                if (k.KeyChar == ' ')
                {
                    Toggle();
                    continue;
                }

                if (k.KeyChar == FolderText.CollapseAllKey)
                {
                    CollapseAll();
                    continue;
                }

                switch (k.Key)
                {
                    case ConsoleKey.RightArrow: StepIn(); continue;
                    case ConsoleKey.LeftArrow: StepOut(); continue;
                    case ConsoleKey.DownArrow: MoveTo(Clamp(_cursor + 1)); continue;
                    case ConsoleKey.UpArrow: MoveTo(Clamp(_cursor - 1)); continue;
                    case ConsoleKey.Home: MoveTo(0); continue;
                    case ConsoleKey.End: MoveTo(Clamp(int.MaxValue)); continue;
                    case ConsoleKey.PageDown: MoveTo(Clamp(_cursor + Math.Max(1, _shown))); continue;
                    case ConsoleKey.PageUp: MoveTo(Clamp(_cursor - Math.Max(1, _shown))); continue;
                }

                if (k.KeyChar is not '\0' && !char.IsControl(k.KeyChar) && tree.JumpFrom(_cursor, k.KeyChar) is int jump && jump >= 0)
                {
                    MoveTo(jump);
                }
            }
        }
        catch (InvalidOperationException)
        {
            // No keyboard: the read ran dry, the pane closes.
            return null;
        }
        finally
        {
            _tree = null;
            _browse = null;
            _pane.RestoreOverlay(under);
            _mouse?.Invoke(false);
        }
    }

    private int Clamp(int row) => _tree is { Visible.Count: > 0 and var count } ? Math.Clamp(row, 0, count - 1) : 0;

    // The cursor onto another row: redrawn; the same row is nothing.
    private void MoveTo(int row)
    {
        if (row == _cursor)
        {
            return;
        }

        _cursor = row;
        Show();
    }

    // /tree's Enter, and a double-click on a name (2026-10-14): a file opened, its line on the path row in the error colour when it
    // failed; a folder opened or closed as Space does.
    private async Task EnterAsync(FolderBrowse browse, CancellationToken cancellationToken)
    {
        var tree = _tree!;
        if (tree.Visible.Count > 0 && tree.Visible[_cursor] is { IsFile: true } file)
        {
            var (line, error) = await browse.Open(file.Path, cancellationToken).ConfigureAwait(false);
            _status = line;
            _statusIsNote = !error;
            Show();
        }
        else
        {
            Toggle();
        }
    }

    // Del (2026-12-05, the user's ask): the screen checks, asks and deletes; a removed row leaves the tree, the cursor on the next row.
    private async Task DeleteAsync(Func<string, CancellationToken, Task<(string Line, bool Error, bool Removed)>> delete, CancellationToken cancellationToken)
    {
        var tree = _tree!;
        if (tree.Visible.Count == 0)
        {
            return;
        }

        var (line, error, removed) = await delete(tree.Visible[_cursor].Path, cancellationToken).ConfigureAwait(false);
        if (removed)
        {
            _cursor = Clamp(tree.Remove(_cursor));
        }

        _status = line.Length == 0 ? null : line;
        _statusIsNote = !error;
        Show();
    }

    // ⊞ expand all (2026-12-05): every folder opened up to the cap, the cursor kept on its node; a stop short said on the path row.
    private void ExpandAll()
    {
        var (row, stopped) = _tree!.ExpandAll(_cursor, _browse?.ExpandCap ?? int.MaxValue);
        _cursor = Clamp(row);
        if (stopped)
        {
            _status = FolderText.ExpandStoppedNote(_browse?.ExpandCap ?? 0);
            _statusIsNote = true;
        }

        Show();
    }

    // The mention (2026-12-05): the row's full path, a folder's ending in a separator; null on an empty tree. On the root row (2026-12-06, review
    // #50: the screen turned its path into no mention and the pane closed with nothing inserted) null too, with a note drawn at once: Alt+M's
    // null path and the button's are bare continues that draw nothing.
    private string? Mentioned()
    {
        var tree = _tree!;
        if (tree.Visible.Count == 0)
        {
            return null;
        }

        var node = tree.Visible[_cursor];
        if (node.Depth == 0)
        {
            _status = FolderText.RootNoMention;
            Show();
            return null;
        }

        return node.IsFile || Path.EndsInDirectorySeparator(node.Path) ? node.Path : node.Path + Path.DirectorySeparatorChar;
    }

    // Space, or a click on the glyph: the node opens or closes; a refused read leaves the notice.
    private void Toggle()
    {
        var tree = _tree!;
        if (tree.Visible.Count == 0)
        {
            return;
        }

        var node = tree.Visible[_cursor];
        if (node.Expanded)
        {
            tree.Collapse(_cursor);
        }
        else if (!tree.Expand(_cursor) && node.Denied)
        {
            _status = FolderText.DeniedNotice(node.Path);
        }

        Show();
    }

    // →: open the node, or step onto its first child once it is open.
    private void StepIn()
    {
        var tree = _tree!;
        if (tree.Visible.Count == 0)
        {
            return;
        }

        var node = tree.Visible[_cursor];
        if (node.Expanded)
        {
            MoveTo(Clamp(_cursor + 1));
            return;
        }

        Toggle();
    }

    // ←: close the node, or step onto its parent once it is closed.
    private void StepOut()
    {
        var tree = _tree!;
        if (tree.Visible.Count == 0)
        {
            return;
        }

        if (tree.Visible[_cursor].Expanded)
        {
            tree.Collapse(_cursor);
            Show();
            return;
        }

        if (tree.ParentOf(_cursor) is int parent && parent >= 0)
        {
            MoveTo(parent);
        }
    }

    private void CollapseAll()
    {
        _cursor = _tree!.CollapseAll(_cursor);
        _first = 0;
        Show();
    }

    /// <summary>The window less the toolbar's row (<see cref="ScreenPane.LayoutHeight"/>, 2026-09-21): what the pane's caps are counted over.</summary>
    private int Height => _pane.Profile.Height > 0 ? _pane.LayoutHeight : DefaultHeight;

    /// <summary>
    /// The pane laid out for the window: the strip, the path row, the rows in view, the more row. A status is on the upper rule, the path row staying
    /// (2026-12-30, <see cref="ScreenPane.FitsRule"/>); one too long for it takes the path row, cut to it, as every one did until then.
    /// </summary>
    private void Show()
    {
        var tree = _tree!;
        int count = tree.Visible.Count;
        int capacity = _pane.MenuContentRows(Height, 0) - HeaderRows;   // within Menus max height (2026-10-01)
        (_first, _shown) = MenuPane.Viewport(count, _cursor, capacity, _first);

        // One row, however narrow the window (2026-11-07, the code review): the rows' targets count HeaderRows.
        var lines = new List<IRenderable>(HeaderRows + _shown + 1) { new FittedMarkup(StripMarkup(_title, _buttons)) };
        var onRule = _status is { } said ? _pane.FitsRule(_statusIsNote ? MenuPane.NoticeKind.Notice : MenuPane.NoticeKind.Error, said) : null;
        string second = onRule is null && _status is { } status ? _statusIsNote ? TranscriptRenderer.NoticeMarkup(status) : TranscriptRenderer.ErrorMarkup(status)
            : count == 0 ? " "
            : FolderText.PathMarkup(tree.Visible[_cursor].Path);
        _status = null;
        _statusIsNote = false;
        lines.Add(new FittedMarkup(second));
        bool sizes = _browse?.ShowSizes == true;
        int rowCells = Math.Max(1, _pane.Profile.Width) - MenuPane.NoPointer.Length - 1;
        for (int i = 0; i < _shown; i++)
        {
            int r = _first + i;
            lines.Add(MenuPane.Row(FolderText.RowMarkup(tree.Visible[r], sizes, rowCells), r == _cursor));
        }

        if (_shown < count)
        {
            lines.Add(new Markup(Theme.DimMarkup(MenuPane.NoPointer + MenuPane.MoreHint(_first, _shown, count))));
        }

        // What's on show (2026-11-07): a row's path, so opening a folder leaves its own row the same.
        var targets = new List<OverlayTarget>(_shown);
        for (int i = 0; i < _shown; i++)
        {
            targets.Add(new OverlayTarget(HeaderRows + i, 0, Math.Max(1, _pane.Profile.Width) - 1, tree.Visible[_first + i].Path, _first + i == _cursor));
        }

        _pane.ShowOverlay(new Rows(lines), _hint, close: true, aim: new OverlayAim(_title, targets), message: onRule);
    }
}

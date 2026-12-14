using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>
/// The session's ComfyUI pictures as a strip over the pane's upper rule (later still on 2026-09-24, the user's ask: "a
/// small strip at the bottom … new images fall into the strip at the far left and push the older ones to the right").
/// The screen <see cref="Add"/>s each picture <c>generate_image</c> or <c>/comfy imagine</c> made — the newest at index 0, by
/// the file's creation time as the viewer orders them (2026-10-04), however late the screen gets to it —
/// and <see cref="ScreenPane"/> draws it (<see cref="Render"/>) <see cref="Rows"/> tall whenever the screen's provider
/// answers it. With the draft empty ← / → walk a highlight (<see cref="Step"/>): nothing is highlighted at first, the
/// first arrow takes the newest, → steps older, ← newer, and ← on the newest lets go (the user picked select-and-highlight
/// over a bare scroll). The highlight is an accent bar in the gap either side of the tile, so it costs no row. The
/// window of tiles drawn (<see cref="Window"/>) moves the least it must to keep the highlighted one whole. Thread-safe:
/// the screen adds from the turn's thread and steps from the line's, the pane renders under its own lock.
/// </summary>
public sealed class PictureStrip
{
    /// <summary>The strip's rows: a square picture is 12 × 12 pixels in half-blocks (the user's pick of 4 / 6 / 8).</summary>
    public const int Rows = 6;

    /// <summary>The widest a tile is drawn, in cells (a wide picture is cut to this and gets shorter than <see cref="Rows"/>).</summary>
    public const int MaxColumns = 24;

    /// <summary>The most pictures kept: past it the oldest goes (the screen's picture registry keeps its own for a double-click).</summary>
    public const int MaxPictures = 64;

    /// <summary>The least cells the strip is drawn in: one widest tile with its edge cells.</summary>
    public const int MinCells = MaxColumns + EdgeCells;

    /// <summary>The highlight's bars: left of the tile, right of it.</summary>
    public const string LeftBar = "▐";
    public const string RightBar = "▌";

    /// <summary>The marks in the edge cells when tiles are off to that side.</summary>
    public const string MoreLeft = "‹";
    public const string MoreRight = "›";

    // One cell before the first tile (its bar or the ‹), two after the last (its bar, then the ›).
    private const int LeadCells = 1;
    private const int TrailCells = 2;
    private const int EdgeCells = LeadCells + TrailCells;

    private readonly object _gate = new();
    // Newest first, by the file's creation time and then its path (Add).
    private readonly List<(ImageThumbnail Tile, int Id, DateTime CreatedUtc, string Path)> _entries = [];
    private int _selected = -1;
    private int _first;
    private int _version;
    private bool _closed;

    /// <summary>The order key of the picture added last (kept or not), for a picture without a file; null after <see cref="Clear"/>.</summary>
    private (DateTime CreatedUtc, string Path)? _lastAdded;

    /// <summary>
    /// Raised after every change the drawing shows (later on 2026-10-15, the Web UI's strip): a picture, the highlight, a step, a clear, a close or
    /// an open — after the lock is let go, on the thread that changed it (the turn's for an add, the line's for a step). A handler must not block.
    /// </summary>
    public event Action? Changed;

    /// <summary>The pictures held.</summary>
    public int Count
    {
        get { lock (_gate) { return _entries.Count; } }
    }

    /// <summary>The highlighted tile's index (0 = the newest), −1 for none.</summary>
    public int Selected
    {
        get { lock (_gate) { return _selected; } }
    }

    /// <summary>The highlighted picture's id (the screen's registry), or null.</summary>
    public int? SelectedId
    {
        get { lock (_gate) { return _selected >= 0 ? _entries[_selected].Id : null; } }
    }

    /// <summary>Bumped by every change the drawing shows — a picture, the highlight, a clear — so the pane's tick sees one.</summary>
    public int Version
    {
        get { lock (_gate) { return _version; } }
    }

    /// <summary>
    /// Whether the × on the strip's rule put it away (2026-09-28): the screen shows no strip while it is, and only
    /// <see cref="Open"/>, the upper rule's 🎞️ (2026-10-03), or a <see cref="Clear"/> (a new chat, whose first picture
    /// shows it) brings it back. Until 2026-10-10 the next <see cref="Add"/> opened it too ("the X to close is just until the
    /// next generation"); since then a closed strip stays closed through later pictures and goes on gathering them, so it is
    /// current when opened (the user's ask: it popped up again at every generation). Not the <c>ComfyUI › Picture strip</c>
    /// setting, which hides it for good; the pictures are kept either way.
    /// </summary>
    public bool Closed
    {
        get { lock (_gate) { return _closed; } }
    }

    /// <summary>The strip put away (its ×, or the upper rule's 🎞️ since 2026-11-25) until the 🎞️ or a clear (<see cref="Closed"/>), the highlight let go. Nothing with no pictures or already closed.</summary>
    public void Close()
    {
        lock (_gate)
        {
            if (_entries.Count == 0 || _closed)
            {
                return;
            }

            _closed = true;
            _selected = -1;
            _version++;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// A closed strip shown again (2026-10-03, the user's ask: the × had left no way back short of another picture; the upper
    /// rule's 🎞️ calls this while the strip is closed), as it stood with nothing highlighted. Nothing unless <see cref="Closed"/>.
    /// The highlight is let go here too (later on 2026-10-15): the Web UI's page may pick a picture while the strip is closed, and the strip
    /// still opens with nothing highlighted.
    /// </summary>
    public void Open()
    {
        lock (_gate)
        {
            if (!_closed)
            {
                return;
            }

            _closed = false;
            _selected = -1;
            _version++;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// A picture in its place by its file's creation time, <paramref name="createdUtc"/>, the newest at the left; the same time
    /// goes by <paramref name="path"/> (2026-10-04, the user's report: with <c>Botchat image async</c> a bot's picture reached the
    /// strip only when the chat drew it, after pictures made later had landed left of it — the viewer orders by the files, so
    /// the strip now does too, <c>ViewerState.Reset</c>'s key). The usual newest picture lands at the left as ever; past
    /// <see cref="MaxPictures"/> the oldest goes, the new one too if it is that. The newest picture lets the highlight go and takes
    /// the window back to the start, as ever. A late one placed further right (code review, 2026-10-04: it reset both for a tile
    /// drawn off-screen) keeps the highlight on its picture and the window on its tiles. Neither opens a closed strip since
    /// 2026-10-10 (<see cref="Closed"/>): it is gathered, and shown when the 🎞️ opens it. A picture a full strip does not keep
    /// changes nothing at all.
    ///
    /// <para>A picture whose file is not found (<paramref name="createdUtc"/> null: a resumed session's pictures after a <c>/cd</c>,
    /// or moved away) goes just newer than the picture added before it, so such pictures keep the conversation's order among
    /// the others; the first after a <see cref="Clear"/> is older than any. They took "now" until the second 2026-10-04 review,
    /// and went ahead of every file, among themselves by path.</para>
    /// </summary>
    public void Add(ImageThumbnail tile, int id, DateTime? createdUtc, string path)
    {
        ArgumentNullException.ThrowIfNull(tile);
        ArgumentNullException.ThrowIfNull(path);
        int version;
        lock (_gate)
        {
            version = _version;
            var created = createdUtc ?? (_lastAdded is { } last ? last.CreatedUtc.AddTicks(1) : DateTime.MinValue);
            _lastAdded = (created, path);
            Insert(tile, id, created, path);
            version = _version - version;
        }

        if (version != 0)
        {
            Changed?.Invoke();
        }
    }

    /// <summary><see cref="Add"/>'s placing, under the lock.</summary>
    private void Insert(ImageThumbnail tile, int id, DateTime createdUtc, string path)
    {
        int at = _entries.FindIndex(e => Older(e.CreatedUtc, e.Path, createdUtc, path));
        if (at < 0)
        {
            if (_entries.Count >= MaxPictures)
            {
                return;
            }

            at = _entries.Count;
        }

        _entries.Insert(at, (tile, id, createdUtc, path));
        if (_entries.Count > MaxPictures)
        {
            _entries.RemoveAt(_entries.Count - 1);
        }

        if (at == 0)
        {
            _selected = -1;
            _first = 0;
        }
        else
        {
            // The highlighted picture and the first tile drawn keep their pictures. The highlight on the oldest a full
            // strip just let go is let go with it.
            if (_selected >= at)
            {
                _selected = _selected + 1 < _entries.Count ? _selected + 1 : -1;
            }

            if (_first >= at && _first + 1 < _entries.Count)
            {
                _first++;
            }
        }

        _version++;
    }

    /// <summary>Whether the entry made at <paramref name="time"/> from <paramref name="path"/> is older than the one at <paramref name="thanTime"/> from <paramref name="thanPath"/>: the viewer's order, oldest first, the path breaking a tie.</summary>
    private static bool Older(DateTime time, string path, DateTime thanTime, string thanPath) =>
        time != thanTime ? time < thanTime : StringComparer.OrdinalIgnoreCase.Compare(path, thanPath) < 0;

    /// <summary>Every picture gone (a new session), and the strip no longer closed.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _lastAdded = null;
            if (_entries.Count == 0)
            {
                return;
            }

            _entries.Clear();
            _selected = -1;
            _first = 0;
            _closed = false;
            _version++;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// An arrow over the strip: <paramref name="delta"/> −1 for ←, +1 for →. Nothing highlighted, either arrow takes the
    /// newest; else → the next older (none past the oldest), ← the next newer, and ← on the newest lets go. False
    /// (the key is not spent) with no pictures.
    /// </summary>
    public bool Step(int delta)
    {
        lock (_gate)
        {
            if (_entries.Count == 0)
            {
                return false;
            }

            _selected = _selected < 0 ? 0 : Math.Clamp(_selected + Math.Sign(delta), -1, _entries.Count - 1);
            _version++;
        }

        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// The newest picture whose id <paramref name="isId"/> takes highlighted (2026-09-28, the viewer's keys: one file can be registered more than once, so the screen passes every id it has for it). True
    /// when the highlight moved; with no match false and the highlight left where it was (the user's call: a picture the
    /// strip does not hold is ignored).
    /// </summary>
    public bool Highlight(Func<int, bool> isId)
    {
        ArgumentNullException.ThrowIfNull(isId);
        lock (_gate)
        {
            int index = _entries.FindIndex(e => isId(e.Id));
            if (index < 0 || index == _selected)
            {
                return false;
            }

            _selected = index;
            _version++;
        }

        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Every picture whose id <paramref name="isId"/> takes, gone (later on 2026-10-15: a picture the Web UI deleted; one file can be registered more than
    /// once). The highlight keeps its picture when that stays, else is let go. True when any went.
    /// </summary>
    public bool Remove(Func<int, bool> isId)
    {
        ArgumentNullException.ThrowIfNull(isId);
        lock (_gate)
        {
            int? selectedId = _selected >= 0 && _selected < _entries.Count ? _entries[_selected].Id : null;
            if (_entries.RemoveAll(e => isId(e.Id)) == 0)
            {
                return false;
            }

            _selected = selectedId is { } kept ? _entries.FindIndex(e => e.Id == kept) : -1;
            _first = Math.Clamp(_first, 0, Math.Max(0, _entries.Count - 1));
            _version++;
        }

        Changed?.Invoke();
        return true;
    }

    /// <summary>Whether picture <paramref name="id"/> is in the strip (later on 2026-10-15: the Web UI serves and selects only the strip's).</summary>
    public bool Holds(int id)
    {
        lock (_gate)
        {
            return _entries.Exists(e => e.Id == id);
        }
    }

    /// <summary>The pictures' ids, newest first, and the highlighted one's (later on 2026-10-15, the Web UI's strip); one read under the lock.</summary>
    public (IReadOnlyList<int> Ids, int? Selected) Snapshot()
    {
        lock (_gate)
        {
            return (_entries.Select(e => e.Id).ToList(), _selected >= 0 ? _entries[_selected].Id : null);
        }
    }

    /// <summary>
    /// The tiles drawn in <paramref name="cells"/>: the first index and how many, from a window that started at
    /// <paramref name="first"/>. The highlighted one (<paramref name="selected"/>, −1 for none) is kept whole, the window
    /// moving the least it must; a window whose tail would all fit from an earlier start moves back (a wider window, a
    /// cleared highlight). At least one tile whenever there are any. Pure, pinned.
    /// </summary>
    public static (int First, int Count) Window(IReadOnlyList<int> widths, int selected, int first, int cells)
    {
        ArgumentNullException.ThrowIfNull(widths);
        if (widths.Count == 0)
        {
            return (0, 0);
        }

        first = Math.Clamp(first, 0, widths.Count - 1);
        if (selected >= 0 && selected < widths.Count)
        {
            if (selected < first)
            {
                first = selected;
            }

            while (first < selected && !Fits(widths, first, selected, cells))
            {
                first++;
            }
        }

        while (first > 0 && Fits(widths, first - 1, widths.Count - 1, cells))
        {
            first--;
        }

        int last = first;
        while (last + 1 < widths.Count && Fits(widths, first, last + 1, cells))
        {
            last++;
        }

        return (first, last - first + 1);
    }

    /// <summary>Whether the tiles <paramref name="from"/> to <paramref name="to"/> fit in <paramref name="cells"/> with the gaps and edge cells.</summary>
    private static bool Fits(IReadOnlyList<int> widths, int from, int to, int cells)
    {
        int used = EdgeCells + ImageStrip.Gap * (to - from);
        for (int i = from; i <= to; i++)
        {
            used += widths[i];
        }

        return used <= cells;
    }

    /// <summary>The strip at <paramref name="cells"/>, without where its arrows landed (<see cref="Render(RenderOptions, int, bool, out ValueTuple{int, int})"/>).</summary>
    public (List<SegmentLine> Lines, List<PictureSpan> Spans) Render(RenderOptions options, int cells, bool highlight) =>
        Render(options, cells, highlight, out _);

    /// <summary>
    /// The strip at <paramref name="cells"/>: exactly <see cref="Rows"/> lines — the window's tiles left to right, a
    /// shorter one sat on the strip's bottom, <see cref="ImageStrip.Gap"/> cells between — and where each tile landed
    /// (<see cref="PictureSpan"/>, the same on every line). With <paramref name="highlight"/> (the draft empty) the
    /// highlighted tile gets <see cref="LeftBar"/> and <see cref="RightBar"/> in the cells either side; the edge cells
    /// say <see cref="MoreLeft"/> / <see cref="MoreRight"/> on the middle row when tiles are off that side, and
    /// <paramref name="arrows"/> gives their columns (−1 for one not drawn): click targets since 2026-10-10 (the user's ask,
    /// a click on one is ← / → on an empty line, <see cref="Step"/>). Remembers the window for the next render.
    /// </summary>
    public (List<SegmentLine> Lines, List<PictureSpan> Spans) Render(RenderOptions options, int cells, bool highlight, out (int Left, int Right) arrows)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<(ImageThumbnail Tile, int Id, DateTime CreatedUtc, string Path)> shown;
        int selected;
        bool moreLeft;
        bool moreRight;
        lock (_gate)
        {
            var (first, count) = Window(_entries.Select(e => e.Tile.Width).ToList(), _selected, _first, cells);
            _first = first;
            shown = _entries.GetRange(first, count);
            selected = highlight && _selected >= first && _selected < first + count ? _selected - first : -1;
            moreLeft = first > 0;
            moreRight = first + count < _entries.Count;
        }

        var tiles = shown.Select(e => Segment.SplitLines(((IRenderable)e.Tile.ToCanvas()).Render(options, e.Tile.Width))).ToList();
        var spans = new List<PictureSpan>(shown.Count);
        int col = LeadCells;
        for (int t = 0; t < shown.Count; t++)
        {
            spans.Add(new PictureSpan(col, shown[t].Tile.Width, shown[t].Id));
            col += shown[t].Tile.Width + ImageStrip.Gap;
        }

        // ‹ in the lead cell; › after the last tile's bar cell.
        arrows = (moreLeft ? 0 : -1, moreRight && spans.Count > 0 ? spans[^1].Col + spans[^1].Width + 1 : -1);

        var lines = new List<SegmentLine>(Rows);
        int middle = Rows / 2;
        for (int row = 0; row < Rows; row++)
        {
            var line = new SegmentLine();
            line.Add(selected == 0 ? new Segment(LeftBar, Theme.Accent) : row == middle && moreLeft ? new Segment(MoreLeft, Theme.DimText) : new Segment(" "));
            for (int t = 0; t < shown.Count; t++)
            {
                // Bottom-aligned: a tile shorter than the strip starts that many rows down.
                var tileLines = tiles[t];
                int at = row - (Rows - tileLines.Count);
                if (at >= 0 && at < tileLines.Count)
                {
                    line.AddRange(tileLines[at]);
                }
                else
                {
                    line.Add(new Segment(new string(' ', shown[t].Tile.Width)));
                }

                line.Add(selected == t ? new Segment(RightBar, Theme.Accent) : new Segment(" "));
                if (t + 1 < shown.Count)
                {
                    line.Add(selected == t + 1 ? new Segment(LeftBar, Theme.Accent) : new Segment(" "));
                }
            }

            if (row == middle && moreRight)
            {
                line.Add(new Segment(MoreRight, Theme.DimText));
            }

            lines.Add(line);
        }

        return (lines, spans);
    }
}

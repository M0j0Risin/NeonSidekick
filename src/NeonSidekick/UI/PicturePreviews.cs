using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>What <see cref="PicturePreviews"/> has for a picture now.</summary>
internal enum PreviewState
{
    /// <summary>Nothing yet: a read waits for the cursor to rest, or runs.</summary>
    Reading,
    Picture,
    Unreadable,

    /// <summary>Its data is only in the cloud: never fetched for a preview.</summary>
    CloudOnly,
    Missing,
}

/// <summary>A preview as it can be drawn: a <see cref="PreviewState.Picture"/>'s lines, one per row, and its width in cells; none and 0 in any other state.</summary>
internal sealed record PicturePreview(PreviewState State, IReadOnlyList<IRenderable> Lines, int Width = 0)
{
    public static readonly PicturePreview Reading = new(PreviewState.Reading, []);
}

/// <summary>
/// The pictures a list shows beside its cursor (2026-12-19, the user's ask: <c>/favorites</c>' big preview): <see cref="Get"/> answers at once with
/// what is in memory, and while that is nothing reads the file once the cursor has rested on it for <see cref="Rest"/>, then says so through
/// <see cref="Ready"/>. Never a read on the caller's thread, none while an arrow key is held, at most <see cref="MaxReads"/> at a time (a file on
/// a dead share holds one, not the next picture's), and never a file whose data is only in the cloud. The last <see cref="Kept"/> stay, the
/// unreadable ones too, so a draw after a failure never asks again; a file written since is read again when the cursor next rests on it, the old
/// picture staying until then. Knows nothing of the list: a path and a box in, lines out.
/// </summary>
internal sealed class PicturePreviews : IDisposable
{
    /// <summary>How long the cursor rests on a picture before it is read.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(120);

    /// <summary>The previews kept, the least recently shown let go first.</summary>
    public const int Kept = 64;

    public const int MaxReads = 2;

    private readonly record struct Key(string Path, int Columns, int Rows);

    private readonly record struct Stamp(long Length, long Written);

    private sealed record Entry(Key Key, Stamp Stamp, PicturePreview Shown);

    private readonly Lock _lock = new();
    private readonly Dictionary<Key, LinkedListNode<Entry>> _entries = [];
    private readonly LinkedList<Entry> _order = [];   // the most recently shown first
    private readonly HashSet<string> _reading = new(StringComparer.Ordinal);
    private readonly Func<ImageThumbnail, IReadOnlyList<IRenderable>> _lines;
    private readonly Func<string, int, int, ImageThumbnail?> _read;
    private readonly Action<Action> _run;
    private readonly TimeProvider _time;
    private ITimer? _timer;
    private Key? _wanted;
    private bool _due;   // the cursor rested on _wanted and its file isn't looked at yet
    private bool _closed;

    /// <param name="lines">A picture split into its drawn lines, off the caller's thread, once per read.</param>
    /// <param name="time">The clock of <see cref="Rest"/>.</param>
    /// <param name="read">The reader (path, columns, rows), null for a picture it can't read; <see cref="ReadPicture"/> unless a test gives one.</param>
    /// <param name="run">What runs a read off the caller's thread; the thread pool unless a test gives one.</param>
    public PicturePreviews(Func<ImageThumbnail, IReadOnlyList<IRenderable>> lines, TimeProvider? time = null,
        Func<string, int, int, ImageThumbnail?>? read = null, Action<Action>? run = null)
    {
        _lines = lines ?? throw new ArgumentNullException(nameof(lines));
        _time = time ?? TimeProvider.System;
        _read = read ?? ReadPicture;
        _run = run ?? (work => _ = Task.Run(work));
    }

    /// <summary>Heard, on the reader's thread, when what <see cref="Get"/> last answered has changed. Null: nobody is drawing.</summary>
    public Action? Ready { get; set; }

    /// <summary>
    /// The preview of <paramref name="path"/> for a box of <paramref name="columns"/> × <paramref name="rows"/> cells, as memory has it: no file is
    /// touched here. Another picture than last time starts its rest; the same one, however often it is drawn, starts nothing.
    /// </summary>
    public PicturePreview Get(string path, int columns, int rows)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        var key = new Key(path, columns, rows);
        lock (_lock)
        {
            if (_closed)
            {
                return PicturePreview.Reading;
            }

            if (_wanted != key)
            {
                _wanted = key;
                _due = false;
                _timer?.Dispose();
                _timer = _time.CreateTimer(_ => Rested(key), null, Rest, Timeout.InfiniteTimeSpan);
            }

            if (!_entries.TryGetValue(key, out var node))
            {
                return PicturePreview.Reading;
            }

            _order.Remove(node);
            _order.AddFirst(node);
            return node.Value.Shown;
        }
    }

    /// <summary>The cursor is on no picture: nothing waits to be read.</summary>
    public void Leave()
    {
        lock (_lock)
        {
            _wanted = null;
            _due = false;
            _timer?.Dispose();
            _timer = null;
        }
    }

    private void Rested(Key key)
    {
        Action? start;
        lock (_lock)
        {
            if (_closed || _wanted != key)
            {
                return;
            }

            _due = true;
            start = Next();
        }

        if (start is not null)
        {
            _run(start);
        }
    }

    // The wanted picture's look, when it is due and there is room for it; under the lock. A file already being read waits for that read, so a stuck
    // one never takes both places.
    private Action? Next()
    {
        if (_closed || !_due || _wanted is not { } key || _reading.Count >= MaxReads || !_reading.Add(key.Path))
        {
            return null;
        }

        _due = false;
        var known = _entries.TryGetValue(key, out var node) ? node.Value : null;
        return () => Look(key, known);
    }

    private void Look(Key key, Entry? known)
    {
        Entry? found;
        try
        {
            found = Find(key, known);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Trace("Preview", $"No preview of {Path.GetFileName(key.Path)}: {ex.GetType().Name}: {ex.Message}");
            found = new Entry(key, default, new PicturePreview(PreviewState.Unreadable, []));
        }

        Action? ready = null;
        Action? start;
        lock (_lock)
        {
            _reading.Remove(key.Path);
            if (_closed)
            {
                return;
            }

            if (found is not null)
            {
                // Said only when what is drawn changes: else a draw after a failure would fail and be drawn again without end.
                bool changed = found.Shown.State == PreviewState.Picture || known?.Shown.State != found.Shown.State;
                Keep(found);
                ready = changed && _wanted == key ? Ready : null;
            }

            start = Next();
        }

        ready?.Invoke();
        if (start is not null)
        {
            _run(start);
        }
    }

    // The file as it is now, or null when it is as it was when known was read.
    private Entry? Find(Key key, Entry? known)
    {
        var file = new FileInfo(key.Path);
        if (!file.Exists)
        {
            return new Entry(key, default, new PicturePreview(PreviewState.Missing, []));
        }

        var stamp = new Stamp(file.Length, file.LastWriteTimeUtc.Ticks);
        if (WorkingDirectory.IsOffline(key.Path, file.Attributes))
        {
            return new Entry(key, stamp, new PicturePreview(PreviewState.CloudOnly, []));
        }

        if (known is { Shown.State: PreviewState.Picture or PreviewState.Unreadable } && known.Stamp == stamp)
        {
            return null;
        }

        return new Entry(key, stamp, _read(key.Path, key.Columns, key.Rows) is { } picture
            ? new PicturePreview(PreviewState.Picture, _lines(picture), picture.Width)
            : new PicturePreview(PreviewState.Unreadable, []));
    }

    private void Keep(Entry entry)
    {
        if (_entries.TryGetValue(entry.Key, out var old))
        {
            _order.Remove(old);
        }

        _entries[entry.Key] = _order.AddFirst(entry);
        while (_order.Count > Kept)
        {
            _entries.Remove(_order.Last!.Value.Key);
            _order.RemoveLast();
        }
    }

    /// <summary>
    /// <paramref name="path"/>'s picture for a box of <paramref name="columns"/> × <paramref name="rows"/> cells: its own bytes, shared (a program
    /// still writing it is never in the way) and held to the viewer's size limits, straight to the thumbnail. Null when it can't be read.
    /// </summary>
    public static ImageThumbnail? ReadPicture(string path, int columns, int rows)
    {
        ArgumentNullException.ThrowIfNull(path);
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
        {
            if (stream.Length is <= 0 or > Viewer.ViewerImage.MaxFileBytes)
            {
                return null;
            }

            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }

        return ImageThumbnail.ReadFile(bytes, Path.GetFileName(path), columns, rows);
    }

    /// <summary>The list closed: every preview let go, and a read that ends later does nothing.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _closed = true;
            _timer?.Dispose();
            _timer = null;
            _wanted = null;
            _entries.Clear();
            _order.Clear();
        }
    }
}

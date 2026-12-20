using NeonSidekick.Diagnostics;
using NeonSidekick.Files;

namespace NeonSidekick.Viewer;

/// <summary>A picture in a folder as it was last listed.</summary>
public sealed record FolderPicture(string Path, long Size, DateTime CreatedUtc)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// A folder's pictures kept up to date (2026-12-19, the picture folders' pane): listed off the caller's thread as the viewer lists them
/// (<see cref="ImageFile.IsImagePath"/>, the folder alone and nothing under it), newest first by creation time, and listed again when the folder
/// changes. A burst of changes (a run of renders) is one listing every <see cref="Gather"/>. <see cref="Changed"/> is heard on a pool thread.
/// </summary>
public sealed class PictureFolderList : IDisposable
{
    /// <summary>How long changes are gathered before the folder is listed again.</summary>
    public static readonly TimeSpan Gather = TimeSpan.FromMilliseconds(200);

    private readonly Lock _lock = new();
    private readonly TimeProvider _time;
    private readonly HashSet<string> _written = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _watcher;
    private ITimer? _timer;
    private IReadOnlyList<FolderPicture> _pictures = [];
    private int _asked;
    private int _shown;
    private bool _allWritten;
    private bool _closed;

    public PictureFolderList(string folder, TimeProvider? time = null)
    {
        Folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The folder's full path.</summary>
    public string Folder { get; }

    /// <summary>The pictures as last listed, newest first.</summary>
    public IReadOnlyList<FolderPicture> Pictures => Volatile.Read(ref _pictures);

    /// <summary>Heard once the folder has been listed again after a change.</summary>
    public Action? Changed { get; set; }

    /// <summary>The folder watched, then listed: a file that comes between the two is heard.</summary>
    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        await Task.Run(Watch, cancellationToken).ConfigureAwait(false);
        await ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The folder listed now, for a caller that just changed it.</summary>
    public Task ReadAsync(CancellationToken cancellationToken) => Task.Run(Read, cancellationToken);

    /// <summary>Whether <paramref name="path"/> was written since this was last asked of it: what was read of it is old.</summary>
    public bool TakeWritten(string path)
    {
        lock (_lock)
        {
            bool written = _allWritten || _written.Contains(path);
            _written.Clear();
            _allWritten = false;
            return written;
        }
    }

    /// <summary>
    /// <paramref name="folder"/>'s pictures, newest first (the viewer's order run backwards, a tie by name); empty, and logged, for a folder that can't be listed.
    /// </summary>
    public static IReadOnlyList<FolderPicture> List(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var found = new List<FolderPicture>();
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            {
                if (!ImageFile.IsImagePath(file.Name))
                {
                    continue;
                }

                try
                {
                    found.Add(new FolderPicture(file.FullName, file.Length, file.CreationTimeUtc));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Gone since the folder was read.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn("Viewer", $"Could not list {folder}: {ex.Message}");
        }

        return [.. found.OrderByDescending(p => p.CreatedUtc).ThenByDescending(p => p.Path, StringComparer.OrdinalIgnoreCase)];
    }

    private void Read()
    {
        int mine = Interlocked.Increment(ref _asked);
        var pictures = List(Folder);
        lock (_lock)
        {
            if (!_closed && mine > _shown)   // a slower listing begun earlier never replaces a newer one
            {
                _shown = mine;
                Volatile.Write(ref _pictures, pictures);
            }
        }
    }

    private void Watch()
    {
        try
        {
            var watcher = new FileSystemWatcher(Folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
            };
            watcher.Created += (_, e) => Heard(e.FullPath);
            watcher.Changed += (_, e) => Heard(e.FullPath);
            watcher.Deleted += (_, e) => Heard(e.FullPath);
            watcher.Renamed += (_, e) => Heard(e.FullPath, e.OldFullPath);
            watcher.Error += (_, e) =>
            {
                // Changes were lost (a burst past the buffer, or the folder itself went): list it again and trust nothing read before.
                DiagnosticLog.Warn("Viewer", $"Watching {Folder} failed: {e.GetException().Message}");
                Heard(null);
            };
            lock (_lock)
            {
                if (_closed)
                {
                    watcher.Dispose();
                    return;
                }

                _watcher = watcher;
            }

            watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or ObjectDisposedException)
        {
            DiagnosticLog.Warn("Viewer", $"Could not watch {Folder}: {ex.Message}");
        }
    }

    // A change to a picture (null: changes were lost). The first starts the gathering; the rest wait for the same listing, so a steady stream still shows.
    private void Heard(string? path, string? old = null)
    {
        if (path is not null && !ImageFile.IsImagePath(path) && (old is null || !ImageFile.IsImagePath(old)))
        {
            return;
        }

        lock (_lock)
        {
            if (_closed)
            {
                return;
            }

            if (path is null)
            {
                _allWritten = true;
            }
            else
            {
                _written.Add(path);
            }

            _timer ??= _time.CreateTimer(_ => Gathered(), null, Gather, Timeout.InfiniteTimeSpan);
        }
    }

    private void Gathered()
    {
        lock (_lock)
        {
            _timer?.Dispose();
            _timer = null;
            if (_closed)
            {
                return;
            }
        }

        Read();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        FileSystemWatcher? watcher;
        lock (_lock)
        {
            _closed = true;
            watcher = _watcher;
            _watcher = null;
            _timer?.Dispose();
            _timer = null;
        }

        Changed = null;
        watcher?.Dispose();
    }
}

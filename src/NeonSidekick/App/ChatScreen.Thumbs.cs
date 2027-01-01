using System.Collections.Concurrent;
using NeonSidekick.Comfy;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.App;

/// <summary>
/// The thumbnail browser's side of the chat (2026-10-04, the user's ask): <c>/view &lt;folder or picture&gt; --thumbs</c> (<c>/thumbs
/// &lt;folder&gt;</c> until later that day, folded into <c>/view</c> at the user's ask) and <c>/comfy thumbs</c> open it, and the chat is the hub that keeps it, the picture viewer and the console's picture strip on the same picture — a click in the
/// browser moves the viewer (<see cref="ThumbsPicked"/>), the viewer's keys and the strip's arrows move the browser
/// (<see cref="FollowThumbs"/>), and neither window's follow answers back, so nothing chases itself. The picture menu's attach and
/// print come here from the windows' threads (<see cref="AttachPicture"/>, <see cref="PrintPicture"/>), queued for the idle line,
/// which they wake; since 2026-12-07 (the user's asks) an attach and a ComfyUI input are taken by the live row under a reply too
/// (<see cref="TakeRowWork"/>), from the same queues, so nothing is lost or doubled when a reply ends between the two. What a menu row did
/// is a line in the chat (<see cref="PictureReported"/>).
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>The thumbnail browser's opener (<see cref="ThumbsWindow.Open"/>), a folder's full path and the picture to select; null where there is none.</summary>
    private readonly Action<string, string?>? _openThumbs;

    /// <summary>An open thumbnail browser moved to a picture quietly (<see cref="ThumbsWindow.Follow"/>); null where there is none.</summary>
    private readonly Action<string>? _followThumbs;

    /// <summary>The thumbnail browser closed, true when one was open (2026-10-04; a MIDI button's second press since 2026-12-29: <see cref="ThumbsWindow.Close"/>); null where there is none.</summary>
    private readonly Func<bool>? _closeThumbs;

    /// <summary>The viewer moved to a picture without the keyboard, opened when there is none (<see cref="PictureWindow.ShowQuietly"/>); null where there is none.</summary>
    private readonly Action<string>? _showInViewer;

    /// <summary>An open viewer moved to a picture without the keyboard, none opened (<see cref="PictureWindow.MoveOpen"/>, 2026-12-20); null where there is none.</summary>
    private readonly Action<string>? _moveViewer;

    // The attaches the windows' menus and /favorites asked for, for the idle line: each one replay (a picture's path pastes, a favorite's
    // notes between them, 2026-11-29); and the prints (full paths).
    private readonly ConcurrentQueue<IReadOnlyList<InputEvent>> _windowAttaches = new();
    private readonly ConcurrentQueue<string> _windowPrints = new();

    // The pictures the windows' menus asked to use as a ComfyUI input (2026-12-05), full paths, for the idle line.
    private readonly ConcurrentQueue<string> _windowComfyInputs = new();

    /// <summary>Whether a window's attach, print or ComfyUI input, or a favorites act left for the idle line, waits: the read is woken for it.</summary>
    private bool WindowWorkReady => !_windowAttaches.IsEmpty || !_windowPrints.IsEmpty || !_windowComfyInputs.IsEmpty || !_favoritesDeferred.IsEmpty;

    /// <summary>
    /// <c>/view &lt;folder or picture&gt; --thumbs</c> (<see cref="ViewThumbsFlag"/>; <c>/thumbs &lt;folder&gt;</c> until later on 2026-10-04):
    /// the folder resolved in the sandbox (as <c>/view</c>'s path), the browser opened on it (or the open one pointed at it and brought
    /// forward); a picture's path opens its folder with it selected. <see cref="HandleViewAsync"/> has refused an empty path already. Errors
    /// and the notices go through the flow sink, so it is safe under a reply. Any thread.
    /// </summary>
    private void OpenThumbsAt(string args)
    {
        string path = args.Trim().Trim('"');

        var files = ViewFiles(path);
        var outcome = files.Resolve(path, forWrite: false, out string full);
        if (outcome != FileOutcome.Ok)
        {
            _flow.Error(FileText.Error(outcome, files.Named(outcome, path), "view"));
            return;
        }

        bool folder = Directory.Exists(full);
        if (!folder && !File.Exists(full))
        {
            _flow.Error(FileText.Error(FileOutcome.Missing, files.Relative(full), "view"));
            return;
        }

        if (!folder && PdfFile.IsPdfPath(full))
        {
            // A PDF has no thumbnails (2026-10-14, the PDF plan's gap 64): here too, since a /view --thumbs under a reply comes straight here.
            _flow.Error(ViewPdfFlagsError);
            return;
        }

        if (!folder && !ImageFile.IsImagePath(full))
        {
            _flow.Error(FileText.Error(FileOutcome.NotAnImage, files.Relative(full), "view"));
            return;
        }

        OpenThumbs(folder ? full : Path.GetDirectoryName(full) ?? full, folder ? null : full);
    }

    /// <summary><c>/comfy thumbs</c>: the browser on the <c>comfy</c> folder, made when it is not there yet (<see cref="OpenViewer"/>'s twin). Any thread.</summary>
    private void OpenComfyThumbs() => OpenThumbsOn(Settings.AppSettingsData.ComfyFolderName);

    /// <summary>
    /// The browser on <paramref name="folderSetting"/>'s folder under the profile's images folder (<c>/comfy thumbs</c>; <c>/camera thumbs</c> and
    /// <c>/screen thumbs</c> since 2026-10-09), made when it is not there yet. Any thread. True when the browser opened (2026-10-20, the code
    /// review: <c>/splash thumbs</c>' note on the built-in pictures followed a refusal too).
    /// </summary>
    private bool OpenThumbsOn(string? folderSetting, WorkingDirectory? owner = null)
    {
        if (_openThumbs is null)
        {
            _flow.Error(ThumbsText.UnavailableHere);
            return false;
        }

        var outcome = ResolvePictureFolder(owner ?? _images, folderSetting, out string folder, out string full);
        if (outcome != FileOutcome.Ok)
        {
            _flow.Error(FileText.Error(outcome, folder, "watch"));
            return false;
        }

        try
        {
            Directory.CreateDirectory(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _flow.Error(ThumbsText.Failed(full, ex.Message));
            return false;
        }

        return OpenThumbs(full, null);
    }

    /// <summary>The browser on <paramref name="folder"/>, <paramref name="select"/> picked; true when it opened, else the error said.</summary>
    private bool OpenThumbs(string folder, string? select)
    {
        if (_openThumbs is null)
        {
            _flow.Error(ThumbsText.UnavailableHere);
            return false;
        }

        try
        {
            _openThumbs(folder, select);
            _flow.Notice(ThumbsText.Opened(folder));
            _flow.Notice(ThumbsText.KeysHere);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException or ArgumentException)
        {
            _flow.Error(ThumbsText.Failed(folder, ex.Message));
            return false;
        }
    }

    /// <summary>
    /// The picture the browser's user picked (a click, the keys, an edit's result; <see cref="ThumbsWindow.Picked"/>): an open viewer moved
    /// to it without the keyboard, and the strip's tile for it highlighted. None is opened (2026-12-20, the user's ask: a click only selects,
    /// a double-click or Enter opens the viewer, which the browser does itself); until then it was opened quietly. Any thread (the browser's).
    /// </summary>
    public void ThumbsPicked(string path, FavoriteSetOpen? set = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (set is not null && FavoritesMoveSet is { } moveSet)
        {
            try
            {
                moveSet(set);   // review #35: a pick in a set keeps the viewer on that set
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException or ArgumentException)
            {
                DiagnosticLog.Warn("Viewer", $"Could not move the viewer to {Path.GetFileName(path)}: {ex.Message}");
            }
        }
        else if (_moveViewer is { } move)
        {
            try
            {
                move(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException or ArgumentException)
            {
                DiagnosticLog.Warn("Viewer", $"Could not move the viewer to {Path.GetFileName(path)}: {ex.Message}");
            }
        }

        if (_effective().ComfyPictureStrip)
        {
            HighlightStrip(path);
        }

        PointAt(path);   // the browser's pick: a point for the page (later on 2026-10-15)
    }

    /// <summary>An open browser moved to <paramref name="path"/> quietly (the viewer's keys, the strip's arrows); nothing without one.</summary>
    private void FollowThumbs(string path)
    {
        if (_followThumbs is null)
        {
            return;
        }

        try
        {
            _followThumbs(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            DiagnosticLog.Warn("Viewer", $"Could not move the thumbnails to {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    /// <summary>
    /// The picture menu's Attach to the chat (<see cref="PictureMenu.Attach"/>): queued for the idle line, which pastes its path onto the
    /// line as <c>/camera</c>'s shot is (an <c>[Image #N]</c> and a space, the draft kept); the idle read is woken for it. Under a reply the
    /// live row takes it at once (2026-12-07, <see cref="TakeRowWork"/>), at the caret, so a queued message carries the picture. Any thread.
    /// </summary>
    public void AttachPicture(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        AttachPictures([(path, null)]);
    }

    /// <summary>
    /// Pictures for the line in one replay (2026-11-29, the picture favorites plan's phase 5): an optional heading, then each path's paste
    /// (the drop rule makes each its own token) and a space, its note after it as a text paste of its own (gap review G7: a short paste stays
    /// text you can edit). Queued for the idle line; any thread.
    /// </summary>
    public void AttachPictures(IReadOnlyList<(string Path, string? Note)> pictures, string? heading = null)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        if (pictures.Count == 0)
        {
            return;
        }

        _windowAttaches.Enqueue(AttachEvents(pictures, heading));
        SignalAlert();
    }

    /// <summary>The replay <see cref="AttachPictures"/> queues. Pure.</summary>
    internal static IReadOnlyList<InputEvent> AttachEvents(IReadOnlyList<(string Path, string? Note)> pictures, string? heading)
    {
        var space = new InputEvent.Key(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));
        var events = new List<InputEvent>();
        if (!string.IsNullOrWhiteSpace(heading))
        {
            events.Add(new InputEvent.Paste(heading.Trim()));
            events.Add(space);
        }

        foreach (var (path, note) in pictures)
        {
            events.Add(new InputEvent.Paste("\"" + path + "\""));
            events.Add(space);
            if (!string.IsNullOrWhiteSpace(note))
            {
                events.Add(new InputEvent.Paste(note.Trim()));
                events.Add(space);
            }
        }

        return events;
    }

    /// <summary>The picture menu's Print (<see cref="PictureMenu.Print"/>): queued for the idle line, which prints it as <c>/print</c> would. Any thread.</summary>
    public void PrintPicture(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _windowPrints.Enqueue(path);
        SignalAlert();
    }

    /// <summary>
    /// The picture menu's Use as ComfyUI input… (<see cref="PictureMenu.ComfyInput"/>, 2026-12-05): queued for the idle line, which picks the
    /// workflow and puts <c>/comfy imagine</c> on the line as <c>/favorites</c>' row does. Under a reply (2026-12-07, <see cref="TakeRowWork"/>) the
    /// picker opens over it and the pick fills the live row. Any thread.
    /// </summary>
    public void ComfyInputPicture(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _windowComfyInputs.Enqueue(path);
        SignalAlert();
    }

    /// <summary>What a picture menu row did (<see cref="PictureMenu.Reported"/>): a notice, or an error line. Any thread.</summary>
    public void PictureReported(string line, bool error)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (error)
        {
            _flow.Error(line);
        }
        else
        {
            _flow.Notice(line);
        }
    }

    // The idle loop's turn for the windows: a queued attach becomes the line's paste replay (one at a time, the next on the next
    // pass); the queued prints run now. Only at the idle line; under a reply the live row takes the attaches and ComfyUI inputs
    // (TakeRowWork, 2026-12-07), the prints and the favorites picks still wait for here.
    private async Task TakeWindowWorkAsync(CancellationToken cancellationToken)
    {
        while (_windowPrints.TryDequeue(out string? print))
        {
            await HandlePrintAsync("\"" + _files.Relative(print) + "\"", cancellationToken).ConfigureAwait(false);
        }

        while (_favoritesDeferred.TryDequeue(out var favorites))
        {
            await RunFavoritesPickAsync(favorites, cancellationToken).ConfigureAwait(false);   // a pane pick under a reply (2026-11-29)
        }

        if (_attachReplay is null && _draftReplay is null && _windowAttaches.TryDequeue(out var attach))
        {
            // Each path as a paste (the drop rule makes it the token), then a space, so what the user types next is a word apart.
            _attachReplay = attach;
        }
        else if (_attachReplay is null && _draftReplay is null && _windowComfyInputs.TryDequeue(out string? comfy))
        {
            // A ComfyUI input (2026-12-05) fills the line, so never in the middle of an attach's paste: one a pass, after it.
            await ComfyInputAsync(comfy, Path.GetFileName(comfy), _flow, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The live row's work under a reply (2026-12-07, the user's asks; <see cref="KeySource.TakeRowWork"/>): the next queued attach as a replay,
    /// else the next ComfyUI input as a pane phase (its workflow picker over the reply, the pick filling the row), one item a pass, with the
    /// idle line's own guard (no replay of its own waiting). From the same queues the idle line drains, so one never sees what the other took.
    /// Prints and deferred favorites picks still wait for the idle line. On the watch's task.
    /// </summary>
    private KeySource.RowWork? TakeRowWork()
    {
        if (_attachReplay is not null || _draftReplay is not null)
        {
            return null;
        }

        if (_windowAttaches.TryDequeue(out var attach))
        {
            return new KeySource.RowWork.Events(attach);
        }

        if (_windowComfyInputs.TryDequeue(out string? comfy))
        {
            // The mid-turn panes' token, read as the phase runs (2026-12-08, review fix #100): the reply's end, the exit or a profile switch closes
            // the picker as it closes every pane opened under a reply; None left it open for good.
            return new KeySource.RowWork.Phase(() => ComfyInputAsync(comfy, Path.GetFileName(comfy), _flow, _paneClose?.Token ?? CancellationToken.None));
        }

        return null;
    }

    // The strip's newest tile for the file highlighted and the pane redrawn (ViewerBrowsed's body, shared with ThumbsPicked).
    private void HighlightStrip(string path)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return;
        }

        var ids = new HashSet<int>();
        lock (_pictures)
        {
            for (int id = 0; id < _pictures.Count; id++)
            {
                if (_pictures[id].FullPath is { } own && string.Equals(Path.GetFullPath(own), full, StringComparison.OrdinalIgnoreCase))
                {
                    ids.Add(id);
                }
            }
        }

        if (ids.Count > 0 && _pictureStrip.Highlight(ids.Contains))
        {
            _pane.RedrawStrip();
        }
    }
}

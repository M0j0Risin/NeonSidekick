using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Images;
using static NeonSidekick.Viewer.ViewerNative;

namespace NeonSidekick.Viewer;

/// <summary>
/// The picture viewer window (2026-09-27, the user's ask: their FolderPictureViewer, a WinForms app, brought inside so the
/// ComfyUI › Picture strip can open it on the output folder and watch pictures arrive as they are generated). Not WinForms —
/// under NativeAOT that is only the unsupported <c>_SuppressWinFormsTrimError</c> opt-in and would move the app to
/// <c>net10.0-windows</c> — and not the other exe as a child (a process-start site and a second binary to ship), the
/// user's call: a plain Win32 window over <see cref="ViewerNative"/>, in this process on its own thread, decoded by the
/// WIC codecs the app already links (<see cref="ViewerImage"/>). One window per process: a second
/// <see cref="Open"/> points it at the folder and brings it forward. It dies with the app (<see cref="CloseAll"/>, and
/// its thread is a background one). Everything it decides is <see cref="ViewerState"/>'s, tested without a window; this
/// is the Windows layer, proven by the smoke's <c>viewer:window</c> (<see cref="Probe"/>) and by hand. The shown picture
/// drags out of it and is copied where it is dropped (2026-09-28, <see cref="PictureWindowDrag"/>, <c>viewer:drag</c>).
/// </summary>
public static class PictureWindow
{
    private static readonly Lock s_gate = new();
    private static PictureWindowThread? s_open;

    /// <summary>The camera's live window (2026-10-02, the user's call: a window of its own, never the picture viewer's), or null.</summary>
    private static PictureWindowThread? s_live;

    /// <summary>
    /// Whether the window wears the theme (later on 2026-09-27, the <c>Themed external windows</c> setting since 2026-10-03, <c>Themed image viewer</c> before): asked on the window's
    /// thread each time it opens or is focused. The app supplies it (<c>Program</c>, over the effective settings) — the viewer
    /// never reads settings itself; on until then.
    /// </summary>
    public static Func<bool> Themed { get; set; } = static () => true;

    /// <summary>
    /// The picture the user's own keys moved to (2026-09-28: the strip highlights it): ← / →,
    /// Home / End, and the picture shown after a double-Del — never a slide, an arriving picture, a retarget or a
    /// <see cref="Follow"/>, so the strip and the window cannot chase each other. Called on the window's thread with the full
    /// path; it must not block. The app supplies it (<c>Program</c>); nothing until then.
    /// </summary>
    public static Action<string>? Browsed { get; set; }

    /// <summary>
    /// Where the window was when it last closed (2026-09-28, the user's ask: "remember the screen position where it was last
    /// closed so it opens there the next time"; position only, the size stays <see cref="DefaultWidth"/> ×
    /// <see cref="DefaultHeight"/>): the top-left corner of its restored placement, in workspace coordinates — the pair
    /// <c>GetWindowPlacement</c> / <c>SetWindowPlacement</c> keeps, so the round trip is exact and Windows itself brings a
    /// corner left on a monitor that is gone back onto one. Asked on the window's thread as a new window is made; null
    /// (or nothing supplied) is Windows' own default place. The app supplies it (<c>Program</c>, over the settings).
    /// </summary>
    public static Func<(int X, int Y)?>? Position { get; set; }

    /// <summary>
    /// Told the corner <see cref="Position"/> will answer next, on the window's thread as it closes (Esc, the ×, Alt+F4, the
    /// app's own <see cref="CloseAll"/>): the restored placement's even when it closes maximized, minimized or full screen
    /// (then the window it was before F11). It must not block. The app supplies it (<c>Program</c>: the profile's
    /// <c>ViewerLeft</c> / <c>ViewerTop</c>); nothing until then.
    /// </summary>
    public static Action<int, int>? Placed { get; set; }

    /// <summary>
    /// Where the camera's live window was when it last closed (2026-10-02): <see cref="Position"/>'s twin for that window alone,
    /// so moving one never moves the other. The app supplies it (<c>Program</c>: the profile's <c>CameraWindowLeft</c> /
    /// <c>CameraWindowTop</c>); null is Windows' own default place.
    /// </summary>
    public static Func<(int X, int Y)?>? LivePosition { get; set; }

    /// <summary>Told the camera window's corner as it closes (<see cref="Placed"/>'s twin). It must not block.</summary>
    public static Action<int, int>? LivePlaced { get; set; }

    /// <summary>
    /// Whether a window can be opened here at all: on Windows, and on a Mac since 2026-10-07 (the windows over AppKit,
    /// <see cref="MacPictureWindows"/>) when the app's main thread is AppKit's and a window server is there to draw on
    /// (<see cref="AppKitHost.Enable"/>; not over SSH).
    /// </summary>
    public static bool IsAvailable => OperatingSystem.IsWindows() || (OperatingSystem.IsMacOS() && AppKitHost.IsEnabled);

    /// <summary>
    /// The window on <paramref name="folder"/> (a full path that exists): opened, or the open one pointed at it and brought
    /// forward. Throws <see cref="InvalidOperationException"/> with the reason when no window could be made.
    /// </summary>
    public static void Open(string folder) => OpenOn(folder, null);

    /// <summary><see cref="Open(string)"/>, brought forward or not (2026-10-13, the user's ask: a chord's open leaves the keyboard in the terminal).</summary>
    public static void Open(string folder, bool activate) => OpenOn(folder, null, activate);

    /// <summary>
    /// The window on the folder of <paramref name="picture"/> (a full path to a file that exists), held on that picture — a
    /// double-clicked one (2026-09-27, the user's call: clicks open the built-in viewer, not the app Windows registers).
    /// Opened, or the open one pointed at it and brought forward. Throws as <see cref="Open(string)"/> does.
    /// </summary>
    public static void OpenAt(string picture) => OpenAt(picture, activate: true);

    /// <summary>
    /// <see cref="OpenAt(string)"/>, brought forward or not: <paramref name="activate"/> false (2026-10-02, the camera's
    /// <c>post</c> preview) shows the window on the picture without taking the keyboard from the terminal, where the camera
    /// pane still waits for its keys.
    /// </summary>
    public static void OpenAt(string picture, bool activate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(picture);
        string folder = Path.GetDirectoryName(picture) ?? throw new ArgumentException($"{picture} has no folder", nameof(picture));
        OpenOn(folder, picture, activate);
    }

    /// <summary>
    /// The window on the whole folder of <paramref name="picture"/>, held on it, without the keyboard (2026-12-19, the picture folders' pane, which
    /// keeps it): a favorites set the window shows gives way to the folder, though it may hold the picture too. <paramref name="slides"/> starts
    /// the slide show from there; without it a running one stops, the pick being the user's (since 2026-12-20, the review series' #8, only the panes'
    /// own picks stop it: <see cref="OpenPicked"/>). Throws as <see cref="Open(string)"/> does.
    /// </summary>
    public static void OpenFolderQuietly(string picture, bool slides)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(picture);
        string folder = Path.GetDirectoryName(picture) ?? throw new ArgumentException($"{picture} has no folder", nameof(picture));
        OpenOn(folder, picture, activate: false, whole: true, slides, stopSlides: !slides);
    }

    /// <summary>
    /// One picture picked in the <c>/favorites</c> pane (2026-12-20, the review series' #8): <see cref="OpenAt(string, bool)"/> without the keyboard,
    /// and a running slide show stopped, since its next slide would take the pick away. Any other quiet open (a camera shot, the watch's, <c>/screen</c>'s,
    /// the chord's open behind) leaves a show running. Throws as <see cref="Open(string)"/> does.
    /// </summary>
    public static void OpenPicked(string picture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(picture);
        string folder = Path.GetDirectoryName(picture) ?? throw new ArgumentException($"{picture} has no folder", nameof(picture));
        OpenOn(folder, picture, activate: false, stopSlides: true);
    }

    /// <summary>
    /// The camera's live picture (2026-10-02, the camera's <c>live</c> preview and <c>/camera live</c>) in a window of its own —
    /// since later that day (the user's call), never the picture viewer's, so the two never take each other's window and both
    /// can be open: the live window already open is handed the new use (the old one told it ended), or a new one is made at
    /// <see cref="PictureWindowThread.LiveWidth"/> × <see cref="PictureWindowThread.LiveHeight"/> where it last closed
    /// (<see cref="LivePosition"/>), shown without taking the keyboard. <paramref name="closed"/> runs (on the window's thread)
    /// when the user closes the window or another use takes it over; the use's end closes the window. Throws as
    /// <see cref="Open(string)"/> does.
    /// </summary>
    public static ILiveView ShowLive(string title, Action closed)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(closed);
        if (OperatingSystem.IsMacOS() && AppKitHost.IsEnabled)
        {
            return MacLiveWindows.Show(title, closed);   // the camera's live window over AppKit (2026-10-07)
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(ViewerText.UnavailableHere);
        }

        var view = new LiveView(title, closed);
        lock (s_gate)
        {
            if (s_live is { Alive: true } live && live.StartLive(view))
            {
                view.Window = live;
                return view;
            }

            var window = new PictureWindowThread(null, null, view);
            view.Window = window;
            window.Start();
            s_live = window;
        }

        return view;
    }

    /// <summary>
    /// A favorites set in the viewer (2026-11-29, the picture favorites plan's phase 4b): opened, or the open window pointed at it and brought
    /// forward, in the set's order, held on <see cref="FavoriteSetOpen.Select"/> (else the set's first), the slide show started when
    /// <see cref="FavoriteSetOpen.Slides"/>, the keyboard left where it is when <see cref="FavoriteSetOpen.Quiet"/>. No watcher: the set is listed again
    /// when the favorites change. Throws as <see cref="Open(string)"/> does.
    /// </summary>
    public static void OpenSet(FavoriteSetOpen set)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (!IsAvailable)
        {
            throw new PlatformNotSupportedException(ViewerText.UnavailableHere);
        }

        if (OperatingSystem.IsMacOS())
        {
            MacPictureWindows.OpenSet(set);
            return;
        }

        lock (s_gate)
        {
            if (s_open is { Alive: true } open && open.RetargetSet(set, activate: !set.Quiet))
            {
                return;
            }

            var window = new PictureWindowThread(null, activate: !set.Quiet, set: set);
            window.Start();
            s_open = window;
        }
    }

    private static void OpenOn(string folder, string? select, bool activate = true, bool whole = false, bool slides = false, bool stopSlides = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!IsAvailable)
        {
            throw new PlatformNotSupportedException(ViewerText.UnavailableHere);
        }

        if (OperatingSystem.IsMacOS())
        {
            MacPictureWindows.Open(folder, select, activate, slides: slides, stopSlides: stopSlides);   // a Mac's window always leaves a set for a folder
            return;
        }

        lock (s_gate)
        {
            if (s_open is { Alive: true } open && open.Retarget(folder, select, activate, whole: whole, slides: slides, stopSlides: stopSlides))
            {
                return;
            }

            var window = new PictureWindowThread(folder, select, activate: activate, slides: slides);
            window.Start();
            s_open = window;
        }
    }

    /// <summary>
    /// The open window moved to <paramref name="picture"/> (a full path) without being brought forward (2026-09-28, the strip's
    /// arrows and a click on one of its tiles): only a window on that picture's folder, and only a
    /// file that exists. Nothing without a window — this never opens one.
    /// </summary>
    public static void Follow(string picture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(picture);
        if (OperatingSystem.IsMacOS())
        {
            MacPictureWindows.Follow(picture);
            return;
        }

        lock (s_gate)
        {
            if (s_open is { Alive: true } open)
            {
                open.Follow(picture);
            }
        }
    }

    /// <summary>
    /// The favorites changed (2026-11-29, <see cref="Favorites.PictureFavorites.Changed"/>, any thread): the open viewer reads its ★ again.
    /// Nothing without one.
    /// </summary>
    public static void FavoritesChanged()
    {
        if (OperatingSystem.IsMacOS())
        {
            MacPictureWindows.FavoritesChanged();
            return;
        }

        lock (s_gate)
        {
            if (s_open is { Alive: true } open)
            {
                open.FavoritesChanged();
            }
        }
    }

    /// <summary>
    /// The viewer moved to <paramref name="picture"/> (a full path) without taking the keyboard (2026-10-04): an open one as
    /// <see cref="MoveOpen"/> does, one opened quietly when there is none. The model's <c>open</c> (2026-10-11); a click in the thumbnail
    /// browser was the first user of it, and only moves an open one since 2026-12-20.
    /// </summary>
    public static void ShowQuietly(string picture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(picture);
        if (!IsAvailable)
        {
            throw new PlatformNotSupportedException(ViewerText.UnavailableHere);
        }

        string folder = Path.GetDirectoryName(picture) ?? throw new ArgumentException($"{picture} has no folder", nameof(picture));
        if (OperatingSystem.IsMacOS())
        {
            MacPictureWindows.ShowQuietly(picture, folder);
            return;
        }

        lock (s_gate)
        {
            if (MoveOpenLocked(picture, folder))
            {
                return;
            }

            var window = new PictureWindowThread(folder, picture, activate: false);
            window.Start();
            s_open = window;
        }
    }

    /// <summary>
    /// An open viewer moved to <paramref name="picture"/> (a full path) without taking the keyboard (2026-12-20, the user's ask: a single
    /// click in the thumbnail browser only selects, a double-click opens the viewer): <see cref="Follow"/> when it shows that folder, pointed
    /// at the folder quietly — not raised over the window the click came from — when it shows another. Nothing without one.
    /// </summary>
    public static void MoveOpen(string picture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(picture);
        string folder = Path.GetDirectoryName(picture) ?? throw new ArgumentException($"{picture} has no folder", nameof(picture));
        if (OperatingSystem.IsMacOS())
        {
            MacPictureWindows.MoveOpen(picture, folder);
            return;
        }

        lock (s_gate)
        {
            MoveOpenLocked(picture, folder);
        }
    }

    // The open window moved to the picture quietly, under s_gate; false without one, or with one that has just gone.
    private static bool MoveOpenLocked(string picture, string folder) =>
        s_open is { Alive: true } open
        && (string.Equals(open.ShownFolder, folder, StringComparison.OrdinalIgnoreCase)
            ? open.Follow(picture)
            : open.Retarget(folder, picture, activate: false, raise: false));

    /// <summary>
    /// An open viewer moved to a favorites set's picture without taking the keyboard (review #35, 2026-11-29: a click in the thumbnails on a
    /// set): moved within it when the viewer shows that set, else pointed at the set quietly. Nothing without one (2026-12-20, as
    /// <see cref="MoveOpen"/>; it opened one until then).
    /// </summary>
    public static void MoveOpenSet(FavoriteSetOpen set)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (OperatingSystem.IsMacOS())
        {
            MacPictureWindows.MoveOpenSet(set);
            return;
        }

        lock (s_gate)
        {
            if (s_open is { Alive: true } open)
            {
                open.RetargetSet(set, activate: false, raise: false);
            }
        }
    }

    /// <summary>
    /// A category renamed (<paramref name="to"/>) or deleted (null) in the pane (review #41, 2026-11-29): an open viewer showing set
    /// <paramref name="from"/> follows it, a deleted one showing every favorite. Nothing without one.
    /// </summary>
    public static void SetRenamed(string from, string? to)
    {
        ArgumentNullException.ThrowIfNull(from);
        if (OperatingSystem.IsMacOS())
        {
            MacPictureWindows.SetRenamed(from, to);
            return;
        }

        lock (s_gate)
        {
            if (s_open is { Alive: true } open)
            {
                open.SetRenamed(from, to);
            }
        }
    }

    /// <summary>
    /// The picture viewer closed and waited for briefly, the camera's window left as it is (later on 2026-10-02, the user's ask:
    /// Ctrl+Alt+U closes the viewer it opened). True when one was open, false when there was none or the user had closed it already.
    /// </summary>
    public static bool CloseViewer()
    {
        if (OperatingSystem.IsMacOS())
        {
            return AppKitHost.IsRunning && MacPictureWindows.CloseViewer();
        }

        PictureWindowThread? open;
        lock (s_gate)
        {
            open = s_open;
            s_open = null;
        }

        bool alive = open is { Alive: true };
        open?.Close();
        return alive;
    }

    /// <summary>
    /// The viewer closed when it shows a favorites set (2026-11-29, gap review G30: a profile switch, the set being the last profile's); true
    /// when one was closed. A folder's window stays.
    /// </summary>
    public static bool CloseSet()
    {
        if (OperatingSystem.IsMacOS())
        {
            return AppKitHost.IsRunning && MacPictureWindows.CloseSet();
        }

        PictureWindowThread? open;
        lock (s_gate)
        {
            if (s_open is not { Alive: true, ShowsSet: true })
            {
                return false;
            }

            open = s_open;
            s_open = null;
        }

        open.Close();
        return true;
    }

    /// <summary>
    /// Whether the camera's live window is gone, waited for up to <paramref name="timeout"/> (2026-12-20, the review series' #1): a live use's end
    /// only posts its close, and the close writes the window's place, so <c>/window reset</c> waits for it before forgetting the places. True
    /// with no live window; on a Mac, once the main thread has run the posted end.
    /// </summary>
    public static bool WaitLiveClosed(TimeSpan timeout)
    {
        if (OperatingSystem.IsMacOS())
        {
            return !AppKitHost.IsEnabled || MacLiveWindows.WaitClosed();
        }

        PictureWindowThread? live;
        lock (s_gate)
        {
            live = s_live;
        }

        return live is null || live.WaitEnded(timeout);
    }

    /// <summary>The open windows closed — the picture viewer and the camera's — each waited for briefly; nothing without one.</summary>
    public static void CloseAll()
    {
        if (OperatingSystem.IsMacOS())
        {
            // The host closes the Mac's at the run's end, while its loop still runs; after it, nothing is open.
            if (AppKitHost.IsRunning)
            {
                MacPictureWindows.CloseViewer();
            }

            return;
        }

        PictureWindowThread? open;
        PictureWindowThread? live;
        lock (s_gate)
        {
            open = s_open;
            live = s_live;
            s_open = null;
            s_live = null;
        }

        open?.Close();
        live?.Close();
    }

    /// <summary>
    /// <c>viewer:window</c> for the smoke: the class registered, a hidden window made, a private message sent through the
    /// <c>[UnmanagedCallersOnly]</c> window procedure and answered, the window destroyed. Proves the imports and the
    /// callback in the published exe without showing anything. The terminal's window is looked up first (2026-10-03,
    /// <see cref="TerminalHandoff.Remember"/>), so its kernel32/user32 imports bind here too.
    /// </summary>
    public static (bool Ok, string Detail) Probe()
    {
        if (OperatingSystem.IsMacOS())
        {
            return MacPictureWindows.Probe();
        }

        if (!IsAvailable)
        {
            return (true, "skipped: not Windows");
        }

        TerminalHandoff.Remember();
        return PictureWindowThread.Probe();
    }
}

/// <summary>One viewer window and the thread that pumps its messages (<see cref="PictureWindow"/>).</summary>
internal sealed unsafe class PictureWindowThread : ILiveWindow
{
    private const uint ChangedMessage = WmApp + 1;
    private const uint LoadedMessage = WmApp + 2;
    private const uint RetargetMessage = WmApp + 3;
    private const uint FollowMessage = WmApp + 4;
    private const uint LiveStartMessage = WmApp + 5;
    private const uint LiveFrameMessage = WmApp + 6;
    private const uint LiveEndMessage = WmApp + 7;
    private const uint MenuChosenMessage = WmApp + 8;
    private const uint ProbeMessage = WmApp + 9;
    private const uint EditedMessage = WmApp + 10;
    private const uint FavoritesMessage = WmApp + 11;
    private const uint PostedMessage = WmApp + 12;   // actions posted to the thread (review #65's relist, #41's rename)
    private static readonly IntPtr ProbeAnswer = new(0x5EE);
    private static readonly IntPtr DebounceTimer = new(1);
    private static readonly IntPtr DeleteArmTimer = new(2);
    private static readonly IntPtr SlideTimer = new(3);
    private static readonly IntPtr NavFadeTimer = new(4);   // the arrows fading in or out (2026-10-03)

    /// <summary>The wait after a folder change before the picture is read: a burst of events is one load (FolderPictureViewer's 250 ms).</summary>
    public const uint DebounceMilliseconds = 250;

    /// <summary>The window's size at 96 DPI before the user changes it (FolderPictureViewer's).</summary>
    public const int DefaultWidth = 1024;
    public const int DefaultHeight = 768;

    /// <summary>The camera window's size at 96 DPI (2026-10-02): 16:9, a webcam's shape.</summary>
    public const int LiveWidth = 960;
    public const int LiveHeight = 540;

    private static readonly Lock s_classGate = new();
    private static IntPtr s_className;
    private static ushort s_atom;
    private static IntPtr s_hand;   // the cursor over an arrow (2026-10-03), the system's shared one

    private readonly ViewerState _state = new() { IsFavorite = PictureMenu.IsFavorite, Protects = PictureMenu.Protects };
    private readonly ConcurrentQueue<Change> _changes = new();
    private readonly ManualResetEventSlim _ready = new();
    private readonly Lock _gate = new();
    private readonly WindowChrome _chrome = new("picture viewer");
    private readonly string? _startFolder;
    private readonly string? _startSelect;
    private readonly FavoriteSetOpen? _startSet;
    private readonly bool _startSlides;
    private FavoriteSetOpen? _pendingSet;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _posted = new();
    private SetRelist? _relist;
    private string? _setCategory;   // the shown set's category while _state.IsSet (null: every favorite)
    private readonly bool _startActivate;
    private LiveView? _live;
    private LiveView? _pendingLive;
    private LiveView? _endingLive;

    /// <summary>The camera's window (made for a live use; its own size and place), never a folder's.</summary>
    private readonly bool _camera;
    private (LiveView View, ViewerBitmap? Frame, string? Title)? _pendingFrame;
    private bool _framePosted;
    private bool _pendingActivate = true;
    private bool _pendingRaise = true;
    private bool _pendingWhole;
    private bool _pendingSlides;
    private bool _pendingStopSlides;
    private ContextMenuWindow? _menu;
    private string? _menuPath;
    private IReadOnlyList<string> _menuCategories = [];
    private PictureEditOutcome? _edited;
    private int _wheel;
    private Thread? _thread;
    private IntPtr _hwnd;
    private string? _failure;
    private bool _started;
    private volatile bool _alive = true;
    private string? _pendingFolder;
    private string? _pendingSelect;
    private string? _pendingFollow;
    private FileSystemWatcher? _watcher;
    private int _generation;
    private ViewerBitmap? _bitmap;
    private string? _unreadable;
    private int _loadVersion;
    private CancellationTokenSource? _load;
    private readonly ViewerLoadSlot _loaded = new();
    private ViewerStyle? _style;
    private IntPtr _background;
    private bool _ole;
    private (int X, int Y)? _press;

    // The arrows (2026-10-03, ViewerNav): the mouse in the window (its leave tracked), the arrow under it, the fade's level
    // (0 hidden, 255 shown). While they show, the picture is kept drawn in a memory DC (the scene), so a fade step or a hover
    // redraws the two squares from it rather than stretching the picture again; the arrows' pixels sit in a DIB section.
    private bool _hover;
    private ViewerAction _hot;
    private int _navLevel;
    private IntPtr _sceneDc;
    private IntPtr _sceneBitmap;
    private (int Width, int Height) _sceneSize;
    private (ViewerBitmap? Bitmap, int Width, int Height, ViewerStyle? Style, string Text)? _sceneKey;
    private IntPtr _navDc;
    private IntPtr _navBitmap;
    private (int Side, uint Fill, uint Ink) _navKey;

    private enum ChangeKind
    {
        Created,
        Deleted,
        Renamed,
        Changed,
    }

    private sealed record Change(int Generation, ChangeKind Kind, string Path, string? OldPath);

    public PictureWindowThread(string? folder, string? select = null, LiveView? live = null, bool activate = true, FavoriteSetOpen? set = null, bool slides = false)
    {
        _startFolder = folder;
        _startSlides = slides;
        _startSelect = select;
        _startSet = set;
        _live = live;
        _camera = live is not null;
        _startActivate = activate && live is null;
    }

    public bool Alive => _alive;

    /// <summary>The folder the window shows, read from any thread (<see cref="PictureWindow.MoveOpen"/>); null for the camera's.</summary>
    public string? ShownFolder => Volatile.Read(ref _shownFolder);

    private string? _shownFolder;

    /// <summary>Whether the window shows a favorites set (its label in place of a folder), read from any thread.</summary>
    public bool ShowsSet => Volatile.Read(ref _shownFolder)?.StartsWith(Favorites.FavoritesText.Star + " ", StringComparison.Ordinal) == true;

    /// <summary>
    /// The thread started and the window made; throws with the reason when it could not be.
    ///
    /// <para>Success is <c>_started</c>, set as the window's setup's last step, not a window handle (2026-09-28, code review): a
    /// failure after the window was made (the first folder's listing throwing, say) ended the thread with the handle still set,
    /// so this returned, the dead window was kept and the chat said it had opened. <c>_ready</c>'s set and wait carry the flag
    /// across the threads.</para>
    /// </summary>
    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Picture viewer" };
        if (OperatingSystem.IsWindows())
        {
            // An STA (2026-09-28): the drag out (PictureWindowDrag) wants OLE on the window's thread.
            _thread.SetApartmentState(ApartmentState.STA);
        }

        _thread.Start();
        if (!_ready.Wait(TimeSpan.FromSeconds(10)) || !_started)
        {
            throw new InvalidOperationException(_failure ?? "the window did not start");
        }
    }

    /// <summary>
    /// Points the live window at <paramref name="folder"/> (held on <paramref name="select"/> when one is given) and brings it forward
    /// (or shows it quietly when <paramref name="activate"/> is false — raised over the others unless <paramref name="raise"/> is false,
    /// 2026-10-04, the thumbnail browser's click); false when the window is gone. <paramref name="whole"/> and <paramref name="slides"/>:
    /// <see cref="PictureWindow.OpenFolderQuietly"/>.
    /// </summary>
    public bool Retarget(string folder, string? select = null, bool activate = true, bool raise = true, bool whole = false, bool slides = false, bool stopSlides = false)
    {
        lock (_gate)
        {
            _pendingFolder = folder;
            _pendingSelect = select;
            _pendingSet = null;   // review #5: a folder asked after a set wins
            _pendingWhole = whole;
            _pendingSlides = slides;
            _pendingStopSlides = stopSlides;
            _pendingActivate = activate;
            _pendingRaise = raise;
        }

        return _alive && PostMessageW(_hwnd, RetargetMessage, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// Points the window at a favorites set (<see cref="PictureWindow.OpenSet"/>): brought forward, or shown quietly (<see cref="PictureWindow.MoveOpenSet"/>,
    /// moved within the set when it is the one shown); false when the window is gone.
    /// </summary>
    public bool RetargetSet(FavoriteSetOpen set, bool activate = true, bool raise = true)
    {
        lock (_gate)
        {
            _pendingSet = set;
            _pendingFolder = null;
            _pendingSelect = null;
            _pendingActivate = activate;
            _pendingRaise = raise;
        }

        return _alive && PostMessageW(_hwnd, RetargetMessage, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>A category renamed or deleted (<see cref="PictureWindow.SetRenamed"/>): the set shown follows it; false when the window is gone.</summary>
    public bool SetRenamed(string from, string? to) => Post(() =>
    {
        if (_state.IsSet && _setCategory is { } shown && string.Equals(shown, from, StringComparison.OrdinalIgnoreCase))
        {
            _setCategory = to;
            RelistSet();
        }
    });

    // An action run on the window's thread; false when the window is gone.
    private bool Post(Action action)
    {
        if (!_alive)
        {
            return false;
        }

        _posted.Enqueue(action);
        return PostMessageW(_hwnd, PostedMessage, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>The title read again (2026-11-29, <see cref="PictureWindow.FavoritesChanged"/>); false when the window is gone.</summary>
    public bool FavoritesChanged() => _alive && PostMessageW(_hwnd, FavoritesMessage, IntPtr.Zero, IntPtr.Zero);

    /// <summary>Moves the live window to <paramref name="picture"/> quietly (<see cref="PictureWindow.Follow"/>); false when the window is gone.</summary>
    public bool Follow(string picture)
    {
        lock (_gate)
        {
            _pendingFollow = picture;
        }

        return _alive && PostMessageW(_hwnd, FollowMessage, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Hands the window to a live picture (<see cref="PictureWindow.ShowLive"/>); false when the window is gone.</summary>
    public bool StartLive(LiveView view)
    {
        lock (_gate)
        {
            _pendingLive = view;
        }

        return _alive && PostMessageW(_hwnd, LiveStartMessage, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// A live frame (or a held shot, or only a title) for the window: the newest replaces one still waiting, and the message is
    /// posted only when none is pending, so a slow window is never flooded.
    /// </summary>
    public void PostLiveFrame(LiveView view, ViewerBitmap? frame, string? title)
    {
        bool post;
        lock (_gate)
        {
            if (_pendingFrame is { } waiting && waiting.View == view)
            {
                if (waiting.Frame is { } replaced && frame is not null)
                {
                    view.Recycle(replaced.Bgrx);
                }

                frame ??= waiting.Frame;
                title ??= waiting.Title;
            }

            _pendingFrame = (view, frame, title);
            post = !_framePosted;
            _framePosted = true;
        }

        if (post && (!_alive || !PostMessageW(_hwnd, LiveFrameMessage, IntPtr.Zero, IntPtr.Zero)))
        {
            lock (_gate)
            {
                _framePosted = false;
            }
        }
    }

    /// <summary>Ends <paramref name="view"/>'s live picture, if it still has the window: the folder before it again, or the window closed.</summary>
    public void EndLive(LiveView view)
    {
        lock (_gate)
        {
            _endingLive = view;
        }

        if (_alive)
        {
            PostMessageW(_hwnd, LiveEndMessage, IntPtr.Zero, IntPtr.Zero);
        }
    }

    /// <summary>Whether the window's thread has ended, waited for up to <paramref name="timeout"/>; true when it never started.</summary>
    public bool WaitEnded(TimeSpan timeout) => _thread is not { } thread || thread.Join(timeout);

    /// <summary>The window asked to close, and its thread waited for a moment.</summary>
    public void Close()
    {
        if (_alive && PostMessageW(_hwnd, WmClose, IntPtr.Zero, IntPtr.Zero))
        {
            _thread?.Join(TimeSpan.FromSeconds(2));
        }
    }

    public static (bool Ok, string Detail) Probe()
    {
        try
        {
            IntPtr instance = GetModuleHandle(IntPtr.Zero);
            if (!EnsureClass(instance, out string? failure))
            {
                return (false, failure ?? "the window class was not registered");
            }

            IntPtr hwnd = CreateWindowExW(0, s_className, IntPtr.Zero, WsOverlappedWindow, 0, 0, 100, 100, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
            {
                return (false, $"CreateWindowExW failed ({Marshal.GetLastPInvokeError()})");
            }

            try
            {
                IntPtr answer = SendMessageW(hwnd, ProbeMessage, IntPtr.Zero, IntPtr.Zero);
                if (answer != ProbeAnswer)
                {
                    return (false, $"the window procedure answered 0x{answer:X}");
                }

                // dwmapi bound (the themed bar): a refusal on an old Windows is reported, not a failure.
                int dark = 1;
                int hr = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, &dark, sizeof(int));
                if (ProbeArrows(hwnd) is { } arrows)
                {
                    return (false, arrows);
                }

                return (true, $"user32/gdi32/dwmapi bound; a hidden window answered through the window procedure; an arrow blended; dark bar 0x{hr:X8}");
            }
            finally
            {
                DestroyWindow(hwnd);
            }
        }
        catch (Exception ex)
        {
            return (false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    // The arrows' layer (2026-10-03): a button's pixels in a DIB section blended into a memory DC with GdiAlphaBlend, and the
    // mouse's leave tracking asked for. Null when all of it worked, else what did not.
    private static string? ProbeArrows(IntPtr hwnd)
    {
        const int Side = 16;
        IntPtr dc = GetDC(hwnd), target = IntPtr.Zero, bitmap = IntPtr.Zero, sprites = IntPtr.Zero, dib = IntPtr.Zero;
        try
        {
            var header = new BitmapInfoHeader { biSize = (uint)sizeof(BitmapInfoHeader), biWidth = Side, biHeight = -Side, biPlanes = 1, biBitCount = 32 };
            void* bits = null;
            if (dc != IntPtr.Zero)
            {
                target = CreateCompatibleDC(dc);
                bitmap = CreateCompatibleBitmap(dc, Side, Side);
                sprites = CreateCompatibleDC(dc);
                dib = CreateDIBSection(dc, &header, DibRgbColors, &bits, IntPtr.Zero, 0);
            }

            if (target == IntPtr.Zero || bitmap == IntPtr.Zero || sprites == IntPtr.Zero || dib == IntPtr.Zero || bits == null)
            {
                return "a DC, a bitmap or the arrows' DIB section was not made";
            }

            ViewerNav.Pixels(Side, pointsLeft: true, fill: 0, ink: 0x00FFFFFF).CopyTo(new Span<uint>(bits, Side * Side));
            SelectObject(target, bitmap);
            SelectObject(sprites, dib);
            if (!GdiAlphaBlend(target, 0, 0, Side, Side, sprites, 0, 0, Side, Side, SourceOverAlpha(ViewerNav.RestAlpha)))
            {
                return "GdiAlphaBlend failed";
            }

            var track = new TrackMouseEventInfo { cbSize = (uint)sizeof(TrackMouseEventInfo), dwFlags = TmeQuery };
            return TrackMouseEvent(&track) ? null : "TrackMouseEvent failed";
        }
        finally
        {
            if (sprites != IntPtr.Zero)
            {
                DeleteDC(sprites);
            }

            if (target != IntPtr.Zero)
            {
                DeleteDC(target);
            }

            if (dib != IntPtr.Zero)
            {
                DeleteObject(dib);
            }

            if (bitmap != IntPtr.Zero)
            {
                DeleteObject(bitmap);
            }

            if (dc != IntPtr.Zero)
            {
                ReleaseDC(hwnd, dc);
            }
        }
    }

    // The window class, registered once per process: the procedure below, the app's icon, no background brush (the paint
    // covers every pixel, so a resize never flashes).
    private static bool EnsureClass(IntPtr instance, out string? failure)
    {
        lock (s_classGate)
        {
            failure = null;
            if (s_atom != 0)
            {
                return true;
            }

            if (s_className == IntPtr.Zero)
            {
                s_className = Marshal.StringToHGlobalUni("NeonSidekick.PictureViewer");
            }

            IntPtr icon = LoadImageW(instance, (IntPtr)ApplicationIconId, ImageIcon, 0, 0, LrDefaultSize | LrShared);
            var wc = new WndClassEx
            {
                cbSize = (uint)sizeof(WndClassEx),
                style = CsHRedraw | CsVRedraw | CsDoubleClicks,
                lpfnWndProc = &WindowProcedure,
                hInstance = instance,
                hIcon = icon,
                hIconSm = icon,
                hCursor = LoadCursorW(IntPtr.Zero, (IntPtr)IdcArrow),
                lpszClassName = s_className,
            };
            s_atom = RegisterClassExW(&wc);
            if (s_atom == 0)
            {
                failure = $"RegisterClassExW failed ({Marshal.GetLastPInvokeError()})";
                return false;
            }

            return true;
        }
    }

    [UnmanagedCallersOnly]
    private static IntPtr WindowProcedure(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (message == ProbeMessage)
            {
                return ProbeAnswer;
            }

            if (message == WmNcCreate && ((CreateStruct*)lParam)->lpCreateParams is var created && created != IntPtr.Zero)
            {
                SetWindowLongPtr(hwnd, GwlpUserData, created);
            }

            IntPtr user = GetWindowLongPtr(hwnd, GwlpUserData);
            if (user != IntPtr.Zero && GCHandle.FromIntPtr(user).Target is PictureWindowThread window)
            {
                return window.Handle(hwnd, message, wParam, lParam);
            }
        }
        catch (Exception ex)
        {
            // Nothing may cross back into user32: an exception here would take the process down.
            DiagnosticLog.Error("Viewer", $"The picture viewer failed on message 0x{message:X}.", ex);
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private void Run()
    {
        var self = GCHandle.Alloc(this);
        try
        {
            SetThreadDpiAwarenessContext(PerMonitorAwareV2);

            // OLE for the drag out (2026-09-28); without it the viewer still works, and a drag does nothing.
            int ole = OleInitialize(IntPtr.Zero);
            _ole = ole >= 0;
            if (!_ole)
            {
                DiagnosticLog.Warn("Viewer", $"OLE did not start on the picture viewer's thread (0x{ole:X8}): no picture can be dragged out of it.");
            }

            IntPtr instance = GetModuleHandle(IntPtr.Zero);
            if (!EnsureClass(instance, out _failure))
            {
                return;
            }

            if (s_hand == IntPtr.Zero)
            {
                s_hand = LoadCursorW(IntPtr.Zero, (IntPtr)IdcHand);
            }

            _hwnd = CreateWindowExW(0, s_className, IntPtr.Zero, WsOverlappedWindow, CwUseDefault, CwUseDefault, CwUseDefault, CwUseDefault, IntPtr.Zero, IntPtr.Zero, instance, GCHandle.ToIntPtr(self));
            if (_hwnd == IntPtr.Zero)
            {
                _failure = $"CreateWindowExW failed ({Marshal.GetLastPInvokeError()})";
                return;
            }

            _menu = new ContextMenuWindow(_hwnd, MenuChosenMessage);

            // Where it last closed first (2026-09-28), so the size below is the DPI of the monitor it opens on.
            _chrome.Window = _hwnd;
            _chrome.RestorePosition(_camera ? PictureWindow.LivePosition : PictureWindow.Position);
            _chrome.SizeForDpi(_camera ? LiveWidth : DefaultWidth, _camera ? LiveHeight : DefaultHeight);
            ApplyStyle();   // before it is shown: the bar is never light first
            if (_live is { } live)
            {
                SetWindowTextW(_hwnd, live.Title);
                ShowWindow(_hwnd, SwShowNoActivate);
                _chrome.RaiseQuietly();
                DiagnosticLog.Info("Viewer", "Camera window opened.");
            }
            else
            {
                if (_startSet is { } set)
                {
                    ShowSet(set.Category, set.Select, set.Slides);
                }
                else
                {
                    Show(_startFolder!);
                    Select(_startSelect);
                    if (_startSlides)
                    {
                        StartSlides();
                    }
                }

                if (_startActivate)
                {
                    ShowWindow(_hwnd, SwShow);
                    _chrome.BringForward();
                }
                else
                {
                    ShowWindow(_hwnd, SwShowNoActivate);
                    _chrome.RaiseQuietly();
                }

                DiagnosticLog.Info("Viewer", $"Picture viewer opened on {_startFolder}.");
            }

            _started = true;
            _ready.Set();

            Msg msg;
            while (GetMessageW(&msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(&msg);
                DispatchMessageW(&msg);
            }
        }
        catch (Exception ex)
        {
            _failure ??= $"{ex.GetType().Name}: {ex.Message}";
            DiagnosticLog.Error("Viewer", "The picture viewer's thread failed.", ex);
        }
        finally
        {
            _alive = false;
            _menu?.Close();
            _live?.OnEnded();
            _live = null;
            if (!_started && _hwnd != IntPtr.Zero)
            {
                // Made but never set up: gone before the handle its procedure reads is freed.
                DestroyWindow(_hwnd);
            }

            _watcher?.Dispose();
            _load?.Cancel();
            if (_background != IntPtr.Zero)
            {
                DeleteObject(_background);
            }

            ReleaseScene();
            if (_navDc != IntPtr.Zero)
            {
                DeleteDC(_navDc);
            }

            if (_navBitmap != IntPtr.Zero)
            {
                DeleteObject(_navBitmap);
            }

            if (_ole)
            {
                OleUninitialize();
            }

            self.Free();
            _ready.Set();
            DiagnosticLog.Info("Viewer", "Picture viewer closed.");
        }
    }

    private IntPtr Handle(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case WmPaint:
                Paint(hwnd);
                return IntPtr.Zero;
            case WmEraseBackground:
                return 1;
            case WmSize:
                _menu?.Close();
                InvalidateRect(hwnd, null, false);
                return IntPtr.Zero;
            case WmMove:
                _menu?.Close();
                break;
            case WmActivate:
                if (((long)wParam & 0xFFFF) == 0)
                {
                    _menu?.Close();   // another window took the keyboard: the menu goes, as Windows' own does
                }

                // A /theme change reaches an open window the next time it is focused.
                ApplyStyle();
                break;
            case WmKeyDown:
            case WmSysKeyDown:   // F10 (random order) is the menu key, a system key, its menu mode not wanted; Alt chords too
            {
                bool alt = TerminalHandoff.AltHeld();
                if (_menu is { IsOpen: true } menu)
                {
                    // The picture menu has the keys while it shows (2026-10-04); a chord or TAB closes it and goes on as usual.
                    if (!alt && GetKeyState(VkControl) >= 0 && menu.Key((int)wParam))
                    {
                        return IntPtr.Zero;
                    }

                    menu.Close();
                }

                // A key with Alt held is never the viewer's (2026-10-03): it goes to the terminal (TerminalHandoff) with the rest.
                var action = alt ? ViewerAction.None : ViewerState.ActionFor((int)wParam, _chrome.FullScreen, _state.SlideShow, GetKeyState(VkShift) < 0, GetKeyState(VkControl) < 0);
                if (_live is not null)
                {
                    // A camera's picture (2026-10-02): full screen and closing only.
                    action = LiveViewState.Filter(action);
                }

                // Any key but Del disarms a first Del (2026-09-27), mapped or not.
                if (action != ViewerAction.Delete && _state.Disarm())
                {
                    KillTimer(hwnd, DeleteArmTimer);
                    UpdateTitle();
                }

                if (action is ViewerAction.Delete or ViewerAction.ToggleFavorite && ViewerState.IsAutoRepeat((long)lParam))
                {
                    return IntPtr.Zero;   // a held Del is one press (2026-10-05): the second must be a key of its own; a held F one mark (2026-11-29, Z1)
                }

                if (action == ViewerAction.None)
                {
                    // TAB to the terminal, a Ctrl or Alt chord to the chat (2026-10-03); Alt+F4 and the rest to the default.
                    if (TerminalHandoff.Take((int)wParam, ViewerState.IsAutoRepeat((long)lParam)))
                    {
                        return IntPtr.Zero;
                    }

                    break;
                }

                Do(action);
                return IntPtr.Zero;
            }

            // A passed Alt chord's character: the default would look for a menu mnemonic and beep. Alt+Space keeps the system menu.
            case WmSysChar when (int)wParam != ' ':
                return IntPtr.Zero;

            // The keyboard's menu is opened on the key itself (the Apps key, Shift+F10) and the mouse's on the button's release: the
            // default's own WM_CONTEXTMENU is not wanted there. One from the title bar is the system menu's, left to the default.
            case WmContextMenu when ContextMenuWindow.IsClientContextMenu(hwnd, lParam):
                return IntPtr.Zero;

            // The picture menu (2026-10-04, the user's ask): a right-click on a folder's picture, never the camera's.
            case WmRightButtonUp when _live is null:
            {
                var (x, y) = PointOf(lParam);
                var point = new Point { X = x, Y = y };
                ClientToScreen(hwnd, &point);
                OpenMenu(point.X, point.Y, keyboard: false);
                return IntPtr.Zero;
            }

            // The wheel browses (2026-10-04, the user's ask): a notch away newer (←), toward the user older (→), as the keys do.
            case WmMouseWheel when _live is null:
            {
                int steps = ViewerState.WheelSteps(ref _wheel, (short)(((long)wParam >> 16) & 0xFFFF));
                if (steps != 0)
                {
                    WheelBrowse(steps);
                }

                return IntPtr.Zero;
            }

            case WmLeftButtonDoubleClick:
                // A quick second click on an arrow is another step (2026-10-03), not full screen.
                if (NavAt(PointOf(lParam)) is var again and not ViewerAction.None)
                {
                    Step(again);
                    return IntPtr.Zero;
                }

                Do(ViewerAction.ToggleFullScreen);
                return IntPtr.Zero;

            // The drag out (2026-09-28): a press remembered and the mouse captured; the first move past the system's drag
            // rectangle starts it. A double-click never moves, so it stays full screen's. A press on an arrow (2026-10-03) is
            // its key, never a drag.
            case WmLeftButtonDown when _live is null:
                if (NavAt(PointOf(lParam)) is var step and not ViewerAction.None)
                {
                    Step(step);
                    return IntPtr.Zero;
                }

                _press = PointOf(lParam);
                SetCapture(hwnd);
                return IntPtr.Zero;
            case WmMouseMove when _press is { } press:
            {
                if (((int)wParam & MkLeftButton) == 0)
                {
                    EndPress();
                    return IntPtr.Zero;
                }

                var (x, y) = PointOf(lParam);
                if (ViewerState.PastDragThreshold(x - press.X, y - press.Y, GetSystemMetrics(SmCxDrag), GetSystemMetrics(SmCyDrag)))
                {
                    EndPress();
                    DragOut(hwnd);
                }

                return IntPtr.Zero;
            }

            // The mouse over the window, no press (2026-10-03): the arrows shown, the one under it lit.
            case WmMouseMove when _live is null:
                Hover(hwnd, PointOf(lParam));
                break;
            case WmMouseLeave:
                _hover = false;
                _hot = ViewerAction.None;
                SetTimer(hwnd, NavFadeTimer, ViewerNav.FadeMilliseconds, IntPtr.Zero);
                return IntPtr.Zero;
            case WmSetCursor when ((long)lParam & 0xFFFF) == HtClient && _live is null && s_hand != IntPtr.Zero:
            {
                uint at = GetMessagePos();
                var point = new Point { X = (short)(at & 0xFFFF), Y = (short)((at >> 16) & 0xFFFF) };
                ScreenToClient(hwnd, &point);
                if (NavAt((point.X, point.Y)) == ViewerAction.None)
                {
                    break;
                }

                SetCursor(s_hand);
                return 1;
            }

            case WmLeftButtonUp:
                EndPress();
                return IntPtr.Zero;
            case WmCaptureChanged:
                _press = null;
                return IntPtr.Zero;
            case ChangedMessage:
                Drain();
                return IntPtr.Zero;
            case LoadedMessage:
                TakeLoaded();
                return IntPtr.Zero;
            case RetargetMessage:
            {
                string? folder;
                string? select;
                FavoriteSetOpen? set;
                bool activate;
                bool raise;
                bool whole;
                bool slides;
                bool stopSlides;
                lock (_gate)
                {
                    // One lock for the target and its flags (the review series' #7): a request between two lost its flags to the one before.
                    folder = _pendingFolder;
                    select = _pendingSelect;
                    set = _pendingSet;
                    _pendingFolder = null;
                    _pendingSelect = null;
                    _pendingSet = null;
                    activate = _pendingActivate;
                    raise = _pendingRaise;
                    whole = _pendingWhole;
                    slides = _pendingSlides;
                    stopSlides = _pendingStopSlides;
                    _pendingActivate = true;
                    _pendingRaise = true;
                    _pendingWhole = false;
                    _pendingSlides = false;
                    _pendingStopSlides = false;
                }

                if (folder is null && set is null)
                {
                    return IntPtr.Zero;   // an earlier message took the newest request; the flags' defaults would take the keyboard
                }

                if (set is null && stopSlides && !slides && _state.Slides(ViewerAction.StopSlideShow))
                {
                    // One picture picked in a pane (2026-12-19): the next slide would take it away again. Since 2026-12-20 (the review series'
                    // #8) only the panes' picks ask it: a camera shot, the watch's, /screen's or the chord's open behind leaves the show running,
                    // and a click in the thumbnails moves within the show and keeps it.
                    RestartSlides();
                    UpdateTitle();
                }

                if (set is not null && !activate && _state.IsSet && set.Select is { } within && string.Equals(set.Category, _setCategory, StringComparison.OrdinalIgnoreCase) && InSet(within))
                {
                    Select(within);   // review #35: a click in the thumbnails on the set shown, moved within it
                }
                else if (set is not null)
                {
                    ShowSet(set.Category, set.Select, set.Slides);   // a favorites set (2026-11-29), listed again even when it is the one shown
                }
                else if (_state.IsSet && !activate && !whole && select is not null && InSet(select))
                {
                    Select(select);   // a click in the thumbnails on the same set (2026-11-29): moved within it, the set kept
                }
                else
                {
                    if (folder is not null && !string.Equals(folder, _state.Folder, StringComparison.OrdinalIgnoreCase))
                    {
                        Show(folder);
                    }

                    // The same folder still moves to the clicked picture (2026-09-27): a double-click on an older one jumps to it.
                    Select(select);
                    if (slides)
                    {
                        StartSlides();
                    }
                }

                ApplyStyle();
                if (activate)
                {
                    _chrome.BringForward();
                }
                else
                {
                    _chrome.UnminimizeQuietly();
                    if (raise)
                    {
                        _chrome.RaiseQuietly();
                    }
                }

                return IntPtr.Zero;
            }

            case FollowMessage:
            {
                string? follow;
                lock (_gate)
                {
                    follow = _pendingFollow;
                    _pendingFollow = null;
                }

                // The strip's picture (2026-09-28): on this folder only (or in the set shown, review #45, as the Mac's), never a retarget and never
                // brought forward.
                if (follow is not null && _live is null
                    && (_state.IsSet ? InSet(follow) : string.Equals(Path.GetDirectoryName(follow), _state.Folder, StringComparison.OrdinalIgnoreCase))
                    && File.Exists(follow))
                {
                    Select(follow);
                    RestartSlides();
                }

                return IntPtr.Zero;
            }

            case WmTimer when wParam == DebounceTimer:
                KillTimer(hwnd, DebounceTimer);
                LoadCurrent();
                return IntPtr.Zero;
            case WmTimer when wParam == DeleteArmTimer:
                KillTimer(hwnd, DeleteArmTimer);
                _state.Disarm();
                UpdateTitle();
                return IntPtr.Zero;
            case WmTimer when wParam == NavFadeTimer:
            {
                _navLevel = ViewerNav.Fade(_navLevel, _hover);
                if (_navLevel is 0 or 255)
                {
                    KillTimer(hwnd, NavFadeTimer);
                }

                if (_navLevel == 0)
                {
                    ReleaseScene();   // hidden: the picture is painted straight again, the memory DC's pixels given back
                }

                InvalidateNav(hwnd);
                return IntPtr.Zero;
            }

            case WmTimer when wParam == SlideTimer:
                // A picture armed for deleting holds the show until it is deleted or disarmed; an open picture menu holds it too.
                if (!_state.DeleteArmed && _menu is not { IsOpen: true } && _state.NextSlide(Random.Shared))
                {
                    UpdateTitle();
                    LoadCurrent();
                }

                return IntPtr.Zero;
            case LiveStartMessage:
            {
                LiveView? view;
                lock (_gate)
                {
                    view = _pendingLive;
                    _pendingLive = null;
                }

                if (view is not null)
                {
                    TakeLive(view);
                }

                return IntPtr.Zero;
            }

            case LiveFrameMessage:
                TakeLiveFrame();
                return IntPtr.Zero;
            case LiveEndMessage:
            {
                LiveView? ending;
                lock (_gate)
                {
                    ending = _endingLive;
                    _endingLive = null;
                }

                if (ending is not null && ending == _live)
                {
                    // The camera's window is the use's alone: it closes with it.
                    LeaveLive();
                    PostMessageW(_hwnd, WmClose, IntPtr.Zero, IntPtr.Zero);
                }

                return IntPtr.Zero;
            }

            case MenuChosenMessage:
                RunCommand((PictureCommand)(int)wParam);
                return IntPtr.Zero;
            case EditedMessage:
                TakeEdited();
                return IntPtr.Zero;
            case PostedMessage:
                while (_posted.TryDequeue(out var posted))
                {
                    posted();
                }

                return IntPtr.Zero;
            case FavoritesMessage:
                // The ★ (2026-11-29): a mark here, in another window, the pane or the page; a set shown is listed again (an unmarked
                // picture drops out, a newly tagged one joins), the shown picture kept when it stays.
                if (_state.IsSet)
                {
                    RelistSet();
                }

                UpdateTitle();
                return IntPtr.Zero;
            case WmClose:
                TerminalHandoff.ReturnFocus(hwnd);   // the terminal in front again when this window had it (2026-10-13, the user's ask)
                _menu?.Close();
                LeaveLive();
                _chrome.RememberPosition(_camera ? PictureWindow.LivePlaced : PictureWindow.Placed);
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            case WmDestroy:
                PostQuitMessage(0);
                return IntPtr.Zero;
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    // A new live use of the camera's window (2026-10-02): the one before told it ended, the picture blank until the first frame,
    // the window raised without the keyboard. Only ever the camera's window: the picture viewer is never handed a live use.
    private void TakeLive(LiveView view)
    {
        if (_live is { } old && old != view)
        {
            old.OnEnded();
        }

        _live = view;
        _watcher?.Dispose();
        _watcher = null;
        _generation++;
        _loadVersion++;
        _load?.Cancel();
        KillTimer(_hwnd, SlideTimer);
        _bitmap = null;
        _unreadable = null;
        SetWindowTextW(_hwnd, view.Title);
        InvalidateRect(_hwnd, null, false);
        _chrome.UnminimizeQuietly();
        _chrome.RaiseQuietly();
    }

    // The newest frame (or held shot, or title) of the live use: painted; the frame it replaces goes back for reuse.
    private void TakeLiveFrame()
    {
        (LiveView View, ViewerBitmap? Frame, string? Title)? pending;
        lock (_gate)
        {
            pending = _pendingFrame;
            _pendingFrame = null;
            _framePosted = false;
        }

        if (pending is not { } next || next.View != _live)
        {
            return;
        }

        if (next.Title is { } title)
        {
            SetWindowTextW(_hwnd, title);
        }

        if (next.Frame is { } frame)
        {
            if (_bitmap is { } old && old != frame)
            {
                next.View.Recycle(old.Bgrx);
            }

            _bitmap = frame;
            _unreadable = null;
            InvalidateRect(_hwnd, null, false);
        }
    }

    // The live use over (the window closing, the use ended): told once; true when there was one.
    private bool LeaveLive()
    {
        if (_live is not { } live)
        {
            return false;
        }

        _live = null;
        _bitmap = null;
        live.OnEnded();
        return true;
    }

    private void Do(ViewerAction action)
    {
        switch (action)
        {
            case ViewerAction.ToggleFullScreen:
                _menu?.Close();
                _chrome.SetFullScreen(!_chrome.FullScreen);
                break;
            case ViewerAction.Menu:
            {
                Rect client;
                GetClientRect(_hwnd, &client);
                var point = new Point { X = client.Right / 2, Y = client.Bottom / 2 };
                ClientToScreen(_hwnd, &point);
                OpenMenu(point.X, point.Y, keyboard: true);
                break;
            }

            case ViewerAction.LeaveFullScreen:
                _chrome.SetFullScreen(false);
                break;
            case ViewerAction.Close:
                PostMessageW(_hwnd, WmClose, IntPtr.Zero, IntPtr.Zero);
                break;
            case ViewerAction.Delete:
                DeleteShown();
                break;
            case ViewerAction.ToggleFavorite:
                if (_state.Current is { } current && PictureMenu.ToggleFavorite(current))
                {
                    UpdateTitle();
                }

                break;
            case ViewerAction.ToggleSlideShow or ViewerAction.StopSlideShow or ViewerAction.ToggleShuffle or ViewerAction.LongerSlides or ViewerAction.ShorterSlides:
                if (_state.Slides(action))
                {
                    UpdateTitle();
                    RestartSlides();
                }

                break;
            default:
                if (_state.Browse(action))
                {
                    UpdateTitle();
                    LoadCurrent();
                    NotifyBrowsed();

                    // A picture browsed to during the show gets a whole slide's time.
                    RestartSlides();
                }

                break;
        }
    }

    // The wheel's steps (2026-10-04): a first Del disarmed, then as many pictures newer (positive) or older, one load and one
    // word to the strip for the lot — the user's own browsing, as the keys are.
    private void WheelBrowse(int steps)
    {
        if (_state.Disarm())
        {
            KillTimer(_hwnd, DeleteArmTimer);
            UpdateTitle();
        }

        bool moved = false;
        for (int i = 0; i < Math.Abs(steps); i++)
        {
            moved |= _state.Browse(steps > 0 ? ViewerAction.Newer : ViewerAction.Older);
        }

        if (moved)
        {
            UpdateTitle();
            LoadCurrent();
            NotifyBrowsed();
            RestartSlides();
            InvalidateNav(_hwnd);
        }
    }

    // The picture menu on the shown picture (2026-10-04): the path kept now, so a slide or an arriving picture changes nothing; a
    // first Del disarmed. Never on the camera's picture.
    private void OpenMenu(int x, int y, bool keyboard)
    {
        if (_menu is null || _live is not null || _state.Current is not { } path)
        {
            return;
        }

        if (_state.Disarm())
        {
            KillTimer(_hwnd, DeleteArmTimer);
            UpdateTitle();
        }

        _menuPath = path;
        _menu.Open(PictureMenu.BuildNow(thumbs: false, path, out _menuCategories), x, y, PictureMenu.StyleNow(_chrome), keyboard);
    }

    // A menu row chosen (posted by the menu after it closed): an edit off the thread, Delete, or a file action.
    private void RunCommand(PictureCommand command)
    {
        if (_menuPath is not { } path)
        {
            return;
        }

        _menuPath = null;
        if (PictureActions.IsEdit(command))
        {
            PictureMenu.Edit(path, command, outcome =>
            {
                lock (_gate)
                {
                    _edited = outcome;
                }

                if (_alive)
                {
                    PostMessageW(_hwnd, EditedMessage, IntPtr.Zero, IntPtr.Zero);
                }
            });
            return;
        }

        if (command == PictureCommand.ShowInThumbs)
        {
            PictureMenu.ShowInThumbs(path, _setCategory, _state.IsSet);   // 2026-11-29: the browser on its folder or the set
            return;
        }

        if (command == PictureCommand.Delete)
        {
            if (PictureMenu.Delete(path) && _state.Remove(path))
            {
                UpdateTitle();
                LoadCurrent();
                RestartSlides();
                NotifyBrowsed();
            }

            return;
        }

        PictureMenu.RunFileAction(path, command, _menuCategories);
        UpdateTitle();   // a ★ row's change shows at once
    }

    // An edit's end (2026-10-04): a new picture shown (the strip and the thumbnails told), one replaced in place read again, a
    // converted one shown in its source's stead.
    private void TakeEdited()
    {
        PictureEditOutcome? outcome;
        lock (_gate)
        {
            outcome = _edited;
            _edited = null;
        }

        if (outcome is not { Failed: false, Written: { } written } || _live is not null)
        {
            return;
        }

        if (outcome.Replaced)
        {
            if (_state.Touched(written))
            {
                LoadCurrent();
            }

            return;
        }

        if (outcome.Removed is { } removed)
        {
            _state.Remove(removed);
        }

        if (string.Equals(Path.GetDirectoryName(written), _state.Folder, StringComparison.OrdinalIgnoreCase))
        {
            Select(written);
            UpdateTitle();
            NotifyBrowsed();
        }
    }

    // An arrow's click (2026-10-03): exactly its key — a first Del disarmed, then the step; the arrow at the end it reaches goes.
    private void Step(ViewerAction action)
    {
        if (_state.Disarm())
        {
            KillTimer(_hwnd, DeleteArmTimer);
            UpdateTitle();
        }

        Do(action);
        InvalidateNav(_hwnd);
    }

    // The mouse moved over the window: its leave asked for once, the arrows faded in, the one under it lit.
    private void Hover(IntPtr hwnd, (int X, int Y) point)
    {
        if (!_hover)
        {
            var track = new TrackMouseEventInfo { cbSize = (uint)sizeof(TrackMouseEventInfo), dwFlags = TmeLeave, hwndTrack = hwnd };
            _hover = TrackMouseEvent(&track);
            if (_hover)
            {
                SetTimer(hwnd, NavFadeTimer, ViewerNav.FadeMilliseconds, IntPtr.Zero);
            }
        }

        var hot = NavAt(point);
        if (hot != _hot)
        {
            _hot = hot;
            InvalidateNav(hwnd);
        }
    }

    // The arrow at a client point: a shown one's action (never in the camera's window, never while hidden), else None.
    private ViewerAction NavAt((int X, int Y) point) =>
        _live is null && _hover ? ViewerNav.At(point.X, point.Y, NavLayout(), _state.ShowsNewer, _state.ShowsOlder) : ViewerAction.None;

    private (ViewerNav.Square Newer, ViewerNav.Square Older)? NavLayout()
    {
        Rect client;
        GetClientRect(_hwnd, &client);
        return ViewerNav.Layout(client.Right, client.Bottom, GetDpiForWindow(_hwnd));
    }

    // The two squares repainted (a fade step, a hover, an end reached); the rest of the window is left alone.
    private void InvalidateNav(IntPtr hwnd)
    {
        if (NavLayout() is not { } squares)
        {
            return;
        }

        foreach (var square in (ReadOnlySpan<ViewerNav.Square>)[squares.Newer, squares.Older])
        {
            var rect = new Rect { Left = square.X, Top = square.Y, Right = square.X + square.Side, Bottom = square.Y + square.Side };
            InvalidateRect(hwnd, &rect, false);
        }
    }

    // A mouse message's client point: GET_X_LPARAM / GET_Y_LPARAM, signed (a captured mouse left of or above the window).
    private static (int X, int Y) PointOf(IntPtr lParam) => ((short)((long)lParam & 0xFFFF), (short)(((long)lParam >> 16) & 0xFFFF));

    private void EndPress()
    {
        _press = null;
        ReleaseCapture();
    }

    // The shown picture dragged out and copied where it is dropped (2026-09-28, the user's ask; PictureWindowDrag). Nothing
    // without OLE, a picture, or its file; a failure only logged, as a delete's is. The slide show's timer may move the
    // window on meanwhile: the drag carries the picture it started with.
    private void DragOut(IntPtr hwnd)
    {
        if (_ole && _state.Current is { } path)
        {
            PictureWindowDrag.Out(hwnd, path, "Viewer");   // shared with the thumbnail browser since 2026-12-20
        }
    }

    // The folder's slide show from the picture shown (2026-12-19, the picture folders' pane); one already running goes on from it.
    private void StartSlides()
    {
        if (!_state.SlideShow && _state.Count > 0)
        {
            _state.Slides(ViewerAction.ToggleSlideShow);
        }

        RestartSlides();
        UpdateTitle();
    }

    // The slide show's timer (later on 2026-09-27): a slide's time from now while the show runs, else stopped. Starting the
    // show leaves the shown picture up for a whole slide first. Every start and stop comes through here, so the arrows are hidden and brought back here too
    // (2027-01-01). The lit one is forgotten only while the show runs: a step ends here as well, and the button just clicked stays lit.
    private void RestartSlides()
    {
        InvalidateNav(_hwnd);
        if (_state.SlideShow)
        {
            _hot = ViewerAction.None;
            SetTimer(_hwnd, SlideTimer, (uint)(_state.SlideSeconds * 1000), IntPtr.Zero);
        }
        else
        {
            KillTimer(_hwnd, SlideTimer);
        }
    }

    // Del (2026-09-27, the user's call): the first arms the shown picture, the title says so and a timer disarms it; a
    // second on the same picture in time deletes it (to the Recycle bin under File › Delete to Recycle bin, later on 2026-10-15), and the next one is shown without waiting for the watcher
    // (whose Deleted then finds nothing to remove).
    private void DeleteShown()
    {
        string? path = _state.PressDelete(Environment.TickCount64);
        if (path is null)
        {
            UpdateTitle();
            if (_state.DeleteArmed)
            {
                SetTimer(_hwnd, DeleteArmTimer, ViewerState.DeleteArmMilliseconds, IntPtr.Zero);
            }

            return;
        }

        KillTimer(_hwnd, DeleteArmTimer);
        Files.DeleteWay way;
        try
        {
            way = PictureDeletes.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn("Viewer", ViewerText.DeleteFailed(Path.GetFileName(path), ex.Message));
            UpdateTitle();
            return;
        }

        DiagnosticLog.Info("Viewer", $"Deleted {path}{PictureDeletes.LogTail(way)}.");
        _state.Remove(path);
        UpdateTitle();
        LoadCurrent();
        RestartSlides();
        NotifyBrowsed();
    }

    // The picture the user's keys moved to, told to the app (PictureWindow.Browsed, 2026-09-28); its failure only logged.
    private void NotifyBrowsed()
    {
        if (_state.Current is not { } path || PictureWindow.Browsed is not { } browsed)
        {
            return;
        }

        try
        {
            browsed(path);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Viewer", $"Could not tell the strip about {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    // A folder's pictures listed and watched, the newest shown; the old watcher's events are dropped by generation.
    private void Show(string folder)
    {
        _watcher?.Dispose();
        _watcher = null;
        int generation = ++_generation;
        var pictures = new List<ViewerEntry>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(folder))
            {
                if (ImageFile.IsImagePath(path))
                {
                    pictures.Add(new ViewerEntry(path, File.GetCreationTimeUtc(path)));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn("Viewer", $"Could not list {folder}: {ex.Message}");
        }

        _state.Reset(folder, pictures);
        Volatile.Write(ref _shownFolder, folder);
        RestartSlides();   // a new folder stops the show
        try
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = false,
                // LastWrite since 2026-10-04: a picture written again in place (the picture menu's overwrite) is read again.
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
            };
            watcher.Created += (_, e) => Post(new Change(generation, ChangeKind.Created, e.FullPath, null));
            watcher.Changed += (_, e) => Post(new Change(generation, ChangeKind.Changed, e.FullPath, null));
            watcher.Deleted += (_, e) => Post(new Change(generation, ChangeKind.Deleted, e.FullPath, null));
            watcher.Renamed += (_, e) => Post(new Change(generation, ChangeKind.Renamed, e.FullPath, e.OldFullPath));
            watcher.Error += (_, e) => DiagnosticLog.Warn("Viewer", $"Watching {folder} failed: {e.GetException().Message}");
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn("Viewer", $"Could not watch {folder}: {ex.Message}");
        }

        UpdateTitle();
        LoadCurrent();
    }

    // A favorites set listed (2026-11-29, phase 4b): no watcher (the old one's events dropped by generation), the set's order, held on
    // select or the set's first; a gone category shows an empty window under its label. The slide show starts when asked.
    private void ShowSet(string? category, string? select, bool slides) =>
        ShowListed(category, PictureMenu.SetNow(category), select, slides, keepShow: false);

    // A set read (by ShowSet, or by the relist on the pool) shown: keepShow carries a running slide show over (review #63).
    private void ShowListed(string? category, (string Label, IReadOnlyList<string> Paths)? found, string? select, bool slides, bool keepShow)
    {
        _watcher?.Dispose();
        _watcher = null;
        ++_generation;
        string label = found?.Label ?? Favorites.FavoritesText.SetLabel(category);
        var paths = found?.Paths ?? [];
        _state.ResetOrdered(label, paths.Select(p => new ViewerEntry(p, default)), select, Favorites.PictureFavorites.Key, keepShow);
        _setCategory = category;
        Volatile.Write(ref _shownFolder, label);
        if (slides && !_state.SlideShow && _state.Count > 0)
        {
            _state.Slides(ViewerAction.ToggleSlideShow);
        }

        RestartSlides();
        UpdateTitle();
        LoadCurrent();
    }

    // The set read again after a change, on the pool (review #65): shown again only when its pictures or label moved; the shown one kept when it
    // stays, else its neighbor (#62); a running slide show kept (#63); a failed read keeps the list it shows (#41: never blanked mid-rename).
    private void RelistSet() =>
        (_relist ??= new SetRelist(Post)).Request(_generation, _setCategory,
            (generation, category) => _state.IsSet && generation == _generation && string.Equals(category, _setCategory, StringComparison.OrdinalIgnoreCase),
            found =>
            {
                if (found is not { } set)
                {
                    return;
                }

                var shown = _state.Pictures.Select(p => p.Path).Reverse().ToList();
                if (set.Label == _state.Folder && set.Paths.SequenceEqual(shown, StringComparer.Ordinal))
                {
                    return;
                }

                ShowListed(_setCategory, set, ViewerState.NeighborIn(shown, _state.Current, set.Paths, Favorites.PictureFavorites.Key), slides: false, keepShow: true);
            },
            () =>
            {
                if (_state.IsSet)
                {
                    RelistSet();
                }
            });

    private bool InSet(string path)
    {
        string key = Favorites.PictureFavorites.Key(path);
        return _state.Pictures.Any(p => Favorites.PictureFavorites.Key(p.Path) == key);
    }

    // A double-clicked picture shown (2026-09-27): held on it, or live on the newest; nothing without one.
    private void Select(string? path)
    {
        if (path is null)
        {
            return;
        }

        DateTime created;
        try
        {
            created = File.GetCreationTimeUtc(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            created = DateTime.UtcNow;
        }

        if (_state.Select(path, created))
        {
            UpdateTitle();
            LoadCurrent();
        }
    }

    // From the watcher's thread: queued, and the window told (the state is only touched on the window's thread).
    private void Post(Change change)
    {
        _changes.Enqueue(change);
        if (_alive)
        {
            PostMessageW(_hwnd, ChangedMessage, IntPtr.Zero, IntPtr.Zero);
        }
    }

    private void Drain()
    {
        bool shownChanged = false;
        bool any = false;
        while (_changes.TryDequeue(out var change))
        {
            if (change.Generation != _generation)
            {
                continue;
            }

            // A write to a listed picture (its own LastWrite, or a whole file moved onto its name, 2026-10-04) leaves it in its
            // place and reads it again when it is the shown one; only a new name goes on the end.
            if (change.Kind == ChangeKind.Changed)
            {
                shownChanged |= _state.Contains(change.Path) && _state.Touched(change.Path);
                continue;
            }

            any = true;
            if (change.OldPath is { } old && ImageFile.IsImagePath(old))
            {
                shownChanged |= _state.Remove(old);
            }

            if (change.Kind == ChangeKind.Deleted)
            {
                shownChanged |= _state.Remove(change.Path);
            }
            else if (change.Kind == ChangeKind.Renamed && _state.Contains(change.Path))
            {
                shownChanged |= _state.Touched(change.Path);
            }
            else if (ImageFile.IsImagePath(change.Path))
            {
                shownChanged |= _state.Add(change.Path, DateTime.UtcNow);
            }
        }

        if (!any && !shownChanged)
        {
            return;
        }

        UpdateTitle();
        if (shownChanged)
        {
            // Restarted by every change: a burst is one read, the last picture's.
            SetTimer(_hwnd, DebounceTimer, DebounceMilliseconds, IntPtr.Zero);
        }
    }

    private void UpdateTitle() => SetWindowTextW(_hwnd, _state.Title());

    // The shown picture read off the window's thread; an older read still running is cancelled, and its answer dropped by version.
    private void LoadCurrent()
    {
        int version = ++_loadVersion;
        _load?.Cancel();
        _load = null;
        string? path = _state.Current;
        if (path is null)
        {
            _bitmap = null;
            _unreadable = null;
            InvalidateRect(_hwnd, null, false);
            return;
        }

        var load = new CancellationTokenSource();
        _load = load;
        var token = load.Token;
        _ = Task.Run(() => ViewerImage.LoadThenAsync(path, token, bitmap =>
        {
            // A cancelled older read done after this one is refused (2026-10-09: it overwrote the picked picture, ViewerLoadSlot).
            if (_loaded.Offer(version, path, bitmap) && _alive)
            {
                PostMessageW(_hwnd, LoadedMessage, IntPtr.Zero, IntPtr.Zero);
            }
        }));
    }

    private void TakeLoaded()
    {
        if (_loaded.Take(_loadVersion) is not { } result)
        {
            return;
        }

        _bitmap = result.Bitmap;
        _unreadable = result.Bitmap is null ? Path.GetFileName(result.Path) : null;
        InvalidateRect(_hwnd, null, false);
    }

    private void Paint(IntPtr hwnd)
    {
        PaintStruct ps;
        IntPtr hdc = BeginPaint(hwnd, &ps);
        try
        {
            Rect client;
            GetClientRect(hwnd, &client);
            var squares = _live is null && _navLevel > 0 ? ViewerNav.Layout(client.Right, client.Bottom, GetDpiForWindow(hwnd)) : null;
            bool newer = squares is not null && _state.ShowsNewer;
            bool older = squares is not null && _state.ShowsOlder;
            if (!newer && !older)
            {
                DrawScene(hdc, client);
                return;
            }

            // The arrows over the picture (2026-10-03): the picture copied from the scene (drawn again only when it changed),
            // the arrows blended on, each at the fade's opacity, the one under the mouse brighter.
            if (Scene(hdc, client) is var scene && scene != IntPtr.Zero)
            {
                var r = ps.rcPaint;
                BitBlt(hdc, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, scene, r.Left, r.Top, SrcCopy);
            }
            else
            {
                DrawScene(hdc, client);
            }

            var (left, right) = squares!.Value;
            IntPtr sprites = Sprites(hdc, left.Side);
            if (sprites == IntPtr.Zero)
            {
                return;
            }

            if (newer)
            {
                GdiAlphaBlend(hdc, left.X, left.Y, left.Side, left.Side, sprites, 0, 0, left.Side, left.Side, SourceOverAlpha(ViewerNav.Alpha(_navLevel, _hot == ViewerAction.Newer)));
            }

            if (older)
            {
                GdiAlphaBlend(hdc, right.X, right.Y, right.Side, right.Side, sprites, right.Side, 0, right.Side, right.Side, SourceOverAlpha(ViewerNav.Alpha(_navLevel, _hot == ViewerAction.Older)));
            }
        }
        finally
        {
            EndPaint(hwnd, &ps);
        }
    }

    // The line the window shows with no picture: the camera's wait, an unreadable file, an empty folder, else nothing.
    private string SceneText() =>
        _live is not null ? ViewerText.LiveWaiting : _unreadable is { } name ? ViewerText.Unreadable(name) : _state.Count == 0 ? ViewerText.Waiting(_state.Folder) : "";

    // The memory DC holding the picture as it is drawn (2026-10-03): made at the client's size, drawn again when the picture,
    // the size, the style or the line changes. Zero when GDI could not make it (the caller draws straight).
    private IntPtr Scene(IntPtr hdc, Rect client)
    {
        int width = Math.Max(1, client.Right), height = Math.Max(1, client.Bottom);
        if (_sceneDc == IntPtr.Zero)
        {
            _sceneDc = CreateCompatibleDC(hdc);
            if (_sceneDc == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }
        }

        if (_sceneSize != (width, height))
        {
            IntPtr bitmap = CreateCompatibleBitmap(hdc, width, height);
            if (bitmap == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }

            SelectObject(_sceneDc, bitmap);
            if (_sceneBitmap != IntPtr.Zero)
            {
                DeleteObject(_sceneBitmap);
            }

            _sceneBitmap = bitmap;
            _sceneSize = (width, height);
            _sceneKey = null;
        }

        var key = (_bitmap, width, height, _style, SceneText());
        if (_sceneKey != key)
        {
            DrawScene(_sceneDc, client);
            _sceneKey = key;
        }

        return _sceneDc;
    }

    private void ReleaseScene()
    {
        if (_sceneDc != IntPtr.Zero)
        {
            DeleteDC(_sceneDc);
            _sceneDc = IntPtr.Zero;
        }

        if (_sceneBitmap != IntPtr.Zero)
        {
            DeleteObject(_sceneBitmap);
            _sceneBitmap = IntPtr.Zero;
        }

        _sceneSize = default;
        _sceneKey = null;
    }

    // The two arrows' pixels side by side in a DIB section (< then >, ViewerNav.Pixels), made again for a new size or style.
    // Zero when GDI could not make it (no arrows that paint).
    private IntPtr Sprites(IntPtr hdc, int side)
    {
        uint fill = _style?.Caption ?? ViewerStyle.Black.Caption;
        uint ink = _style?.CaptionText ?? ViewerStyle.Black.CaptionText;
        if (_navDc != IntPtr.Zero && _navBitmap != IntPtr.Zero && _navKey == (side, fill, ink))
        {
            return _navDc;
        }

        var header = new BitmapInfoHeader { biSize = (uint)sizeof(BitmapInfoHeader), biWidth = 2 * side, biHeight = -side, biPlanes = 1, biBitCount = 32 };
        void* bits = null;
        IntPtr dib = CreateDIBSection(hdc, &header, DibRgbColors, &bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero || bits == null)
        {
            return IntPtr.Zero;
        }

        var target = new Span<uint>(bits, 2 * side * side);
        uint[] newer = ViewerNav.Pixels(side, pointsLeft: true, fill, ink);
        uint[] older = ViewerNav.Pixels(side, pointsLeft: false, fill, ink);
        for (int row = 0; row < side; row++)
        {
            newer.AsSpan(row * side, side).CopyTo(target.Slice(row * 2 * side, side));
            older.AsSpan(row * side, side).CopyTo(target.Slice(row * 2 * side + side, side));
        }

        if (_navDc == IntPtr.Zero)
        {
            _navDc = CreateCompatibleDC(hdc);
        }

        SelectObject(_navDc, dib);
        if (_navBitmap != IntPtr.Zero)
        {
            DeleteObject(_navBitmap);
        }

        _navBitmap = dib;
        _navKey = (side, fill, ink);
        return _navDc;
    }

    // The picture and the bars round it, or the empty window's line, on dc: every pixel painted once, no flash.
    private void DrawScene(IntPtr hdc, Rect client)
    {
        IntPtr fill = _background != IntPtr.Zero ? _background : GetStockObject(BlackBrush);
        var bitmap = _bitmap;
        if (bitmap is null)
        {
            FillRect(hdc, &client, fill);
            string text = SceneText();
            if (text.Length > 0)
            {
                SelectObject(hdc, GetStockObject(DefaultGuiFont));
                SetTextColor(hdc, _style?.Text ?? 0x00A0A0A0);
                SetBkMode(hdc, Transparent);
                DrawTextW(hdc, text, -1, &client, DtCenter | DtVCenter | DtSingleLine | DtNoPrefix);
            }

            return;
        }

        var (x, y, w, h) = ViewerState.Fit(bitmap.Width, bitmap.Height, client.Right, client.Bottom);

        // The bars round the picture, then the picture: every pixel painted once, no flash.
        var top = new Rect { Left = 0, Top = 0, Right = client.Right, Bottom = y };
        var bottom = new Rect { Left = 0, Top = y + h, Right = client.Right, Bottom = client.Bottom };
        var left = new Rect { Left = 0, Top = y, Right = x, Bottom = y + h };
        var right = new Rect { Left = x + w, Top = y, Right = client.Right, Bottom = y + h };
        FillRect(hdc, &top, fill);
        FillRect(hdc, &bottom, fill);
        FillRect(hdc, &left, fill);
        FillRect(hdc, &right, fill);

        SetStretchBltMode(hdc, Halftone);
        SetBrushOrgEx(hdc, 0, 0, null);
        var header = new BitmapInfoHeader
        {
            biSize = (uint)sizeof(BitmapInfoHeader),
            biWidth = bitmap.Width,
            biHeight = -bitmap.Height,   // negative: top row first
            biPlanes = 1,
            biBitCount = 32,
        };
        fixed (byte* bits = bitmap.Bgrx)
        {
            StretchDIBits(hdc, x, y, w, h, 0, 0, bitmap.Width, bitmap.Height, bits, &header, DibRgbColors, SrcCopy);
        }
    }

    // The theme in force on the bar (DWM) and round the picture (later on 2026-09-27, ViewerStyle); nothing when it has not
    // changed. The HRESULTs are ignored: an older Windows refuses the colours and keeps its bar.
    private void ApplyStyle()
    {
        var style = ViewerStyle.For(NeonSidekick.UI.Theme.Current, _chrome.Themed());
        if (_style == style)
        {
            return;
        }

        _style = style;
        _chrome.ApplyCaption(style);

        IntPtr old = _background;
        _background = CreateSolidBrush(style.Background);
        if (old != IntPtr.Zero)
        {
            DeleteObject(old);
        }

        InvalidateRect(_hwnd, null, false);
    }
}

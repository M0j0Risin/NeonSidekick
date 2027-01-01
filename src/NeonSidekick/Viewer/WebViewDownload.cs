using System.Globalization;
using System.Runtime.Versioning;
using NeonSidekick.Diagnostics;
using NeonSidekick.Web;
using static NeonSidekick.Viewer.WebViewNative;

namespace NeonSidekick.Viewer;

/// <summary>
/// One download of a WebView2 view (2026-12-31, the browser downloads plan; the window let the user's own go without a look back and canceled a driven
/// page's): its event's arguments, held while an address is judged (<see cref="Hold"/>, a deferral), and its operation, whose state and bytes are
/// followed to the end. On the window's thread, as everything of the view's; <see cref="Drop"/> lets go of what it holds, at its end or with the view.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WebViewDownload : IWindowDownload
{
    private readonly Action<WebViewDownload> _dropped;
    private nint _args;
    private nint _deferral;
    private nint _operation;
    private bool _stopped;
    private WindowDownloads.Entry? _entry;
    private BrowserDownloads? _own;

    private WebViewDownload(nint args, nint operation, Action<WebViewDownload> dropped)
    {
        _args = args;
        _operation = operation;
        _dropped = dropped;
        Path = DownloadPath(args) ?? "";
        Suggested = WindowDownloads.Unnumbered(Path, File.Exists);
        Url = OperationUri(operation) ?? "";
        Total = OperationBytes(operation).Total;
    }

    /// <summary>The download of a <c>DownloadStarting</c> event, or null when it can't be looked at (the caller cancels it).</summary>
    public static WebViewDownload? Of(nint args, Action<WebViewDownload> dropped)
    {
        if (DownloadOperation(args, out nint operation) < 0 || operation == 0)
        {
            return null;
        }

        AddRef(args);
        return new WebViewDownload(args, operation, dropped);
    }

    public string Url { get; }

    public string Suggested { get; }

    /// <summary>Where the browser means to save it: its folder, or the place the user picked.</summary>
    public string Path { get; }

    public long? Total { get; }

    /// <summary>The event answered later: nothing is written until <see cref="SaveTo"/> or <see cref="Refuse"/>.</summary>
    public void Hold()
    {
        if (_deferral == 0 && _args != 0 && DownloadDeferral(_args, out nint deferral) >= 0)
        {
            _deferral = deferral;
        }
    }

    /// <summary>Its end and its bytes told to <paramref name="entry"/>; <paramref name="own"/> for the user's, which its own list can start again.</summary>
    public void Follow(WindowDownloads.Entry entry, BrowserDownloads? own = null)
    {
        _entry = entry;
        _own = own;
        if (_operation == 0)
        {
            entry.Ended(ok: false);   // refused already; its place may have been refused before anyone listened (2027-01-01)
            return;
        }

        int hr = FollowOperation(_operation, OnState, OnBytes);
        if (hr < 0)
        {
            DiagnosticLog.Warn("Browser", $"A download could not be followed (0x{hr.ToString("X8", CultureInfo.InvariantCulture)}): {Path}");
        }

        OnState();   // a small one may be over before anyone listened
    }

    public void SaveTo(string path)
    {
        if (_args != 0)
        {
            if (PutDownloadPath(_args, path) < 0)
            {
                Refuse();   // never to a place it wasn't given
                _entry?.Ended(ok: false);
                return;
            }

            Answer();
        }
    }

    public void Refuse()
    {
        if (_args != 0)
        {
            CancelDownload(_args);
            Answer();
        }

        Drop();
    }

    public void Cancel()
    {
        _stopped = true;
        if (_operation != 0)
        {
            CancelOperation(_operation);
        }

        Drop();
    }

    private void Answer()
    {
        if (_deferral != 0)
        {
            CompleteDeferral(_deferral);
            Release(_deferral);
            _deferral = 0;
        }

        Release(_args);
        _args = 0;
    }

    private void OnBytes()
    {
        if (!_stopped && _operation != 0)
        {
            var (received, total) = OperationBytes(_operation);
            _entry?.Progressed(received, total);
        }
    }

    private void OnState()
    {
        if (_stopped || _operation == 0 || _entry is not { } entry)
        {
            return;
        }

        switch (OperationState(_operation))
        {
            case DownloadCompleted:
                _stopped = true;
                entry.Ended(ok: true);
                Drop();
                break;
            case DownloadInterrupted when _own is not null:
                entry.Ended(ok: false);   // the user's: kept, since their list can start it again
                break;
            case DownloadInterrupted:
                _stopped = true;
                int reason = OperationInterruptReason(_operation);
                entry.Ended(ok: false, canceled: reason == InterruptedByUser, BrowserText.DownloadReason(reason));
                if (_operation != 0)   // gone when the end was of one still held, which was refused just now (2027-01-01)
                {
                    CancelOperation(_operation);   // no part left for a later try
                }

                Drop();
                break;
            default:
                if (_own is { } folder)
                {
                    entry.Resumed(folder);
                }

                break;
        }
    }

    /// <summary>What it holds of the view's let go; nothing is told after.</summary>
    public void Drop()
    {
        _stopped = true;
        if (_args != 0)
        {
            Answer();
        }

        nint operation = _operation;
        _operation = 0;
        Release(operation);
        _dropped(this);
    }
}

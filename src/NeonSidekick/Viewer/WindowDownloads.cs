using System.Globalization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Downloads;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Web;

namespace NeonSidekick.Viewer;

/// <summary>
/// One download as the window's engine runs it (WebView2's operation, a <c>WKDownload</c>), on the window's thread. It is held when
/// <see cref="WindowDownloads"/> gets it: nothing is written until <see cref="SaveTo"/>, and <see cref="Refuse"/> writes nothing at all.
/// </summary>
internal interface IWindowDownload
{
    string Url { get; }

    /// <summary>The name the site gave it; made safe before use.</summary>
    string Suggested { get; }

    /// <summary>The held one goes on, into <paramref name="path"/>, with no word of the engine's own on the page.</summary>
    void SaveTo(string path);

    /// <summary>The held one ends unsaved.</summary>
    void Refuse();

    /// <summary>One under way is stopped, its part removed.</summary>
    void Cancel();
}

/// <summary>
/// The Browser window's downloads (2026-12-31, the browser downloads plan), both windows' alike and on the window's thread throughout. The user's own go
/// ahead as they always have and are only known here (<see cref="Own"/>), so a purge leaves a running one alone. A page the model drives
/// (<see cref="Drive"/>) is judged first: whether anything may be saved now (<see cref="PageSaves"/>), its address by the drive's own gate, since a
/// download link can skip the page's; then it is held to <c>Web › Download max (MB)</c> and the stall limit, has its row on <c>/downloads</c>, and waits
/// here for the model's next answer (<see cref="Take"/>). The drive's end (<see cref="Release"/>) leaves a running one going, the user's now.
/// </summary>
internal sealed class WindowDownloads : IDisposable
{
    /// <summary>The most a driven page may have under way at once.</summary>
    public const int MaxRunning = HeadlessBrowser.MaxDownloadsPerRead;

    /// <summary>How often a driven page's running downloads are looked at for a stall.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    private readonly Func<Action, bool> _post;
    private readonly TimeProvider _time;
    private readonly List<Entry> _all = [];
    private ITimer? _timer;
    private bool _closed;

    /// <param name="post">Runs an action on the window's thread; false once the window is gone.</param>
    public WindowDownloads(Func<Action, bool> post, TimeProvider? time = null)
    {
        _post = post ?? throw new ArgumentNullException(nameof(post));
        _time = time ?? TimeProvider.System;
    }

    /// <summary><c>download_file</c>'s stall limit, shorter in a test.</summary>
    public TimeSpan Stall { get; init; } = WebFetcher.DefaultDownloadStallTimeout;

    /// <summary>One download known here; the engine tells it how it goes.</summary>
    internal sealed class Entry(WindowDownloads owner, IWindowDownload download)
    {
        internal IWindowDownload Download { get; } = download;

        /// <summary>The drive it belongs to; null for the user's own, or once the drive is over.</summary>
        internal object? Run { get; set; }

        internal bool Driven { get; set; }

        internal string Name { get; set; } = "";

        internal string Path { get; set; } = "";

        internal string Why { get; set; } = "";

        internal PageDownloadState State { get; set; } = PageDownloadState.Running;

        internal bool Held { get; set; } = true;

        internal bool ToldRunning { get; set; }

        internal bool Told { get; set; }

        internal long Received { get; set; }

        internal long MaxBytes { get; set; }

        internal long LastByte { get; set; }

        internal IDisposable? Running { get; set; }

        internal DownloadHandle? Row { get; set; }

        internal IProgress<(long Received, long? Total)>? Bar { get; set; }

        /// <summary>Bytes came, or its size is known (null when the server gives none).</summary>
        public void Progressed(long received, long? total) => owner.OnProgress(this, received, total);

        /// <summary>It ended: whole, or cut off (<paramref name="canceled"/> when the user stopped it in the window). <paramref name="why"/> is the engine's word.</summary>
        public void Ended(bool ok, bool canceled = false, string? why = null) => owner.OnEnded(this, ok, canceled, why);

        /// <summary>The user's own, stopped short and started again from the window's own list.</summary>
        public void Resumed(BrowserDownloads folder)
        {
            if (!Driven && Running is null)
            {
                Running = folder.Running(Path);
            }
        }
    }

    /// <summary>
    /// The name a site gave the file WebView2 would save at <paramref name="path"/>: its own <c> (2)</c> after the stem taken off when the plain name is
    /// taken, as the app numbers a taken name its own way. Pure over <paramref name="exists"/>.
    /// </summary>
    public static string Unnumbered(string path, Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(exists);
        string name = System.IO.Path.GetFileName(path), extension = System.IO.Path.GetExtension(name), stem = name[..^extension.Length];
        int open = stem.LastIndexOf(" (", StringComparison.Ordinal);
        if (open <= 0 || !stem.EndsWith(')') || !stem.AsSpan(open + 2, stem.Length - open - 3).ToString().All(char.IsAsciiDigit) || stem.Length - open < 4)
        {
            return name;
        }

        string plain = stem[..open] + extension;
        return exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path) ?? "", plain)) ? plain : name;
    }

    /// <summary>The user's own, under way into <paramref name="path"/>.</summary>
    public Entry Own(IWindowDownload download, BrowserDownloads folder, string path)
    {
        ArgumentNullException.ThrowIfNull(download);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(path);
        var entry = new Entry(this, download) { Held = false, Path = path, Name = System.IO.Path.GetFileName(path), Running = folder.Running(path) };
        _all.Add(entry);
        return entry;
    }

    /// <summary>A driven page's: judged, then let go or refused; <paramref name="run"/> is the drive it is told to.</summary>
    public Entry Drive(IWindowDownload download, BrowserDriveGate gate, object run, long? total)
    {
        ArgumentNullException.ThrowIfNull(download);
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(run);
        var entry = new Entry(this, download) { Driven = true, Run = run, Name = BrowserDownloads.NameFor(download.Suggested, download.Url) };
        int running = _all.Count(e => ReferenceEquals(e.Run, run) && e.State == PageDownloadState.Running);
        _all.Add(entry);
        var saves = gate.Saves?.Invoke() ?? PageSaves.Refused(WebText.SavesNever);
        if (saves.Downloads is not { } folder)
        {
            Refuse(entry, saves.Refusal);
        }
        else if (running >= MaxRunning)
        {
            Refuse(entry, WebText.SaveTooMany(MaxRunning));
        }
        else if (total > saves.MaxBytes)
        {
            Refuse(entry, WebText.SaveTooBig(total.Value, saves.MaxBytes));
        }
        else
        {
            entry.MaxBytes = saves.MaxBytes;
            Judge(entry, gate, folder, total);
        }

        return entry;
    }

    // The address by the drive's gate, as a page's own load: at once, or held while a host is looked up or the user is asked about a local one.
    private void Judge(Entry entry, BrowserDriveGate gate, BrowserDownloads folder, long? total)
    {
        string address = entry.Download.Url;
        if (address.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) || address.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            Start(entry, folder, total);   // the page's own words: its site was let through
            return;
        }

        if (!Uri.TryCreate(address, UriKind.Absolute, out var url) || !WebFetcher.IsHttp(url))
        {
            Refuse(entry, WebText.SaveNotHttp);
            return;
        }

        var verdict = gate.Judge(url);
        switch (verdict)
        {
            case NavigationVerdict.Go:
                Start(entry, folder, total);
                break;
            case NavigationVerdict.Refuse:
                Refuse(entry, WebText.SaveHostRefused(url.Host));
                break;
            default:
                _ = AdmitAsync(entry, gate, url, verdict, folder, total);
                break;
        }
    }

    private async Task AdmitAsync(Entry entry, BrowserDriveGate gate, Uri url, NavigationVerdict verdict, BrowserDownloads folder, long? total)
    {
        bool admitted = false;
        try
        {
            admitted = await Task.Run(() => gate.Admit(url, verdict, CancellationToken.None)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or System.Net.Sockets.SocketException or System.Net.Http.HttpRequestException)
        {
            DiagnosticLog.Debug(BrowserControlText.Category, $"{ToolRedaction.LogAddress(url)}: the download's address was not judged: {ex.Message}");
        }

        _post(() =>
        {
            if (!entry.Held || entry.State != PageDownloadState.Running || _closed)   // it may have ended meanwhile (2027-01-01)
            {
                return;
            }

            if (admitted && entry.Run is not null)
            {
                Start(entry, folder, total);
            }
            else
            {
                Refuse(entry, admitted ? WebText.SaveCutOff : WebText.SaveHostRefused(url.Host));   // the drive over while it was judged: nobody's
            }
        });
    }

    private void Start(Entry entry, BrowserDownloads folder, long? total)
    {
        if (folder.TryMakeFolder(out string error) is null)
        {
            Refuse(entry, WebText.SavesNoFolder(error));
            return;
        }

        entry.Held = false;
        entry.Path = folder.FreePath(entry.Name);
        entry.Name = Path.GetFileName(entry.Path);
        entry.Running = folder.Running(entry.Path);
        entry.LastByte = _time.GetTimestamp();
        string host = Uri.TryCreate(entry.Download.Url, UriKind.Absolute, out var from) ? from.Host : "";
        entry.Row = DownloadRegistry.Current.Begin(entry.Name, DownloadKind.File, entry.Path, total, resumable: false, host, owner: () => _post(() => Stop(entry, PageDownloadState.Canceled, WebText.SaveCanceled)));
        entry.Bar = entry.Row.Wrap((IProgress<(long, long?)>?)null);
        _timer ??= _time.CreateTimer(_ => _post(Tend), null, Tick, Tick);
        DiagnosticLog.Info(BrowserControlText.Category, $"A download the page started: {ToolRedaction.LogAddress(entry.Download.Url)} to {entry.Path}.");
        entry.Download.SaveTo(entry.Path);
    }

    private void Refuse(Entry entry, string why)
    {
        entry.Held = false;
        entry.State = PageDownloadState.Refused;
        entry.Why = why;
        DiagnosticLog.Info(BrowserControlText.Category, $"A download the page started was refused: {ToolRedaction.LogAddress(entry.Download.Url)}: {why}.");
        entry.Download.Refuse();
    }

    private void OnProgress(Entry entry, long received, long? total)
    {
        if (entry.State != PageDownloadState.Running)
        {
            return;
        }

        if (received > entry.Received)
        {
            entry.Received = received;
            entry.LastByte = _time.GetTimestamp();
        }

        entry.Bar?.Report((entry.Received, total));
        long size = Math.Max(entry.Received, total ?? 0);
        if (entry.Run is not null && size > entry.MaxBytes)
        {
            Stop(entry, PageDownloadState.Failed, WebText.SaveTooBig(size, entry.MaxBytes));
        }
    }

    private void OnEnded(Entry entry, bool ok, bool canceled, string? why)
    {
        entry.Running?.Dispose();
        entry.Running = null;
        if (entry.State != PageDownloadState.Running)
        {
            return;   // stopped here: its reason stands
        }

        if (!entry.Driven)
        {
            if (ok)
            {
                _all.Remove(entry);
            }

            return;
        }

        if (!ok || entry.Held)   // a held one has no place, so nothing was saved
        {
            Finish(entry, canceled ? PageDownloadState.Canceled : PageDownloadState.Failed,
                canceled ? WebText.SaveCanceled : why is { Length: > 0 } ? WebText.SaveFailed(UntrustedText.OneLine(why)) : WebText.SaveCutOff);
            return;
        }

        try
        {
            entry.Received = new FileInfo(entry.Path).Length;
            if (!MarkOfTheWeb.IsFromInternet(entry.Path))
            {
                MarkOfTheWeb.Carry(MarkOfTheWeb.ForDownload(entry.Download.Url, _time.GetUtcNow()), [entry.Path]);   // the engine leaves a local site's unmarked
            }

            Finish(entry, PageDownloadState.Saved, "");
        }
        catch (Exception ex) when (WorkingDirectory.IsFileFailure(ex))
        {
            Finish(entry, PageDownloadState.Failed, WebText.SaveFailed(ex.Message));
        }
    }

    private void Stop(Entry entry, PageDownloadState state, string why)
    {
        if (entry.State != PageDownloadState.Running || entry.Held)
        {
            return;
        }

        Finish(entry, state, why);
        entry.Download.Cancel();
    }

    // One that ends while its address is still judged is never started (2027-01-01, the last-10 review's second series, its #3: a yes that came after
    // started it again, a row and a file nothing ended), and the engine's question about it is answered.
    private static void Finish(Entry entry, PageDownloadState state, string why)
    {
        bool held = entry.Held;
        entry.Held = false;
        entry.State = state;
        entry.Why = why;
        entry.Running?.Dispose();
        entry.Running = null;
        entry.Row?.End(state switch
        {
            PageDownloadState.Saved => DownloadState.Done,
            PageDownloadState.Canceled => DownloadState.Cancelled,
            _ => DownloadState.Failed,
        }, why);
        DiagnosticLog.Info(BrowserControlText.Category, state == PageDownloadState.Saved
            ? $"Saved {entry.Path}, {entry.Received.ToString(CultureInfo.InvariantCulture)} bytes."
            : $"{ToolRedaction.LogAddress(entry.Download.Url)}: the page's download was not saved: {why}.");
        if (held)
        {
            entry.Download.Refuse();
        }
    }

    private void Tend()
    {
        foreach (var entry in _all.Where(e => e is { Run: not null, Held: false, State: PageDownloadState.Running }).ToList())
        {
            if (_time.GetElapsedTime(entry.LastByte) > Stall)
            {
                Stop(entry, PageDownloadState.Failed, WebText.SaveStalled(Stall));
            }
        }

        if (!_all.Exists(e => e is { Run: not null, State: PageDownloadState.Running }))
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    /// <summary>Whether a download of <paramref name="run"/>'s is still under way, or still judged.</summary>
    public bool Under(object run) => _all.Exists(e => ReferenceEquals(e.Run, run) && e.State == PageDownloadState.Running);

    /// <summary>What <paramref name="run"/>'s downloads did that the model hasn't been told: each one's end once, and once that it is still coming.</summary>
    public IReadOnlyList<PageDownload> Take(object run)
    {
        List<PageDownload> taken = [];
        foreach (var entry in _all.Where(e => ReferenceEquals(e.Run, run) && !e.Told).ToList())
        {
            bool over = entry.State != PageDownloadState.Running;
            if (!over && (entry.ToldRunning || entry.Held))
            {
                continue;
            }

            entry.ToldRunning = true;
            entry.Told = over;
            taken.Add(new PageDownload(entry.Name, entry.Download.Url, entry.State, entry.Received, over && entry.State == PageDownloadState.Saved ? entry.Path : "", entry.Why));
            if (over)
            {
                _all.Remove(entry);
            }
        }

        return taken;
    }

    /// <summary>The drive over (Take over, the reply's end): what still runs goes on, held to no limit, as one of the user's own.</summary>
    public void Release(object run)
    {
        foreach (var entry in _all.Where(e => ReferenceEquals(e.Run, run)).ToList())
        {
            entry.Run = null;
            if (entry.State != PageDownloadState.Running)
            {
                _all.Remove(entry);
            }
        }
    }

    /// <summary>The window closing: whatever still runs ends with it.</summary>
    public void Dispose()
    {
        _closed = true;
        _timer?.Dispose();
        _timer = null;
        foreach (var entry in _all.Where(e => e.State == PageDownloadState.Running).ToList())
        {
            if (entry.Held)
            {
                Refuse(entry, WebText.SaveCutOff);
            }
            else if (entry.Driven)
            {
                Stop(entry, PageDownloadState.Failed, WebText.SaveCutOff);
            }

            entry.Running?.Dispose();
            entry.Running = null;
        }

        _all.Clear();
    }
}

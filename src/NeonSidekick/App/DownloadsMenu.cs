using System.Diagnostics;
using System.Globalization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Downloads;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// What the <c>/downloads</c> pane asks of the screen (2026-12-07): the partials on disk, the models drive, the embedded queue's order and acts, a
/// resume, a delete. Funcs, so the tests hand it fakes. Since 2026-12-08 (the review): whether a delete goes to the bin (#72, null: it does), the
/// acts the screen left for the idle line run after each act at the idle pane (#96, null: none), and 🧹's clear with the Paused rows nothing can
/// resume (#22, null: the finished alone). <paramref name="Drive"/> is the models drive's size and free space, <paramref name="PendingBytes"/> what the
/// running and queued downloads still write to it (2026-12-29, the drive row; null: none); both read the drive, so never on the input thread.
/// </summary>
internal sealed record DownloadsHost(
    Func<IReadOnlyList<PartialFile>> ScanPartials,
    Func<Speech.ModelStore.DriveSpace?> Drive,
    Func<IReadOnlyList<int>> QueuedRows,
    Func<DownloadEntry, PartialFile?, bool> CanResume,
    Func<DownloadEntry, PartialFile?, CancellationToken, Task> ResumeAsync,
    Func<int, bool> Unqueue,
    Func<int, int, bool> Move,
    Func<int, CancellationToken, Task<bool>> StartNowAsync,
    Func<PartialFile, string?> Delete,
    Func<bool>? DeletesToBin = null,
    Func<Task>? Settle = null,
    Func<IReadOnlyList<PartialFile>, int>? Clear = null,
    Func<long>? PendingBytes = null);

/// <summary>
/// The <c>/downloads</c> pane (2026-12-07, the user's ask): every download of this run (<see cref="DownloadRegistry"/>) and the partials on disk,
/// under Running, Queued, Paused and Finished headings, live as <c>/process</c> is (built again every <see cref="Tick"/>, or as a row changes,
/// at most every <see cref="DownloadRegistry.ProgressThrottle"/>). The title row's buttons (2026-12-29, the user's pick: they stay put) are the page's
/// own first, 🧹 clear and 🗑️ purge orphans while there are any, then the cursor's row's: ✕ cancel or 🗑️ delete, then ‖ pause, ▶ resume or ⏵ start now;
/// the hint row names the same keys. Shift+↑/↓ move a queued pick. The band under the list is the row's host, target, current file and error; the
/// caption the models drive with its used and free space on a bar, and what the partials hold.
/// </summary>
internal sealed class DownloadsMenu
{
    /// <summary>How often the list is built again with no change.</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long a draw waits for the disk scan before it goes ahead without it (2026-12-11, the user's report: <c>/downloads</c> opened slowly
    /// during downloads, the partials scan and the free-space read on the input thread first). A quick scan is drawn at once; a slow one lands
    /// on the page when it ends.
    /// </summary>
    public static readonly TimeSpan ScanWait = TimeSpan.FromMilliseconds(100);

    private readonly DownloadRegistry _registry;
    private readonly DownloadsHost _host;
    private readonly INoticeSink _transcript;
    private readonly MenuPane _pane;
    private readonly TimeProvider _time;

    /// <summary>One row of the list: a heading (<see cref="Heading"/> set), a registry row, or a partial on disk.</summary>
    internal sealed record Line(string? Heading, DownloadEntry? Entry, PartialFile? Partial)
    {
        /// <summary>What keeps the cursor on the same thing across a rebuild: the registry id, or the partial's path.</summary>
        public string Key => Partial is { } p ? "p:" + p.Path : Entry is { } e ? "r:" + e.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) : "h:" + Heading;
    }

    /// <summary>The title row's acts.</summary>
    internal enum Act
    {
        Pause,
        Resume,
        Cancel,
        StartNow,
        Delete,
        Clear,
        Purge,
    }

    public DownloadsMenu(DownloadRegistry registry, DownloadsHost host, INoticeSink transcript, MenuPane pane, TimeProvider time)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    private INoticeSink Sink => _pane.IsOpen ? _pane : _transcript;

    // ── Pure ───────────────────────────────────────────────────────────────

    /// <summary>
    /// The list: the registry's rows and the partials under their headings (<see cref="DownloadPartials.Merge"/>, then
    /// <see cref="DownloadText.Sections"/>, as the lines without the pane are built). A paused registry row a partial stands for, by target, shows
    /// once, as the partial (the file on disk is what resumes); the queued rows in the line's order (<paramref name="queued"/>). Pure.
    /// </summary>
    public static IReadOnlyList<Line> Lines(IReadOnlyList<DownloadEntry> entries, IReadOnlyList<PartialFile> partials, IReadOnlyList<int> queued)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(partials);
        ArgumentNullException.ThrowIfNull(queued);
        var lines = new List<Line>();
        foreach (var (heading, rows) in DownloadText.Sections(DownloadPartials.Merge(entries, partials), queued))
        {
            lines.Add(new Line(heading, null, null));
            lines.AddRange(rows.Select(e => new Line(null, e, e.Id < 0 ? partials[-e.Id - 1] : null)));
        }

        return lines;
    }

    /// <summary>
    /// The page's own acts (clear, purge) when they apply, then those the cursor's <paramref name="line"/> takes, in button order (2026-12-29, the user's
    /// pick: moving the cursor never moves a button; the row's led until then): cancel or delete, then pause, resume or start now, so what changes
    /// with the row is the last one alone. Pure.
    /// </summary>
    public static IReadOnlyList<Act> ActsFor(Line? line, bool canResume, bool anyFinished, bool anyOrphans)
    {
        var acts = new List<Act>();
        if (anyFinished)
        {
            acts.Add(Act.Clear);
        }

        if (anyOrphans)
        {
            acts.Add(Act.Purge);
        }

        if (line?.Entry is not { } e)
        {
            return acts;
        }

        if (line.Partial is { } partial)
        {
            acts.Add(Act.Delete);
            if (canResume && !partial.Orphan)
            {
                acts.Add(Act.Resume);
            }

            return acts;
        }

        if (e.CanCancel)
        {
            acts.Add(Act.Cancel);
        }

        if (e.CanPause)
        {
            acts.Add(Act.Pause);
        }
        else if (e.State == DownloadState.Paused && canResume)
        {
            acts.Add(Act.Resume);
        }

        if (e.State == DownloadState.Queued)
        {
            acts.Add(Act.StartNow);
        }

        return acts;
    }

    /// <summary>The hint row for <paramref name="acts"/> (<see cref="DownloadText.KeysFor"/>, 2026-12-29): each act's key and word, as its button has them. Pure.</summary>
    public static string KeysFor(IReadOnlyList<Act> acts, bool moves) => DownloadText.KeysFor(acts.Select(act => act switch
    {
        Act.Pause => DownloadText.PauseKey + " = pause",
        Act.Resume => DownloadText.PauseKey + " = resume",
        Act.Cancel => DownloadText.CancelKey + " = cancel",
        Act.StartNow => DownloadText.StartNowKey + " = start now",
        Act.Delete => DownloadText.DeleteKey + " = delete",
        Act.Clear => DownloadText.ClearKey + " = clear",
        _ => DownloadText.PurgeKey + " = purge",
    }), moves);

    /// <summary>An act's button: its title and key. Pinned through <see cref="DownloadText"/>.</summary>
    public static MenuButton ButtonOf(Act act) => act switch
    {
        Act.Pause => new(DownloadText.PauseButton, DownloadText.PauseKey),
        Act.Resume => new(DownloadText.ResumeButton, DownloadText.PauseKey),
        Act.Cancel => new(DownloadText.CancelButton, DownloadText.CancelKey),
        Act.StartNow => new(DownloadText.StartNowButton, DownloadText.StartNowKey),
        Act.Delete => new(DownloadText.DeleteButton, DownloadText.DeleteKey),
        Act.Clear => new(DownloadText.ClearButton, DownloadText.ClearKey),
        _ => new(DownloadText.PurgeButton, DownloadText.PurgeKey),
    };

    /// <summary>
    /// A row's markup: its words escaped and its bar in the theme's LEDs (<see cref="LedMeter"/>, 2026-12-29, the user's pick; █ and ░ in the text's color
    /// until then), a finished one or an orphan dim whole; a heading as the section rule.
    /// </summary>
    public static string RowMarkup(Line line, int nameCells)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.Heading is { } heading)
        {
            return SectionRule.Markup(heading);
        }

        var entry = line.Entry!;
        var (head, bar, tail) = DownloadText.RowParts(entry, nameCells);
        int lit = bar ? DownloadText.BarFilled(entry.Fraction) : 0;
        int cells = bar ? DownloadText.BarCells : 0;
        return entry.Finished || line.Partial is { Orphan: true }
            ? Theme.DimMarkup(head + LedMeter.Text(lit, 0, cells) + tail)
            : Markup.Escape(head) + LedMeter.Markup(lit, 0, cells) + Markup.Escape(tail);
    }

    // ── Screen ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Shows the list until Esc; live while open, empty or not. The disk (the partials and the drive) is read off the input thread
    /// (<see cref="DiskScan"/>, 2026-12-11): the page waits <see cref="ScanWait"/> at most, then draws with the last scan (none at first, the
    /// caption saying so) and draws again when the scan lands.
    /// </summary>
    public async Task ShowAsync(CancellationToken cancellationToken)
    {
        long opened = Stopwatch.GetTimestamp();
        var disk = new DiskScan(_host, _time);
        await WaitBrieflyAsync(disk.Request()).ConfigureAwait(false);
        string? key = null;
        Line? last = null;
        int lastRow = -1;
        string scannedAt = Fingerprint(_registry.Snapshot());
        bool drawn = false;
        try
        {
            while (true)
            {
                var entries = _registry.Snapshot();
                string fingerprint = Fingerprint(entries);
                if (fingerprint != scannedAt)
                {
                    // A download started, paused or ended: what's on disk changed with it.
                    scannedAt = fingerprint;
                    await WaitBrieflyAsync(disk.Request()).ConfigureAwait(false);
                }

                else if (entries.Any(e => e.Active))
                {
                    disk.RequestDrive();   // "used" and "to come" move on while a download runs (2026-12-29); this draw has the last read's
                }

                int landings = disk.Landings;
                var (partials, drive, pending, scanned) = disk.Latest;
                var lines = Lines(entries, partials, _host.QueuedRows());
                int cursor = CursorOf(lines, key, last, lastRow);
                var under = cursor >= 0 && cursor < lines.Count ? lines[cursor] : null;
                var acts = ActsFor(under, under?.Entry is { } ue && _host.CanResume(ue, under.Partial), AnyToClear(entries, partials), partials.Any(p => p.Orphan));
                bool moves = under?.Entry is { State: DownloadState.Queued } && lines.Count(l => l.Entry is { State: DownloadState.Queued }) > 1;
                var page = PageOf(lines, acts, moves, scanned ? drive : null, scanned ? pending : 0, scanned ? partials : null, _pane.ListWidth(side: false));
                if (!drawn)
                {
                    drawn = true;
                    DiagnosticLog.Debug("Downloads", string.Create(CultureInfo.InvariantCulture,
                        $"/downloads drawn {Stopwatch.GetElapsedTime(opened).TotalMilliseconds:0} ms after it opened{(scanned ? "" : ", the disk scan still running")}."));
                }

                var picked = await PickLiveAsync(page, Math.Max(0, cursor), lines, disk, landings, cancellationToken).ConfigureAwait(false);
                if (picked is not { } pick)
                {
                    return;
                }

                var at = pick.Row >= 0 && pick.Row < lines.Count ? lines[pick.Row] : null;
                key = at?.Key ?? key;
                last = at ?? last;
                lastRow = pick.Row;
                if (pick.Refresh)
                {
                    // Each tick moves the embedded line on where the user is (2026-12-08, review #64): a pick's end no longer waits for the pane's Esc.
                    if (_host.Settle is { } tick)
                    {
                        await tick().ConfigureAwait(false);
                    }

                    continue;
                }

                if (pick.Move != 0 && at?.Entry is { State: DownloadState.Queued } moved)
                {
                    // Shift/Alt+Home/End to the top or the bottom of the line (2026-12-08, review #47), a step at a time until the host says no.
                    int step = Math.Sign(pick.Move);
                    int steps = pick.Move is int.MinValue or int.MaxValue ? lines.Count : 1;
                    for (int i = 0; i < steps && _host.Move(moved.Id, step); i++)
                    {
                    }

                    continue;
                }

                // Del (review #47): ✕ on a queued pick, 🗑️ on a partial, asking as those do.
                var act = pick.Remove ? RemoveAct(at) : pick.Button >= 0 && pick.Button < acts.Count ? acts[pick.Button] : (Act?)null;
                if (act is { } chosen)
                {
                    if (chosen is Act.Delete or Act.Purge or Act.Clear)
                    {
                        // What deletes (or clears by what's on disk) reads the disk as it is now, never a scan from before (2026-12-11).
                        await disk.Request().ConfigureAwait(false);
                        partials = disk.Latest.Partials;
                        if (at?.Partial is { } was)
                        {
                            var now = partials.FirstOrDefault(p => string.Equals(p.Path, was.Path, StringComparison.OrdinalIgnoreCase));
                            at = now is null ? null : at with { Partial = now };
                        }
                    }

                    await DoAsync(chosen, at, partials, cancellationToken).ConfigureAwait(false);
                    if (_host.Settle is { } settle)
                    {
                        await settle().ConfigureAwait(false);
                    }

                    scannedAt = Fingerprint(_registry.Snapshot());
                    await WaitBrieflyAsync(disk.Request()).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>
    /// The page. <paramref name="partials"/> null: the first disk scan still runs, and the caption says so. The box under the list has the rows its
    /// fullest listed row's details take, from <see cref="MinFooterRows"/> to the pane's most (2026-12-29, the user's pick; always five until then),
    /// over every row, so it keeps its size as the cursor moves.
    /// </summary>
    internal static MenuPage PageOf(IReadOnlyList<Line> lines, IReadOnlyList<Act> acts, bool moves, Speech.ModelStore.DriveSpace? drive, long pending, IReadOnlyList<PartialFile>? partials, int width)
    {
        string caption = MenuPane.NoPointer + DownloadText.CheckingDisk;
        (int, int)? meter = null;
        if (partials is not null)
        {
            (caption, meter) = DownloadText.DriveLine(drive, pending, width < DownloadText.DriveWideWidth - 1 ? DownloadText.DriveCells / 2 : DownloadText.DriveCells);
            caption = MenuPane.NoPointer + caption
                + (partials.Count == 0 ? "" : "\n" + MenuPane.NoPointer + DownloadText.PartialsLine(partials.Count, DownloadPartials.Bytes(partials)));
        }

        if (lines.Count == 0)
        {
            return new MenuPage(DownloadText.Title, [Theme.DimMarkup(DownloadText.NoneYet)], MenuPane.EmptyKeys)
            {
                Placeholder = true,
                Caption = caption,
                CaptionKeepLines = true,
                CaptionColumns = true,
                CaptionMeter = meter,
                Buttons = acts.Count > 0 ? [.. acts.Select(ButtonOf)] : null,
            };
        }

        int cells = DownloadText.NameCells(lines.Where(l => l.Entry is not null).Select(l => l.Entry!));
        var headings = new HashSet<int>(lines.Select((l, i) => (l, i)).Where(x => x.l.Heading is not null).Select(x => x.i));
        return new MenuPage(DownloadText.Title, [.. lines.Select(l => RowMarkup(l, cells))], KeysFor(acts, moves))
        {
            Buttons = [.. acts.Select(ButtonOf)],
            Caption = caption,
            CaptionKeepLines = true,
            CaptionColumns = true,
            CaptionMeter = meter,
            Headings = headings,
            Moves = true,
            FooterRows = Math.Clamp(lines.Max(l => l.Entry is { } e ? DownloadText.Footer(e).Count : 0), MinFooterRows, MenuPane.FooterRows),
            Footer = (_, row) => row >= 0 && row < lines.Count && lines[row].Entry is { } e
                ? new MenuFooter(string.Join('\n', DownloadText.Footer(e))) { KeepLines = true }
                : null,
        };
    }

    /// <summary>The fewest rows the box under the list has: a host, a target and a line more.</summary>
    internal const int MinFooterRows = 3;

    // Del's act on a row: ✕ for a queued pick, 🗑️ for a partial; none for anything else.
    private static Act? RemoveAct(Line? line) =>
        line?.Partial is not null ? Act.Delete : line?.Entry is { State: DownloadState.Queued } ? Act.Cancel : null;

    /// <summary>
    /// Where the cursor goes on a rebuild (2026-12-08, review #45): the row <paramref name="key"/> names; else the same download in its new shape
    /// (a paused row now its partial on disk, a partial now resuming as a row, a row given a fresh id: <see cref="DownloadPartials.SameDownload"/>
    /// both ways, or the same kind and target); else the nearest row that isn't a heading at <paramref name="lastRow"/>, as <c>/process</c> does;
    /// else the first such row. Pure.
    /// </summary>
    internal static int CursorOf(IReadOnlyList<Line> lines, string? key, Line? last = null, int lastRow = -1)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (key is not null)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Key == key)
                {
                    return i;
                }
            }
        }

        if (last?.Entry is { } was)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Entry is { } now && SameThing(was, last.Partial, now, lines[i].Partial))
                {
                    return i;
                }
            }
        }

        if (lastRow >= 0 && lines.Count > 0)
        {
            int at = Math.Clamp(lastRow, 0, lines.Count - 1);
            for (int d = 0; d < lines.Count; d++)
            {
                if (at + d < lines.Count && lines[at + d].Heading is null)
                {
                    return at + d;
                }

                if (at - d >= 0 && lines[at - d].Heading is null)
                {
                    return at - d;
                }
            }
        }

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Heading is null)
            {
                return i;
            }
        }

        return 0;
    }

    // One download in two shapes: a row and the partial it left (either way round), or two rows of one kind and target.
    private static bool SameThing(DownloadEntry was, PartialFile? wasPartial, DownloadEntry now, PartialFile? nowPartial) =>
        (wasPartial, nowPartial) switch
        {
            (null, { } p) => DownloadPartials.SameDownload(was, p),
            ({ } p, null) => DownloadPartials.SameDownload(now, p),
            (null, null) => was.Kind == now.Kind && was.Target.Length > 0 && string.Equals(was.Target, now.Target, StringComparison.OrdinalIgnoreCase),
            _ => false,
        };

    // What a rescan follows: each row's id and state.
    private static string Fingerprint(IReadOnlyList<DownloadEntry> entries) =>
        string.Join(',', entries.Select(e => e.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (int)e.State));

    /// <summary>
    /// One live pick: stale after <see cref="Tick"/>, sooner when the registry changes (<see cref="DownloadRegistry.ProgressThrottle"/>), and at
    /// once when the cursor moves to another row, so the title row's buttons are always the cursor's row's.
    /// </summary>
    private async Task<MenuPick?> PickLiveAsync(MenuPage page, int cursor, IReadOnlyList<Line> lines, DiskScan disk, int landings, CancellationToken cancellationToken)
    {
        using var stale = new CancellationTokenSource(Tick, _time);
        int soon = 0;
        void Changed()
        {
            if (Interlocked.Exchange(ref soon, 1) == 0)
            {
                try
                {
                    stale.CancelAfter(DownloadRegistry.ProgressThrottle);
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        // A scan that lands while the page is up draws it again at once (2026-12-11): its partials and the drive, or a changed set.
        void Landed()
        {
            try
            {
                stale.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        _registry.Changed += Changed;
        disk.Landed += Landed;
        if (disk.Landings != landings)
        {
            Landed();
        }

        try
        {
            return await _pane.PickAsync(page, cursor, cancellationToken, row =>
            {
                if (row != cursor && row >= 0 && row < lines.Count && lines[row].Heading is null)
                {
                    try
                    {
                        stale.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }
            }, stale.Token).ConfigureAwait(false);
        }
        finally
        {
            _registry.Changed -= Changed;
            disk.Landed -= Landed;
        }
    }

    // A scan's wait before a draw: ScanWait at most, on the pane's clock; a scan that fails is left to the next.
    private async Task WaitBrieflyAsync(Task scan)
    {
        if (!scan.IsCompleted)
        {
            using var wait = new CancellationTokenSource();
            var delay = Task.Delay(ScanWait, _time, wait.Token);
            await Task.WhenAny(scan, delay).ConfigureAwait(false);
            await wait.CancelAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The disk as <c>/downloads</c> last read it (2026-12-11): the partials and the models drive, each read on a pool thread, one scan at a time;
    /// a request while one runs makes it run once more when it ends, so the task a request returns ends after a scan begun after it. A scan
    /// that throws ends its task faulted (a draw's brief wait ignores that; a delete's wait sees it) and the next request starts afresh.
    /// The drive alone is read by <see cref="RequestDrive"/> too (2026-12-29), while a download runs.
    /// </summary>
    private sealed class DiskScan(DownloadsHost host, TimeProvider time)
    {
        private readonly Lock _gate = new();
        private Task? _running;
        private bool _again;
        private IReadOnlyList<PartialFile> _partials = [];
        private Speech.ModelStore.DriveSpace? _drive;
        private long _pending;
        private long _driveAsked = time.GetTimestamp();
        private bool _driveReading;
        private bool _scanned;
        private int _landings;

        /// <summary>Told on the scanning thread after each scan lands.</summary>
        public event Action? Landed;

        /// <summary>The last scan's partials, the drive and what is still to come on it as last read, and whether any scan has landed yet.</summary>
        public (IReadOnlyList<PartialFile> Partials, Speech.ModelStore.DriveSpace? Drive, long Pending, bool Scanned) Latest
        {
            get
            {
                lock (_gate)
                {
                    return (_partials, _drive, _pending, _scanned);
                }
            }
        }

        /// <summary>How many scans have landed: a page notes it when built, so one landing before the page listens still draws it again.</summary>
        public int Landings
        {
            get
            {
                lock (_gate)
                {
                    return _landings;
                }
            }
        }

        /// <summary>A scan: started now, or once more after the one running.</summary>
        public Task Request()
        {
            lock (_gate)
            {
                if (_running is { } running)
                {
                    _again = true;
                    return running;
                }

                _running = Task.Run(Scan);
                return _running;
            }
        }

        /// <summary>
        /// The drive and what is still to come, read again on a pool thread, at most once a <see cref="Tick"/> however often the page is drawn. Its
        /// landing tells no one: the next draw takes it, or each landing would draw and each draw would read again.
        /// </summary>
        public void RequestDrive()
        {
            lock (_gate)
            {
                if (_driveReading || _running is not null || time.GetElapsedTime(_driveAsked) < Tick)
                {
                    return;
                }

                _driveReading = true;
                _driveAsked = time.GetTimestamp();
            }

            _ = Task.Run(() =>
            {
                try
                {
                    var (drive, pending) = (host.Drive(), host.PendingBytes?.Invoke() ?? 0);
                    lock (_gate)
                    {
                        (_drive, _pending) = (drive, pending);
                    }
                }
                finally
                {
                    lock (_gate)
                    {
                        _driveReading = false;
                    }
                }
            });
        }

        private void Scan()
        {
            bool ended = false;
            try
            {
                while (!ended)
                {
                    long start = Stopwatch.GetTimestamp();
                    var partials = host.ScanPartials();
                    double scanMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    start = Stopwatch.GetTimestamp();
                    var (drive, pending) = (host.Drive(), host.PendingBytes?.Invoke() ?? 0);
                    double freeMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    DiagnosticLog.Debug("Downloads", string.Create(CultureInfo.InvariantCulture,
                        $"The partials scan took {scanMs:0} ms ({partials.Count} found), the drive read {freeMs:0} ms."));
                    lock (_gate)
                    {
                        _partials = partials;
                        (_drive, _pending) = (drive, pending);
                        _scanned = true;
                        _landings++;
                        ended = !_again;
                        _again = false;
                        if (ended)
                        {
                            _running = null;   // under the lock with the last landing: a request after it starts a new scan
                        }
                    }

                    Landed?.Invoke();
                }
            }
            finally
            {
                if (!ended)
                {
                    lock (_gate)
                    {
                        _running = null;
                        _again = false;
                    }
                }
            }
        }
    }

    // 🧹 shows while a row is finished, or a Paused row of this run has nothing left to resume (no partial stands for it, ▶ can't start it).
    private bool AnyToClear(IReadOnlyList<DownloadEntry> entries, IReadOnlyList<PartialFile> partials) =>
        entries.Any(e => e.Finished)
        || (_host.Clear is not null && entries.Any(e => e.State == DownloadState.Paused && !_host.CanResume(e, null) && !partials.Any(p => DownloadPartials.SameDownload(e, p))));

    private bool ToBin => _host.DeletesToBin?.Invoke() ?? true;

    /// <summary>
    /// One act on the row it was picked for. A registry row is read again first and the act checked against what it takes now (2026-12-08, review
    /// #75: a key typed ahead after ↓ ran the act the old row offered on the new one, a ▶ on a running download picking it twice); gone, or no
    /// longer offering it, nothing happens. A partial's row is checked the same way (review #62: a ✕ typed ahead onto a partial).
    /// </summary>
    private async Task DoAsync(Act act, Line? line, IReadOnlyList<PartialFile> partials, CancellationToken cancellationToken)
    {
        if (line?.Entry is { Id: > 0 } listed && act is Act.Pause or Act.Resume or Act.Cancel or Act.StartNow)
        {
            if (_registry.Find(listed.Id)?.Entry() is not { } fresh)
            {
                return;
            }

            line = line with { Entry = fresh };
            if (!ActsFor(line, _host.CanResume(fresh, line.Partial), anyFinished: false, anyOrphans: false).Contains(act))
            {
                return;
            }
        }
        else if (line?.Entry is { Id: < 0 } partialRow && act is Act.Pause or Act.Resume or Act.Cancel or Act.StartNow or Act.Delete
            && !ActsFor(line, _host.CanResume(partialRow, line.Partial), anyFinished: false, anyOrphans: false).Contains(act))
        {
            return;
        }

        var entry = line?.Entry;
        switch (act)
        {
            case Act.Pause when entry is not null:
                if (_registry.Pause(entry.Id))
                {
                    Sink.Notice(DownloadText.Pausing(entry.Name));
                }

                break;
            case Act.Resume when entry is not null:
                await _host.ResumeAsync(entry, line!.Partial, cancellationToken).ConfigureAwait(false);
                break;
            case Act.Cancel when entry is not null:
                await CancelAsync(entry, cancellationToken).ConfigureAwait(false);
                break;
            case Act.StartNow when entry is not null:
                await _host.StartNowAsync(entry.Id, cancellationToken).ConfigureAwait(false);
                break;
            case Act.Delete when line?.Partial is { } partial:
                if (await ConfirmAsync(DownloadText.DeletePrompt(partial.Name, partial.Bytes, ToBin), cancellationToken).ConfigureAwait(false))
                {
                    Said(partial.Name, _host.Delete(partial));
                }
                else
                {
                    Sink.Notice(ChatScreen.KeptNotice);
                }

                break;
            case Act.Clear:
                Sink.Notice(DownloadText.Cleared(_host.Clear is { } clear ? clear(partials) : _registry.ClearFinished()));
                break;
            case Act.Purge:
                await PurgeAsync(partials, cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private void Said(string name, string? failure)
    {
        if (failure is null)
        {
            Sink.Notice(DownloadText.Deleted(name));
        }
        else
        {
            Sink.Error(DownloadText.DeleteFailed(name, failure));
        }
    }

    // ✕: a queued pick leaves the line; the update's row is /update cancel itself, with no question of its own; a resumable one asks first, as
    // its partial goes with it.
    private async Task CancelAsync(DownloadEntry entry, CancellationToken cancellationToken)
    {
        if (entry.State == DownloadState.Queued)
        {
            if (_host.Unqueue(entry.Id))
            {
                Sink.Notice(DownloadText.Unqueued(entry.Name));
            }

            return;
        }

        if (entry.Resumable && !entry.CancelOnly
            && !await ConfirmAsync(DownloadText.CancelPrompt(entry.Name), cancellationToken).ConfigureAwait(false))
        {
            Sink.Notice(ChatScreen.KeptNotice);
            return;
        }

        if (_registry.Cancel(entry.Id))
        {
            Sink.Notice(DownloadText.Cancelling);
        }
    }

    private async Task PurgeAsync(IReadOnlyList<PartialFile> partials, CancellationToken cancellationToken)
    {
        var orphans = partials.Where(p => p.Orphan).ToList();
        if (orphans.Count == 0 || !await ConfirmAsync(DownloadText.PurgePrompt(orphans.Count, DownloadPartials.Bytes(orphans), ToBin), cancellationToken).ConfigureAwait(false))
        {
            Sink.Notice(ChatScreen.KeptNotice);
            return;
        }

        int deleted = 0;
        foreach (var orphan in orphans)
        {
            // The host checks again right before each delete (a download may have started writing it since the scan) and refuses with
            // DownloadText.DownloadingNow, said as any failure (2026-12-08, review #22: it was skipped without a word).
            if (_host.Delete(orphan) is { } failure)
            {
                Sink.Error(DownloadText.DeleteFailed(orphan.Name, failure));
            }
            else
            {
                deleted++;
            }
        }

        Sink.Notice(DownloadText.Purged(deleted));
    }

    // The yes/no page under the list, the cursor on No: true for Yes alone.
    private async Task<bool> ConfirmAsync(string question, CancellationToken cancellationToken)
    {
        var page = new MenuPage(question, SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys };
        var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        return picked is { Row: 1 };
    }
}

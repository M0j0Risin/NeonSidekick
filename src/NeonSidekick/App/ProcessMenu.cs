using NeonSidekick.Shell;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The bare <c>/process</c> screen (2026-10-05, the user's ask: the info pane's rows could not be picked, so opening one meant
/// typing its id): every background process of the registry on a <see cref="MenuPane"/> page, oldest first, the row
/// <see cref="ProcessWindowText.Row"/>'s (an ended one dim) under the count (<see cref="ShellText.ListHeader"/>). Enter or a
/// double-click opens the highlighted one in the process window, the pane kept open; the <see cref="KillButton"/> on the title
/// row (a click, or <see cref="KillKey"/>) stops it after a yes/no kept under the list (the cursor on No), through
/// <see cref="ProcessRegistry.StopByUser"/> as the window's Ctrl+K twice does — so its exit is the chat's "stopped by you" line
/// and a seeded poll, as there. The <see cref="QueueMenu"/> shape: it opens under a reply too (a <c>Pane</c>-class command),
/// where both acts are safe — the window is its own thread and the stop writes nothing to the screen. Without the pane the screen
/// prints the lines instead (<c>ChatScreen.ListProcessesAsync</c>).
/// <para>The state filter (2026-10-11, the user's ask: the running ones were lost among the finished): after the kill button, a radio
/// pair (running, ended) until later on 2026-10-13, since then one button (<see cref="FilterButton"/>, key f) stepping all → running →
/// ended, lit while it filters. Nothing is saved: every visit starts on running while any runs, else all (2026-12-05, the user's ask:
/// the ended rows crowded what's live). The count over the rows stays the whole list's; a filter that leaves nothing shows
/// <see cref="NoMatchLine"/> and keeps the pane open.</para>
/// <para>Foreground runs (2026-12-05, the user's ask): the model's <c>run_command</c> and <c>execute_code</c>, your <c>/cmd</c> and the Ralph
/// check while they run, under a Foreground heading ahead of the Background ones (the headings only when both have rows). The kill stops
/// one through <see cref="ProcessRegistry.StopForeground"/>, and the <see cref="BackgroundButton"/> (b) moves a <c>run_command</c> or
/// <c>/cmd</c> run to the background after a yes/no (<see cref="ProcessRegistry.Background"/>).</para>
/// <para>Live (2026-12-05, the user's ask): the page is built again every second (<see cref="Tick"/>) with no key, so the times run, a run
/// started meanwhile shows and one that ended dims; and while the cursor's process runs the band under the list is its newest output,
/// refreshed as it comes (at most every <see cref="BandThrottle"/>). The yes/no pages aren't live.</para>
/// </summary>
internal sealed class ProcessMenu
{
    // The label and the key hints. Pinned.
    public const string Title = ChatScreen.ProcessToolGlyph + " Process";
    public const string Keys = "Enter = open window · k = kill · b = background · f = filter · Esc = close";   // f since later on 2026-10-13 (r / e before); b since 2026-12-05

    /// <summary>
    /// The title row's button: the highlighted process stopped, after a yes/no. Two spaces after the glyph (2026-10-05, the user's
    /// ask: it read as "✖kill" — Windows Terminal draws ✖ from the colour emoji font two cells wide over the one space after it,
    /// though it and <see cref="UI.TextCells"/> count one, as the yolo button's ⚠ was until 2026-11-23).
    /// </summary>
    public const string KillButton = "✖  kill";

    /// <summary>The key that is the button.</summary>
    public const char KillKey = 'k';

    /// <summary>
    /// The button that moves a foreground run to the background (2026-12-05, the user's ask), after a yes/no. One space after ⇣ (U+21E3, no emoji
    /// presentation, so one cell as counted). Pinned.
    /// </summary>
    public const string BackgroundButton = "⇣ background";

    /// <summary>Its key.</summary>
    public const char BackgroundKey = 'b';

    /// <summary>
    /// The filter button's titles: every process, the running ones alone, the ended ones alone (2026-10-11 as a radio pair, running and
    /// ended; one cycling button since later on 2026-10-13, the user's call, <c>/queue</c>'s shape, keeping the pair's glyph titles). Pinned.
    /// </summary>
    public const string AllButton = "show: all";

    public const string RunningButton = "● running";

    public const string EndedButton = "○ ended";

    /// <summary>The filter button's key (r and e for the pair until later on 2026-10-13).</summary>
    public const char FilterKey = 'f';

    /// <summary>The buttons' indices on the title row (2026-12-05: named, so ⇣ never reaches the kill).</summary>
    public const int KillIndex = 0;

    public const int BackgroundIndex = 1;

    public const int FilterIndex = 2;

    /// <summary>How often the list is built again with no key (2026-12-05).</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    /// <summary>The least time between two band refreshes from the cursor's output (2026-12-05): a chatty <c>npm run dev</c> can't flood the pane.</summary>
    public static readonly TimeSpan BandThrottle = TimeSpan.FromMilliseconds(250);

    /// <summary>The filter button's title under <paramref name="running"/> (null = no filter, true = the running ones, false = the ended ones). Pinned.</summary>
    public static string FilterButton(bool? running) => running switch
    {
        true => RunningButton,
        false => EndedButton,
        _ => AllButton,
    };

    /// <summary>
    /// The page's buttons under <paramref name="running"/>: kill, background, then the filter button showing the filter in force, lit while it
    /// filters (<see cref="MenuButton.On"/>).
    /// </summary>
    public static IReadOnlyList<MenuButton> ButtonsFor(bool? running) =>
        [new(KillButton, KillKey), new(BackgroundButton, BackgroundKey), new(FilterButton(running), FilterKey, running is not null)];

    /// <summary>The filter after <paramref name="running"/>: all, running, ended, all again. Pure.</summary>
    public static bool? Next(bool? running) => running switch
    {
        null => true,
        true => false,
        false => null,
    };

    /// <summary>The filter a visit opens on (2026-12-05): running while any of <paramref name="sessions"/> runs, else all. Pure.</summary>
    public static bool? OpeningFilter(IEnumerable<ProcessSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return sessions.Any(s => !s.HasExited) ? true : null;
    }

    /// <summary>Whether <paramref name="session"/> stays under <paramref name="running"/>.</summary>
    public static bool Matches(bool? running, ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return running is not { } wanted || wanted == !session.HasExited;
    }

    /// <summary>The one dim row when the filter leaves nothing. Pinned.</summary>
    public static string NoMatchLine(bool running) => running ? "No running processes." : "No ended processes.";

    /// <summary>What a declined kill says on the status line: the transcript's word.</summary>
    public const string KeptNotice = ChatScreen.KeptNotice;

    private readonly ProcessRegistry _processes;
    private readonly INoticeSink _transcript;
    private readonly MenuPane _pane;
    private readonly Func<ProcessSession, INoticeSink, bool> _open;
    private readonly TimeProvider _time;

    // The cursor's process (set at each build and by the pane's highlighted callback) and the band's pid pin for it (Item #18, Design 9).
    private ProcessSession? _under;
    private ProcessSession? _pinned;
    private long _pinAt;

    /// <param name="processes">The registry: the list is read when the pane opens, at every tick and after every act.</param>
    /// <param name="transcript">Where the lines outside the pane go: the screen's transcript, or its deferring sink under a reply.</param>
    /// <param name="pane">The menu host in the bottom pane.</param>
    /// <param name="open">What Enter hands the session to: the screen's process window opener, saying how it went through the sink it is given.</param>
    /// <param name="time">The pane's clock (2026-12-05): the live tick and the band's throttle.</param>
    public ProcessMenu(ProcessRegistry processes, INoticeSink transcript, MenuPane pane, Func<ProcessSession, INoticeSink, bool> open, TimeProvider time)
    {
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
        _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>Where a notice goes: the pane's status line while the list is open there, else the transcript.</summary>
    private INoticeSink Sink => _pane.IsOpen ? _pane : _transcript;

    // ── Pinned statics ──────────────────────────────────────────────────────

    /// <summary>A list row: <see cref="ProcessWindowText.Row"/> escaped, dim once the process has ended; <paramref name="idCells"/> pads the id (2026-12-05).</summary>
    public static string RowMarkup(ProcessSession session, int idCells = 0)
    {
        ArgumentNullException.ThrowIfNull(session);
        string row = ProcessWindowText.Row(session, idCells);
        return session.HasExited ? Theme.DimMarkup(row) : Markup.Escape(row);
    }

    /// <summary>The widest id among <paramref name="sessions"/> (2026-12-05): the rows pad to it so their columns line up. Pure.</summary>
    public static int IdCells(IEnumerable<ProcessSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return sessions.Select(s => s.Id.Length).DefaultIfEmpty(0).Max();
    }

    /// <summary>The count over the rows: <see cref="ShellText.ListHeader"/>'s.</summary>
    public static string Caption(IReadOnlyList<ProcessSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return ShellText.ListHeader(sessions.Count, sessions.Count(s => !s.HasExited));
    }

    /// <summary>The question before the kill: <c>⚡ Stop proc_3f2a1b (npm run dev)?</c></summary>
    public static string KillPrompt(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return ChatScreen.ProcessToolGlyph + " Stop " + session.Id + " (" + ProcessWindowText.Label(session.Label) + ")?";
    }

    /// <summary>
    /// The line under a foreground run's kill question (2026-12-05): what its waiter gets; null for a background run. Pinned.
    /// </summary>
    public static string? KillCaption(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Moved || session.Mine && session.Owner is null ? null : session.Owner switch
        {
            ForegroundOwner.RunCommand or ForegroundOwner.ExecuteCode => "The model gets what it printed so far.",
            ForegroundOwner.Cmd => "Your /cmd keeps what it printed so far.",
            ForegroundOwner.Verify => "The Ralph loop stops.",
            _ => null,
        };
    }

    /// <summary>The question before a move to the background (2026-12-05): <c>⚡ Move run_7c1e09 (dotnet test …) to the background?</c> Pinned.</summary>
    public static string BackgroundPrompt(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return ChatScreen.ProcessToolGlyph + " Move " + session.Id + " (" + ProcessWindowText.Label(session.Label) + ") to the background?";
    }

    /// <summary>The line under it: who stops waiting. Pinned.</summary>
    public static string BackgroundCaption(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Owner == ForegroundOwner.Cmd ? "Your /cmd stops waiting; it keeps running." : "The model stops waiting; it keeps running.";
    }

    /// <summary>A declined move: the run stays where it was. Pinned.</summary>
    public static string KeptForegroundNotice(string id) => "(" + ChatScreen.ProcessToolGlyph + " " + id + " kept in the foreground)";

    /// <summary>
    /// What a move to the background said (2026-12-05), the pane's and the window's alike: moved, or why not — already in the background, a
    /// Ralph check, an <c>execute_code</c> run, ended, at the cap, the app closing. Pinned.
    /// </summary>
    public static string BackgroundNotice(BackgroundOutcome outcome, ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        string glyph = ChatScreen.ProcessToolGlyph;
        return outcome switch
        {
            BackgroundOutcome.Moved => "(" + glyph + " " + session.Id + " moved to the background)",
            BackgroundOutcome.AlreadyBackground => "(" + glyph + " " + session.Id + " runs in the background already)",
            BackgroundOutcome.RalphCheck => "(" + glyph + " " + session.Id + " can't move: the Ralph check waits for its result)",
            BackgroundOutcome.Script => "(" + glyph + " " + session.Id + " can't move: execute_code's script folder goes when it ends)",
            BackgroundOutcome.AtCap => ShellText.TooManyProcesses(ProcessRegistry.MaxRunning),
            BackgroundOutcome.ShuttingDown => "(" + glyph + " " + session.Id + " can't move: the app is closing)",
            _ => EndedNotice(session),
        };
    }

    /// <summary>The kill sent: the exit's own line follows in the chat.</summary>
    public static string StoppingNotice(string id) => "(" + ChatScreen.ProcessToolGlyph + " stopping " + id + ")";

    /// <summary>The kill on a process that has ended already (or ended while the question stood): its state, nothing done.</summary>
    public static string EndedNotice(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return "(" + ChatScreen.ProcessToolGlyph + " " + session.Id + " has ended: " + ProcessWindowText.State(session) + ")";
    }

    /// <summary>
    /// The row <paramref name="session"/> stands on in <paramref name="rows"/> (the list read again; null rows are headings), or, once it is
    /// gone, the row it stood on (<paramref name="row"/>) kept in range.
    /// </summary>
    public static int CursorAfter(IReadOnlyList<ProcessSession?> rows, ProcessSession session, int row)
    {
        ArgumentNullException.ThrowIfNull(rows);
        for (int i = 0; i < rows.Count; i++)
        {
            if (ReferenceEquals(rows[i], session))
            {
                return i;
            }
        }

        return Math.Clamp(row, 0, Math.Max(0, rows.Count - 1));
    }

    /// <summary>
    /// The page's rows under <paramref name="running"/> (2026-12-05): the foreground runs that match, then the background ones (none under
    /// ended: a foreground run that ends leaves the list), a null heading row before each when both have rows. Pure.
    /// </summary>
    public static IReadOnlyList<ProcessSession?> Rows(IReadOnlyList<ProcessSession> foreground, IReadOnlyList<ProcessSession> background, bool? running)
    {
        ArgumentNullException.ThrowIfNull(foreground);
        ArgumentNullException.ThrowIfNull(background);
        var front = running == false ? [] : foreground.Where(s => Matches(running, s)).ToList();
        var back = background.Where(s => Matches(running, s)).ToList();
        bool headed = front.Count > 0 && back.Count > 0;
        var rows = new List<ProcessSession?>();
        if (headed)
        {
            rows.Add(null);
        }

        rows.AddRange(front);
        if (headed)
        {
            rows.Add(null);
        }

        rows.AddRange(back);
        return rows;
    }

    // ── Screen ──────────────────────────────────────────────────────────────

    /// <summary>Shows the list until ESC; none to show is <see cref="ProcessWindowText.NoneYet"/>, live too (a run started meanwhile shows).</summary>
    public async Task ShowAsync(CancellationToken cancellationToken)
    {
        var (foreground, background) = Read();
        bool? running = OpeningFilter(foreground.Concat(background));
        bool wasEmpty = foreground.Count == 0 && background.Count == 0;
        int cursor = -1;
        try
        {
            while (true)
            {
                var all = foreground.Concat(background).ToList();
                bool empty = all.Count == 0;
                if (wasEmpty && !empty)
                {
                    // A run appeared on the empty page: the filter a visit would open on.
                    running = OpeningFilter(all);
                }

                wasEmpty = empty;
                var entries = empty ? [] : Rows(foreground, background, running);
                var sessions = entries.OfType<ProcessSession>().ToList();
                MenuPage page;
                if (empty)
                {
                    // Nothing running or kept (2026-12-05): ShowEmptyAsync's page, but live.
                    page = new MenuPage(Title, [Theme.DimMarkup(ProcessWindowText.NoneYet)], MenuPane.EmptyKeys) { Placeholder = true, Caption = ShellText.ListHeader(0, 0) };
                }
                else
                {
                    int idCells = IdCells(sessions);
                    bool headed = entries.Count > sessions.Count;
                    var rows = sessions.Count == 0
                        ? new List<string> { Theme.DimMarkup(NoMatchLine(running == true)) }
                        : entries.Select((s, i) => s is not null ? RowMarkup(s, idCells)
                            : SectionRule.Markup(i == 0 ? ProcessWindowText.ForegroundHeading : ProcessWindowText.BackgroundHeading)).ToList();

                    page = new MenuPage(Title, rows, Keys)
                    {
                        Buttons = ButtonsFor(running),
                        Caption = Caption(all),
                        Placeholder = sessions.Count == 0,
                        Headings = headed ? new HashSet<int> { 0, Enumerable.Range(1, entries.Count - 1).First(i => entries[i] is null) } : null,
                        Footer = (_, row) => row >= 0 && row < entries.Count && entries[row] is { } s ? ProcessWindowText.Footer(s, rows => PinFor(s, rows)) : null,
                    };
                }

                if (cursor < 0)
                {
                    cursor = FirstSessionRow(entries);
                }

                _under = cursor >= 0 && cursor < entries.Count ? entries[cursor] : null;
                var picked = await PickLiveAsync(page, cursor, entries, sessions, cancellationToken).ConfigureAwait(false);
                if (picked is not { } pick)
                {
                    return;
                }

                var under = pick.Row >= 0 && pick.Row < entries.Count ? entries[pick.Row] : null;
                if (pick.Refresh)
                {
                    // The tick, or the cursor's output (2026-12-05): read again, the cursor kept on its process; no open, no kill.
                    (foreground, background) = Read();
                    var next = Rows(foreground, background, running);
                    cursor = under is null ? FirstSessionRow(next) : CursorAfter(next, under, pick.Row);
                    continue;
                }

                if (empty)
                {
                    continue;   // Enter on the placeholder: nothing to do
                }

                if (pick.Button == FilterIndex)
                {
                    // The cursor stays on its process while the new filter still shows it, else the first row.
                    running = Next(running);
                    (foreground, background) = Read();
                    if (foreground.Count + background.Count == 0)
                    {
                        return;
                    }

                    var next = Rows(foreground, background, running);
                    cursor = under is not null && next.Contains(under) ? CursorAfter(next, under, 0) : FirstSessionRow(next);
                    continue;
                }

                if (under is null)
                {
                    continue;   // the no-match row: nothing to open or stop
                }

                if (pick.Button < 0)
                {
                    _open(under, Sink);
                }
                else if (pick.Button == BackgroundIndex)
                {
                    await BackgroundAsync(under, cancellationToken).ConfigureAwait(false);
                }
                else if (pick.Button == KillIndex)
                {
                    await KillAsync(under, cancellationToken).ConfigureAwait(false);
                }

                // A process may have started meanwhile (the model's, under a reply), and the oldest finished ones gone from the front
                // (the registry's eviction): the list again, the cursor on the same process wherever it moved to (2026-10-05, the code
                // review: kept as a row number, it could land on another process, and the kill button then asked about that one).
                (foreground, background) = Read();
                if (foreground.Count + background.Count == 0)
                {
                    return;
                }

                cursor = CursorAfter(Rows(foreground, background, running), under, pick.Row);
            }
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>The foreground runs and the registry's sessions, read now.</summary>
    private (IReadOnlyList<ProcessSession> Foreground, IReadOnlyList<ProcessSession> Background) Read() => (_processes.Foreground(), _processes.List());

    /// <summary>The first row that is a process, 0 for none.</summary>
    private static int FirstSessionRow(IReadOnlyList<ProcessSession?> entries)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] is not null)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>
    /// The band's pid pin for <paramref name="session"/> (Item #18, Design 9): set at the first layout of a session the cursor arrived on (the
    /// pid the top row, the newest lines under it), kept across the live refreshes; another session pins afresh.
    /// </summary>
    private long PinFor(ProcessSession session, int rows)
    {
        if (!ReferenceEquals(_pinned, session))
        {
            _pinned = session;
            _pinAt = ProcessWindowText.PinPid(session.Output.TotalLines, session.Output.Unfinished().Count, rows);
        }

        return _pinAt;
    }

    /// <summary>
    /// One live pick: the page goes stale after <see cref="Tick"/>, or as the cursor's running process writes (throttled to
    /// <see cref="BandThrottle"/>); every subscription and the throttle's timer ended with the pick.
    /// </summary>
    private async Task<MenuPick?> PickLiveAsync(MenuPage page, int cursor, IReadOnlyList<ProcessSession?> entries, IReadOnlyList<ProcessSession> sessions, CancellationToken cancellationToken)
    {
        using var stale = new CancellationTokenSource(Tick, _time);
        var band = new BandWatch(stale, _time);
        var running = sessions.Where(s => !s.HasExited).ToList();
        var handlers = new List<(ProcessSession Session, Action Handler)>();
        foreach (var session in running)
        {
            void Handler()
            {
                if (ReferenceEquals(Volatile.Read(ref _under), session))
                {
                    band.Poke();
                }
            }

            session.Output.Appended += Handler;
            handlers.Add((session, Handler));
        }

        try
        {
            return await _pane.PickAsync(page, cursor, cancellationToken, row =>
            {
                var at = row >= 0 && row < entries.Count ? entries[row] : null;
                Volatile.Write(ref _under, at);
                if (!ReferenceEquals(at, _pinned))
                {
                    _pinned = null;   // a cursor that leaves pins afresh when it lands
                }
            }, stale.Token).ConfigureAwait(false);
        }
        finally
        {
            foreach (var (session, handler) in handlers)
            {
                session.Output.Appended -= handler;
            }

            band.Close();
        }
    }

    /// <summary>The kill button on <paramref name="session"/>: an ended one says so, a running one asks and is stopped on Yes.</summary>
    private async Task KillAsync(ProcessSession session, CancellationToken cancellationToken)
    {
        if (session.HasExited)
        {
            Sink.Notice(EndedNotice(session));
            return;
        }

        if (!await ConfirmAsync(KillPrompt(session), KillCaption(session), cancellationToken).ConfigureAwait(false))
        {
            Sink.Notice(KeptNotice);
            return;
        }

        Sink.Notice(_processes.Stop(session) ? StoppingNotice(session.Id) : EndedNotice(session));
    }

    /// <summary>
    /// The background button on <paramref name="session"/> (2026-12-05): a refusal (already in the background, a Ralph check, a script, ended) is
    /// said with no question, else it asks and moves it on Yes (<see cref="ProcessRegistry.Background"/>).
    /// </summary>
    private async Task BackgroundAsync(ProcessSession session, CancellationToken cancellationToken)
    {
        var refusal = session.HasExited ? BackgroundOutcome.Ended
            : session.Owner switch
            {
                ForegroundOwner.Verify => BackgroundOutcome.RalphCheck,
                ForegroundOwner.ExecuteCode => BackgroundOutcome.Script,
                ForegroundOwner.RunCommand or ForegroundOwner.Cmd when !session.Moved => (BackgroundOutcome?)null,
                _ => BackgroundOutcome.AlreadyBackground,
            };
        if (refusal is { } said)
        {
            Sink.Notice(BackgroundNotice(said, session));
            return;
        }

        if (!await ConfirmAsync(BackgroundPrompt(session), BackgroundCaption(session), cancellationToken).ConfigureAwait(false))
        {
            Sink.Notice(KeptForegroundNotice(session.Id));
            return;
        }

        var outcome = _processes.Background(session);
        if (outcome == BackgroundOutcome.AtCap)
        {
            Sink.Error(BackgroundNotice(outcome, session));
            return;
        }

        Sink.Notice(BackgroundNotice(outcome, session));
    }

    /// <summary>
    /// The yes/no page kept under the list (<see cref="SettingsMenu.ConfirmAsync"/>'s rows, keys and hotkeys, the cursor on No): true for Enter on
    /// Yes alone. <paramref name="caption"/> (2026-12-05) the question's second sentence, under its title.
    /// </summary>
    private async Task<bool> ConfirmAsync(string question, string? caption, CancellationToken cancellationToken)
    {
        var page = new MenuPage(question, SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys, Caption = caption };
        var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        return picked is { Row: 1 };
    }

    /// <summary>
    /// The band's throttle (Item #18, Design 4 and review #5, passes 3 and 34): a poke ends the pick at once when <see cref="BandThrottle"/> has
    /// passed since the page was built, else arms one timer for the rest of it. Its own timer from the pane's clock, never the pick's
    /// <c>stale</c> source's <c>CancelAfter</c> (which would reset the tick). A late poke after <see cref="Close"/> (the event's snapshot may
    /// still call it once) does nothing.
    /// </summary>
    private sealed class BandWatch(CancellationTokenSource stale, TimeProvider time)
    {
        private readonly Lock _lock = new();
        private readonly long _built = time.GetTimestamp();
        private ITimer? _timer;
        private bool _armed;
        private bool _closed;

        public void Poke()
        {
            bool now;
            lock (_lock)
            {
                if (_closed || _armed)
                {
                    return;
                }

                var waited = time.GetElapsedTime(_built);
                now = waited >= BandThrottle;
                if (!now)
                {
                    _armed = true;
                    _timer = time.CreateTimer(_ => Fire(), null, BandThrottle - waited, Timeout.InfiniteTimeSpan);
                    return;
                }
            }

            Fire();
        }

        private void Fire()
        {
            lock (_lock)
            {
                if (_closed)
                {
                    return;
                }
            }

            try
            {
                stale.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The pick ended and its source went.
            }
        }

        public void Close()
        {
            lock (_lock)
            {
                _closed = true;
                _timer?.Dispose();
                _timer = null;
            }
        }
    }
}

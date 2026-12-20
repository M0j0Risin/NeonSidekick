using NeonSidekick.Monitors;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The monitors pane (2026-10-23, the monitors plan): the 🖥️ chip's right-click, <c>/monitors</c> and <c>/monitors &lt;n&gt;</c>. A tabbed page over
/// the menu pane — a Layout tab (Extend all · Duplicate · Only <i>n</i> · Make <i>n</i> primary, a row that would change nothing left out,
/// the layout in force its caption) then a tab per monitor: its inputs (● current, ↩ the one the app switched it away from, given names
/// beside the standard ones, hidden ones left out unless current, the one picked as this PC's tagged), a rule, Only this monitor · Make primary ·
/// This PC's input… (later on 2026-10-23: the pick list, <c>Monitor PC inputs</c>) · Enter a code… · Input names….
/// A tab's note (off the desktop, duplicated, not reported, no DDC/CI) is its caption; each row's footer says what it does. With one monitor
/// there is no Layout tab; with one monitor and no DDC/CI nothing can be done (<see cref="MonitorText.NothingToDo"/>). It opens at once from
/// the board's snapshot and is built again at the same tab and row as each read lands (<see cref="MenuPane.PickAsync"/>'s <c>stale</c>, a
/// watcher on <see cref="MonitorBoard.Changed"/>), the topology clock leased for its life. A pick that changes something closes the pane, asks
/// first where <see cref="MonitorActions.WarningAsync"/> says to (the last screen showing this PC, a layout around a monitor on another
/// input), then runs on the board's worker in the background, its outcome flashed on the hint row; This PC's input…, Input names… and a
/// cancelled prompt come back to the tab. Since 2026-11-30 (saved setups) a Setups tab comes first whenever a setup could hold or apply something
/// (two or more monitors, an input read, or a setup saved): "+ Save the current setup…", the <c>back</c> row and a row a setup in the Setups table's
/// columns; Enter applies (the one question: a setup that leaves no screen showing this PC), <c>e</c> edits, <c>p</c> makes it this profile's (or
/// not), <c>r</c> renames, Del deletes after a yes, Shift+↑/↓ moves.
/// </summary>
internal sealed class MonitorsMenu
{
    private readonly MonitorBoard _board;
    private readonly MenuPane _pane;
    private readonly InputLine _line;
    private readonly AppSettings _settings;
    private readonly Func<AppSettingsData> _effective;
    private readonly Func<string, CancellationToken, Task<bool>> _confirm;
    private readonly Action<string> _flash;
    private readonly Func<int> _width;

    public MonitorsMenu(MonitorBoard board, MenuPane pane, InputLine line, AppSettings settings, Func<AppSettingsData> effective,
        Func<string, CancellationToken, Task<bool>> confirm, Action<string> flash, Func<int>? width = null)
    {
        _width = width ?? (() => 100);
        _board = board ?? throw new ArgumentNullException(nameof(board));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _line = line ?? throw new ArgumentNullException(nameof(line));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        _flash = flash ?? throw new ArgumentNullException(nameof(flash));
    }

    /// <summary>The change a pick started, when the caller wants to wait for it (the tests); null when nothing ran.</summary>
    public Task? Running { get; private set; }

    /// <summary>The input names and this PC's inputs in force (the settings in force, so a profile switch follows at once).</summary>
    public static MonitorWords WordsFor(AppSettingsData effective, MonitorSnapshot snapshot) => MonitorWords.For(effective, snapshot.Monitors);

    // One row as drawn and what Enter on it does; on the Setups tab (2026-11-30) a saved setup, the save row or the back row.
    private sealed record Row(string Markup, string? Footer, MonitorChange? Change = null, MonitorInfo? Code = null, MonitorInfo? Names = null, MonitorInfo? Pc = null,
        MonitorSetup? Setup = null, bool SaveSetup = false, bool Back = false)
    {
        public bool Acts => Change is not null || Code is not null || Names is not null || Pc is not null || Setup is not null || SaveSetup || Back;
    }

    // One tab: its strip title, rows, caption, whether it is dim (a monitor off the desktop), and whether its rows are an order (the Setups tab).
    private sealed record Tab(string Title, List<Row> Rows, string? Caption, bool Off, HashSet<int> Headings, bool Moves = false, HashSet<int>? Notes = null);

    /// <summary>
    /// Shows the pane until Esc or a pick that changes something, on monitor <paramref name="number"/>'s tab when given (the Layout tab
    /// otherwise, or the only monitor's). The caller closes the pane.
    /// </summary>
    public async Task ShowAsync(int? number, CancellationToken cancellationToken)
    {
        using var lease = _board.Watch();
        await _board.RefreshAsync(cancellationToken).ConfigureAwait(false);
        var reading = _board.ReadInputsAsync(cancellationToken);
        _ = reading.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        string? onTarget = number is { } n ? _board.State.Topology.ByNumber(n)?.Target : null;
        int tabIndex = -1;
        int cursor = 0;
        while (true)
        {
            var state = _board.State;
            var snapshot = state.Topology;
            var effective = _effective();
            var words = WordsFor(effective, snapshot);
            var tabs = Tabs(state, words, effective, _width());
            if (tabs.All(t => t.Rows.All(r => !r.Acts)))
            {
                if (snapshot.Monitors.Count > 0 && !reading.IsCompleted)
                {
                    // One monitor whose inputs are still being read: no tab is drawn with nothing on it, so the read is waited for.
                    try
                    {
                        await reading.ConfigureAwait(false);
                    }
                    catch (MonitorException)
                    {
                        // Its sentence is in the state.
                    }

                    continue;
                }

                string line = snapshot.Monitors.Count == 0 ? MonitorText.NoMonitors : MonitorText.NothingToDo;
                await _pane.ShowEmptyAsync(MonitorText.Title, line, cancellationToken).ConfigureAwait(false);
                return;
            }

            if (tabIndex < 0)
            {
                tabIndex = onTarget is null ? 0 : Math.Max(0, tabs.FindIndex(t => t.Title == snapshot.ByTarget(onTarget)?.Label));
            }

            tabIndex = Math.Clamp(tabIndex, 0, tabs.Count - 1);
            var menuTabs = tabs.Select(t => new MenuTab(t.Title, t.Rows.Select(r => r.Markup).ToList())
            {
                Caption = t.Caption,
                Off = t.Off,
                Headings = t.Headings.Count > 0 ? t.Headings : null,
                Notes = t.Notes,
                Moves = t.Moves,
                Hint = t.Moves ? MonitorText.SetupsKeys : null,
            }).ToList();
            int setupsTab = tabs.FindIndex(t => t.Moves);
            var page = MenuPage.Tabbed(MonitorText.Title, menuTabs, tabIndex, MonitorText.Keys) with
            {
                Footer = (tab, row) => tab >= 0 && tab < tabs.Count && row >= 0 && row < tabs[tab].Rows.Count && tabs[tab].Rows[row].Footer is { } f ? new MenuFooter(f) : null,
                Buttons = setupsTab < 0 ? null :
                [
                    new MenuButton(EditWord, 'e') { Hidden = true, Tab = setupsTab },
                    new MenuButton(ProfileWord, 'p') { Hidden = true, Tab = setupsTab },
                    new MenuButton(RenameWord, 'r') { Hidden = true, Tab = setupsTab },
                ],
            };

            MenuPick? picked;
            using (var stale = new CancellationTokenSource())
            {
                long drawn = state.Version;
                void OnChanged()
                {
                    if (_board.State.Version != drawn)
                    {
                        try
                        {
                            stale.Cancel();
                        }
                        catch (ObjectDisposedException)
                        {
                            // The pick already ended.
                        }
                    }
                }

                _board.Changed += OnChanged;
                try
                {
                    OnChanged();
                    picked = await _pane.PickAsync(page, cursor, cancellationToken, stale: stale.Token).ConfigureAwait(false);
                }
                finally
                {
                    _board.Changed -= OnChanged;
                }
            }

            if (picked is not { } pick)
            {
                return;
            }

            tabIndex = pick.Tab;
            cursor = pick.Row;
            if (pick.Refresh || pick.Tab < 0 || pick.Tab >= tabs.Count || pick.Row < 0 || pick.Row >= tabs[pick.Tab].Rows.Count)
            {
                continue;
            }

            var row = tabs[pick.Tab].Rows[pick.Row];
            if (tabs[pick.Tab].Moves)
            {
                switch (await SetupPickAsync(page, pick, row, tabs[pick.Tab], cancellationToken).ConfigureAwait(false))
                {
                    case SetupAct.Closed:
                        return;
                    case SetupAct.Moved:
                        cursor = Math.Clamp(cursor + Math.Sign(pick.Move), 0, tabs[pick.Tab].Rows.Count - 1);
                        continue;
                    default:
                        continue;
                }
            }

            if (row.Names is { } named)
            {
                await NamesAsync(named, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (row.Pc is { } forPc)
            {
                await PcInputAsync(forPc, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var change = row.Change;
            if (row.Code is { } coded)
            {
                change = await CodeAsync(page, pick.Row, coded, state, cancellationToken).ConfigureAwait(false);
                if (change is null)
                {
                    continue;
                }
            }

            if (change is not null)
            {
                _pane.Close();
                await RunAsync(change, words, cancellationToken).ConfigureAwait(false);
                return;
            }
        }
    }

    // Asks where the change says to, then runs it in the background, its outcome flashed.
    private async Task RunAsync(MonitorChange change, MonitorWords words, CancellationToken cancellationToken)
    {
        string? warning = await _board.Actions.WarningAsync(change, words, cancellationToken).ConfigureAwait(false);
        if (warning is not null && !await _confirm(warning, cancellationToken).ConfigureAwait(false))
        {
            _flash(MonitorText.Declined);
            return;
        }

        Running = Task.Run(async () =>
        {
            var outcome = await _board.Actions.ApplyAsync(change, words, CancellationToken.None).ConfigureAwait(false);
            _board.NoteAway();
            _flash(outcome.Text);
        }, CancellationToken.None);
    }

    private static List<Tab> Tabs(MonitorState state, MonitorWords words, AppSettingsData effective, int width)
    {
        var snapshot = state.Topology;
        var tabs = new List<Tab>();
        if (snapshot.Monitors.Count == 0)
        {
            return tabs;
        }

        // The Setups tab first (2026-11-30): whenever a setup could hold or apply something.
        if (snapshot.Monitors.Count > 1 || snapshot.Monitors.Any(m => MonitorShowing.Usable(state.InputsOf(m).Current) is not null) || effective.MonitorSetups is { Count: > 0 })
        {
            tabs.Add(SetupsTab(state, words, effective, width));
        }

        if (snapshot.Monitors.Count > 1)
        {
            tabs.Add(LayoutTab(state, words));
        }

        foreach (var m in snapshot.Monitors)
        {
            tabs.Add(MonitorTab(state, words, m));
        }

        return tabs;
    }

    private const string EditWord = "edit";
    private const string ProfileWord = "profile";
    private const string RenameWord = "rename";

    // What a pick on the Setups tab came to: the pane closed (a setup is applying), a setup moved, or back to the tab.
    private enum SetupAct
    {
        Stay,
        Moved,
        Closed,
    }

    // The Setups tab: the table's heading as the caption, its column row as a heading, the save row, back, then a row a setup.
    private static Tab SetupsTab(MonitorState state, MonitorWords words, AppSettingsData effective, int width)
    {
        var setups = effective.MonitorSetups ?? [];
        var lines = MonitorSetups.Table(setups, state, words, effective.MonitorProfileSetup, Math.Max(40, width));
        var rows = new List<Row> { new(Markup.Escape(MonitorText.SaveSetupRow), MonitorText.SaveSetupFooter, SaveSetup: true) };
        var headings = new HashSet<int> { rows.Count };
        // In the rows' column (2026-12-20): a heading row is drawn from the edge, a row behind the pointer's two cells.
        rows.Add(new Row(Theme.DimMarkup(MenuPane.NoPointer + lines[1].TrimStart()), null));
        rows.Add(new Row(Markup.Escape(lines[2].TrimStart()), MonitorText.BackFooter, Back: true));
        for (int i = 0; i < setups.Count; i++)
        {
            bool profile = string.Equals(setups[i].Name, effective.MonitorProfileSetup, StringComparison.OrdinalIgnoreCase);
            rows.Add(new Row(Markup.Escape(lines[3 + i].TrimStart()) + (profile ? Theme.DimMarkup("  " + MonitorText.ThisProfileTag) : ""),
                MonitorText.SetupFooter(setups[i].Name), Setup: setups[i]));
        }

        HashSet<int>? notes = null;
        if (setups.Count == 0)
        {
            // A line, never a stop; a heading until 2026-12-20, which drew a rule after it.
            notes = [rows.Count];
            rows.Add(new Row(Theme.DimMarkup(MonitorText.NoSetupsYet), null));
        }

        return new Tab(MonitorText.SetupsTab, rows, lines[0], Off: false, headings, Moves: true, notes);
    }

    // A pick on the Setups tab: save, apply (closes the pane), edit, profile's, rename, delete, move.
    private async Task<SetupAct> SetupPickAsync(MenuPage page, MenuPick pick, Row row, Tab tab, CancellationToken cancellationToken)
    {
        var effective = _effective();
        if (row.Setup is { } setup)
        {
            if (pick.Move != 0)
            {
                int by = pick.Move == int.MinValue ? -1000 : pick.Move == int.MaxValue ? 1000 : pick.Move;
                _settings.Update(d => d.MonitorSetups = MonitorSetups.Move(d.MonitorSetups, setup.Name, by));
                return SetupAct.Moved;
            }

            if (pick.Remove)
            {
                var delete = MonitorSetupRun.Delete(setup.Name, effective);
                if (delete.Question is { } question && !await _confirm(question, cancellationToken).ConfigureAwait(false))
                {
                    return SetupAct.Stay;
                }

                if (delete.Apply is { } apply)
                {
                    _settings.Update(apply);
                }

                _pane.Notice(delete.Line);
                return SetupAct.Stay;
            }

            switch (pick.Button)
            {
                case 0:
                    await EditSetupAsync(setup.Name, cancellationToken).ConfigureAwait(false);
                    return SetupAct.Stay;
                case 1:
                    bool already = string.Equals(effective.MonitorProfileSetup, setup.Name, StringComparison.OrdinalIgnoreCase);
                    var profile = MonitorSetupRun.Profile(already ? MonitorCommand.NoneWord : setup.Name, effective);
                    if (profile.Apply is { } set)
                    {
                        _settings.Update(set);
                    }

                    _pane.Notice(profile.Line);
                    return SetupAct.Stay;
                case 2:
                    string? typed = await ReadTextAsync(page with { Title = MonitorText.RenameSetupPrompt }, pick.Row, setup.Name, cancellationToken).ConfigureAwait(false);
                    if (typed is not null)
                    {
                        var rename = MonitorSetupRun.Rename(setup.Name, typed.Trim(), effective);
                        if (rename.Apply is { } renamed)
                        {
                            _settings.Update(renamed);
                        }

                        if (rename.Failed)
                        {
                            _pane.Error(rename.Line);
                        }
                        else
                        {
                            _pane.Notice(rename.Line);
                        }
                    }

                    return SetupAct.Stay;
            }
        }

        if (pick.Button >= 0 || pick.Move != 0 || pick.Remove)
        {
            return SetupAct.Stay;
        }

        var state = _board.State;
        var words = WordsFor(effective, state.Topology);
        if (row.SaveSetup)
        {
            string? name = await ReadTextAsync(page with { Title = MonitorText.SaveSetupPrompt }, pick.Row, "", cancellationToken).ConfigureAwait(false);
            if (name is not null)
            {
                var save = MonitorSetupRun.Save(name.Trim(), effective, state, words);
                if (save.Apply is { } apply)
                {
                    _settings.Update(apply);
                }

                if (save.Failed)
                {
                    _pane.Error(save.Line);
                }
                else
                {
                    _pane.Notice(save.Line);
                }
            }

            return SetupAct.Stay;
        }

        if (row.Setup is null && !row.Back)
        {
            return SetupAct.Stay;
        }

        var line = row.Back ? new MonitorArgs(MonitorVerb.Back) : new MonitorArgs(MonitorVerb.Use, Setup: row.Setup!.Name);
        var (setupName, plan, back, error, _) = MonitorSetupRun.PlanFor(line, effective, _board.Actions, state, words);
        if (plan is null)
        {
            _pane.Error(error!);
            return SetupAct.Stay;
        }

        _pane.Close();
        if (plan.Steps.Count > 0 && plan.LeavesNoScreen && !back && !await _confirm(MonitorText.SetupLeavesNoScreen(setupName), cancellationToken).ConfigureAwait(false))
        {
            _flash(MonitorText.SetupNotApplied(setupName));
            return SetupAct.Closed;
        }

        Running = Task.Run(async () =>
        {
            var (said, _, _) = await MonitorSetupRun.RunAsync(_board.Actions, setupName, plan, state, words, recordUndo: true, back, null, CancellationToken.None).ConfigureAwait(false);
            _board.NoteAway();
            _flash(said);
        }, CancellationToken.None);
        return SetupAct.Closed;
    }

    // A setup's edit page (2026-11-30): its Layout and a row a monitor (connected or held); every change saved at once.
    private async Task EditSetupAsync(string name, CancellationToken cancellationToken)
    {
        int cursor = 0;
        while (true)
        {
            var effective = _effective();
            if (MonitorSetups.Find(effective.MonitorSetups, name) is not { } setup)
            {
                return;
            }

            var state = _board.State;
            var topology = state.Topology;
            var words = WordsFor(effective, topology);
            var held = MonitorSetups.HeldKeys(setup);
            var now = MonitorSetups.Capture(state, words, setup.Name).Setup;

            // The monitors: each connected one with a key, then each held one that isn't connected.
            var parts = new List<(string Key, string Name, MonitorInfo? Monitor)>();
            foreach (var m in topology.Monitors)
            {
                if (words.SavedKey(m) is not { } key)
                {
                    continue;
                }

                string partKey = setup.Inputs.FirstOrDefault(i => MonitorSetups.Match(i.Key, held, topology)?.Target == m.Target)?.Key ?? key;
                parts.Add((partKey, m.Name, m));
            }

            foreach (var input in setup.Inputs.Where(i => MonitorSetups.Match(i.Key, held, topology) is null))
            {
                parts.Add((input.Key, MonitorText.NotConnectedHeader(input.Name), null));
            }

            string Cell(string key, MonitorInfo? m) =>
                setup.Inputs.FirstOrDefault(i => string.Equals(i.Key, key, StringComparison.Ordinal)) is { } input && Mccs.TryParseCode(input.Code, out byte code)
                    ? (m is not null ? words.Describe(m, code) : words.DescribeByKey(key, code)) : MonitorText.LeftOutPart;
            int labelWidth = Math.Max(TextCells.Width(MonitorText.LayoutPart), parts.Count == 0 ? 0 : parts.Max(p => TextCells.Width(p.Name))) + 2;
            var rows = new List<string> { Markup.Escape(TextCells.Cell(MonitorText.LayoutPart, labelWidth) + (setup.Layout is null ? MonitorText.LeftOutPart : MonitorSetups.LayoutCell(setup, topology))) };
            rows.AddRange(parts.Select(p => Markup.Escape(TextCells.Cell(p.Name, labelWidth) + Cell(p.Key, p.Monitor))));
            var page = new MenuPage(MonitorText.EditTitle(setup.Name), rows, MonitorText.SetupEditKeys)
            {
                SpaceToggles = true,
                Removes = true,
                Buttons = [new MenuButton(MonitorText.FromNowWord, 'f') { Hidden = true }],
            };
            if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return;
            }

            cursor = Math.Clamp(pick.Row, 0, rows.Count - 1);
            MonitorSetup? changed = null;
            if (cursor == 0)
            {
                if (pick.Toggle || pick.Remove)
                {
                    changed = setup with { Layout = setup.Layout is null && !pick.Remove ? now.Layout : null };
                }
                else if (pick.Button == 0)
                {
                    changed = setup with { Layout = now.Layout };
                }
                else
                {
                    changed = await PickLayoutAsync(setup, topology, words, cancellationToken).ConfigureAwait(false);
                }
            }
            else
            {
                var (key, partName, m) = parts[cursor - 1];
                bool holds = setup.Inputs.Any(i => string.Equals(i.Key, key, StringComparison.Ordinal));
                var current = m is null ? null : now.Inputs.FirstOrDefault(i => string.Equals(i.Key, words.SavedKey(m), StringComparison.Ordinal));
                if (pick.Remove || (pick.Toggle && holds))
                {
                    changed = holds ? WithInput(setup, key, null) : null;
                }
                else if (pick.Toggle || pick.Button == 0)
                {
                    if (current is null)
                    {
                        _pane.Error(MonitorText.NoInputRead(partName));
                    }
                    else
                    {
                        changed = WithInput(setup, key, current with { Key = key });
                    }
                }
                else if (m is not null)
                {
                    var inputs = state.InputsOf(m);
                    var choices = words.Rows(m, inputs.Offered, inputs.Current, state.AwayOf(m));
                    var pickPage = new MenuPage(MonitorText.PickInputTitle(m.Label), choices.Select(r => Markup.Escape((r.Current ? MonitorText.CurrentMark : " ") + " " + r.Words)).ToList(), MonitorText.PcKeys);
                    if (choices.Count > 0 && await _pane.PickAsync(pickPage, 0, cancellationToken).ConfigureAwait(false) is { } chosen && chosen.Row >= 0 && chosen.Row < choices.Count)
                    {
                        changed = WithInput(setup, key, new MonitorSetupInput(key, m.Name, MonitorSetups.Code(choices[chosen.Row].Code)));
                    }
                }
            }

            if (changed is not null)
            {
                var saved = changed;
                _settings.Update(d => d.MonitorSetups = MonitorSetups.Save(d.MonitorSetups, saved));
            }
        }
    }

    // The setup with the input under key replaced (or dropped for null), in the order it holds them.
    private static MonitorSetup WithInput(MonitorSetup setup, string key, MonitorSetupInput? input)
    {
        var inputs = setup.Inputs.ToList();
        int at = inputs.FindIndex(i => string.Equals(i.Key, key, StringComparison.Ordinal));
        if (input is null)
        {
            if (at >= 0)
            {
                inputs.RemoveAt(at);
            }
        }
        else if (at >= 0)
        {
            inputs[at] = input;
        }
        else
        {
            inputs.Add(input);
        }

        return setup with { Inputs = inputs };
    }

    // Enter on Layout: extended, duplicated or one monitor only; extended then asks the primary. Null for Esc.
    private async Task<MonitorSetup?> PickLayoutAsync(MonitorSetup setup, MonitorSnapshot topology, MonitorWords words, CancellationToken cancellationToken)
    {
        var keyed = topology.Monitors.Where(m => words.SavedKey(m) is not null).ToList();
        var choices = new List<(string Label, MonitorSetupLayout Layout)>
        {
            (MonitorText.ExtendedCell, new MonitorSetupLayout(MonitorSetups.ExtendKind)),
            (MonitorText.DuplicatedCell, new MonitorSetupLayout(MonitorSetups.DuplicateKind)),
        };
        choices.AddRange(keyed.Select(m => (MonitorText.OnlyCell(m.Name), new MonitorSetupLayout(MonitorSetups.OnlyKind, words.SavedKey(m)))));
        var page = new MenuPage(MonitorText.PickLayoutTitle, choices.Select(c => Markup.Escape(c.Label)).ToList(), MonitorText.PcKeys);
        if (await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) is not { } pick || pick.Row < 0 || pick.Row >= choices.Count)
        {
            return null;
        }

        var layout = choices[pick.Row].Layout;
        if (layout.Kind == MonitorSetups.ExtendKind && keyed.Count > 1)
        {
            var primaries = new List<string> { Markup.Escape(MonitorText.NoPrimary) };
            primaries.AddRange(keyed.Select(m => Markup.Escape(m.Name)));
            var primaryPage = new MenuPage(MonitorText.PickPrimaryTitle, primaries, MonitorText.PcKeys);
            if (await _pane.PickAsync(primaryPage, 0, cancellationToken).ConfigureAwait(false) is not { } primary || primary.Row < 0 || primary.Row >= primaries.Count)
            {
                return null;
            }

            layout = primary.Row == 0 ? layout : layout with { Primary = words.SavedKey(keyed[primary.Row - 1]) };
        }

        return setup with { Layout = layout };
    }

    private static Tab LayoutTab(MonitorState state, MonitorWords words)
    {
        var snapshot = state.Topology;
        var rows = new List<Row>();
        void Add(MonitorChange change, string label, string footer, bool current)
        {
            if (MonitorActions.WouldChange(change, snapshot))
            {
                rows.Add(new Row(Markup.Escape(label) + (current ? Theme.DimMarkup("  " + MonitorText.CurrentMark) : ""), footer, change));
            }
        }

        var elsewhere = state.Elsewhere(words);
        var away = elsewhere.FirstOrDefault(m => m.Active);
        Add(MonitorChange.Arrange(MonitorLayout.Extend), MonitorText.ExtendRow, MonitorText.ExtendFooter, snapshot.Layout == MonitorArrangement.Extended);
        Add(MonitorChange.Arrange(MonitorLayout.Duplicate), MonitorText.DuplicateRow, away is null ? MonitorText.DuplicateFooter : MonitorText.DuplicateAwayFooter, snapshot.Layout == MonitorArrangement.Duplicated);
        foreach (var m in snapshot.Monitors)
        {
            Add(MonitorChange.Arrange(MonitorLayout.Only, m), MonitorText.OnlyRow(m.Label), AwayFooter(state, words, m, MonitorText.OnlyFooter), snapshot.Layout == MonitorArrangement.Single && m.Active);
        }

        foreach (var m in snapshot.Monitors.Where(m => m.Active))
        {
            Add(MonitorChange.Arrange(MonitorLayout.Primary, m), MonitorText.PrimaryRow(m.Label), AwayFooter(state, words, m, MonitorText.PrimaryFooter), current: false);
        }

        return new Tab(MonitorText.LayoutTab, rows, MonitorText.LayoutNow(snapshot.Layout, elsewhere.Select(m => m.Label).ToList()), Off: false, []);
    }

    // A layout row's footer: a monitor on another input (any basis, later on 2026-10-23) asks first, and says why.
    private static string AwayFooter(MonitorState state, MonitorWords words, MonitorInfo m, string footer) =>
        state.ShowingOf(m, words) is { IsElsewhere: true } showing ? MonitorText.AwayRowFooter(footer, MonitorText.Why(showing, words, m)) : footer;

    private static Tab MonitorTab(MonitorState state, MonitorWords words, MonitorInfo m)
    {
        var snapshot = state.Topology;
        var inputs = state.InputsOf(m);
        var rows = new List<Row>();
        var headings = new HashSet<int>();
        string? caption = null;
        // Off the desktop and read through NVIDIA's driver (2026-10-27, the NVIDIA plan): its inputs as on the desktop. Its current input must be
        // known: caps kept from the desktop alone would show rows that can't switch. Unread, refused or failed, today's caption.
        bool reached = !m.Active && !m.Shared && inputs is { Problem: null, Reading: false, Current: not null };
        bool layoutOnly = (!m.Active && !reached) || m.Shared || inputs.Problem is not null || inputs.Reading;
        if (!m.Active && !reached)
        {
            caption = inputs.Reading && inputs.Problem is null ? MonitorText.Reading : MonitorText.OffDesktop;
        }
        else if (m.Shared)
        {
            caption = MonitorText.SharedSource;
        }
        else if (inputs.Problem is { } problem)
        {
            caption = problem;
        }
        else if (inputs.Reading || !inputs.CanSwitch)
        {
            caption = MonitorText.Reading;
            layoutOnly = true;
        }
        else
        {
            foreach (var input in words.Rows(m, inputs.Offered, inputs.Current, state.AwayOf(m)))
            {
                string mark = input.Current ? MonitorText.CurrentMark : input.Away ? MonitorText.AwayMark : " ";
                var change = input.Current ? null : state.SwitchTo(m, input.Code, words);
                rows.Add(new Row(Markup.Escape(mark + " " + input.Words) + (input.ThisPc ? Theme.DimMarkup("  " + MonitorText.ThisPcTag) : ""),
                    change is { Return: true } ? (change.ExtendsAll ? MonitorText.PcInputExtendAllFooter : MonitorText.PcInputOffDesktopFooter) : MonitorText.InputFooter(input.Code, input.Away, input.ThisPc, input.Current), change));
            }

            caption = reached ? MonitorText.OffDesktopReached + (inputs.Reported ? "" : " " + MonitorText.NotReported)
                : !inputs.Reported ? MonitorText.NotReported : inputs.Stale ? MonitorText.StaleWord : null;
            if (rows.Count > 0)
            {
                rows.Add(new Row("", null));   // a blank row over a heading that follows rows (2026-12-20)
            }

            headings.Add(rows.Count);
            rows.Add(new Row(SectionRule.Markup(MonitorText.ActionsHeading), null));
        }

        var only = MonitorChange.Arrange(MonitorLayout.Only, m);
        if (MonitorActions.WouldChange(only, snapshot))
        {
            rows.Add(new Row(Markup.Escape(MonitorText.OnlyThisRow), AwayFooter(state, words, m, MonitorText.OnlyFooter), only));
        }

        var primary = MonitorChange.Arrange(MonitorLayout.Primary, m);
        if (MonitorActions.WouldChange(primary, snapshot))
        {
            rows.Add(new Row(Markup.Escape(MonitorText.PrimaryThisRow), AwayFooter(state, words, m, MonitorText.PrimaryFooter), primary));
        }

        var extend = MonitorChange.Arrange(MonitorLayout.Extend);
        if ((!m.Active || m.Shared) && MonitorActions.WouldChange(extend, snapshot))
        {
            rows.Add(new Row(Markup.Escape(MonitorText.ExtendRow), MonitorText.ExtendFooter, extend));
        }

        if (!layoutOnly)
        {
            if (words.SavedKey(m) is not null)
            {
                // This PC's input (later on 2026-10-23, the user's ask: a choice, not "This PC" typed as a name).
                string? picked = words.PcInput(m) is { } pc ? words.Describe(m, pc) : null;
                string? guessed = MonitorShowing.CableGuess(m, inputs.Current, inputs.Offered) is { } guess ? words.Describe(m, guess) : null;
                rows.Add(new Row(Markup.Escape(MonitorText.PcRow(picked, guessed)), MonitorText.PcRowFooter, Pc: m));
            }

            rows.Add(new Row(Markup.Escape(MonitorText.EnterCodeRow), MonitorText.EnterCodeFooter, Code: m));
            rows.Add(new Row(Markup.Escape(MonitorText.InputNamesRow), MonitorText.InputNamesFooter, Names: m));
        }

        // A rule with nothing under it goes.
        if (headings.Count > 0 && headings.Max() == rows.Count - 1)
        {
            rows.RemoveAt(rows.Count - 1);
            headings.Clear();
        }

        return new Tab(m.Label, rows, caption, Off: !m.Active, headings);
    }

    // Enter a code…: typed on the input row under the page; the change, or null for Esc or a code refused (said on the status line).
    private async Task<MonitorChange?> CodeAsync(MenuPage page, int row, MonitorInfo m, MonitorState state, CancellationToken cancellationToken)
    {
        string? typed = await ReadTextAsync(page with { Title = MonitorText.EnterCodePrompt(m.Label) }, row, "", cancellationToken).ConfigureAwait(false);
        if (typed is null)
        {
            return null;
        }

        if (!Mccs.TryParseCode(typed, out byte code))
        {
            _pane.Error(MonitorText.NotACode(typed.Trim()));
            return null;
        }

        return state.SwitchTo(m, code, WordsFor(_effective(), state.Topology));
    }

    // Input names…: every input the monitor reports (or the common four), any code named, the current one; Enter renames, h hides, Del clears.
    private async Task NamesAsync(MonitorInfo m, CancellationToken cancellationToken)
    {
        int cursor = 0;
        while (true)
        {
            var state = _board.State;
            var monitor = state.Topology.ByTarget(m.Target) ?? m;
            var effective = _effective();
            var words = WordsFor(effective, state.Topology);
            var inputs = state.InputsOf(monitor);
            var rows = words.Rows(monitor, inputs.Offered, inputs.Current, null, all: true);
            if (rows.Count == 0 || words.SavedKey(monitor) is not { } key)
            {
                return;
            }

            var page = new MenuPage(MonitorText.NamesTitle(monitor.Label), rows.Select(NameRow).ToList(), MonitorText.NamesKeys)
            {
                Buttons = [new MenuButton(MonitorText.HiddenWord, 'h') { Hidden = true }],
                Removes = true,
                Footer = (_, r) => r >= 0 && r < rows.Count ? new MenuFooter(Mccs.Hex(rows[r].Code)) : null,
            };
            if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return;
            }

            cursor = Math.Clamp(pick.Row, 0, rows.Count - 1);
            var input = rows[cursor];
            string standard = input.Standard ?? Mccs.Hex(input.Code);
            if (pick.Button >= 0)
            {
                bool hide = !input.Hidden;
                _settings.Update(d => d.MonitorInputsHidden = MonitorWords.Hide(d.MonitorInputsHidden, key, input.Code, hide));
                _pane.Notice(hide ? MonitorText.HiddenNow(standard) : MonitorText.ShownNow(standard));
                continue;
            }

            if (pick.Remove)
            {
                ClearName(quietWithoutOne: false);
                continue;
            }

            // An empty line clears the name (2026-12-11, the user's report: it was read as Esc, so only Del cleared), as Del does; Esc changes nothing.
            string? typed = await ReadNameAsync(page, cursor, input.Given ?? "", cancellationToken).ConfigureAwait(false);
            if (typed is null)
            {
                continue;
            }

            if (typed.Trim().Length == 0)
            {
                ClearName(quietWithoutOne: true);
                continue;
            }

            if (MonitorWords.CleanName(typed, input.Code, rows) is not { } clean)
            {
                _pane.Error(MonitorText.NameTaken(typed.Trim()));
                continue;
            }

            if (clean.Length == 0)
            {
                ClearName(quietWithoutOne: true);   // only invisible characters: a clear, never a blank name
                continue;
            }

            _settings.Update(d => d.MonitorInputNames = MonitorWords.Rename(d.MonitorInputNames, key, input.Code, clean));
            _pane.Notice(MonitorText.Renamed(standard, clean));

            // The name dropped (Del, or an empty line); an empty line on an input that had none says nothing.
            void ClearName(bool quietWithoutOne)
            {
                if (quietWithoutOne && input.Given is null)
                {
                    return;
                }

                _settings.Update(d => d.MonitorInputNames = MonitorWords.Rename(d.MonitorInputNames, key, input.Code, null));
                _pane.Notice(MonitorText.NameCleared(standard));
            }
        }

        static string NameRow(MonitorInputRow r) =>
            Markup.Escape((r.Standard ?? Mccs.Hex(r.Code)).PadRight(14)) + (r.Given is { } g ? "  " + Markup.Escape(g) : "")
            + (r.Hidden ? Theme.DimMarkup("  " + MonitorText.HiddenWord) : "");
    }

    // This PC's input… (later on 2026-10-23): the input it shows now (read afresh on Enter, a failed read or 0x00 saving nothing), every
    // input the names page lists, then no pick; ● on the choice in force, the current input and the cable's guess tagged. Enter saves and
    // comes back to the tab, Esc comes back; nothing switches.
    private async Task PcInputAsync(MonitorInfo m, CancellationToken cancellationToken)
    {
        var state = _board.State;
        var monitor = state.Topology.ByTarget(m.Target) ?? m;
        var words = WordsFor(_effective(), state.Topology);
        if (words.SavedKey(monitor) is not { } key)
        {
            return;
        }

        var inputs = state.InputsOf(monitor);
        byte? current = MonitorShowing.Usable(inputs.Current);
        byte? picked = words.PcInput(monitor);
        byte? guess = MonitorShowing.CableGuess(monitor, inputs.Current, inputs.Offered);
        var inputRows = words.Rows(monitor, inputs.Offered, inputs.Current, null, all: true);
        if (inputRows.Count == 0)
        {
            return;
        }

        // Each row: its markup, its footer, and the code it saves (null: no pick); the "now" row reads afresh.
        var rows = new List<(string Markup, string Footer, byte? Code, bool Now)>();
        // Off the desktop it shows nothing of this PC whatever its input (2026-10-27): no "now" row.
        if (current is { } now && monitor.Active)
        {
            rows.Add((Markup.Escape("  " + MonitorText.PcNowRow(words.Describe(monitor, now))), MonitorText.PcNowFooter(Mccs.Hex(now)), now, true));
        }

        foreach (var r in inputRows)
        {
            var tags = new List<string>();
            if (r.Current)
            {
                tags.Add(MonitorText.CurrentTag);
            }

            if (picked is null && r.Code == guess)
            {
                tags.Add(MonitorText.GuessedTag);
            }

            rows.Add((Markup.Escape((r.Code == picked ? MonitorText.CurrentMark : " ") + " " + r.Words) + (tags.Count > 0 ? Theme.DimMarkup("  " + string.Join(" · ", tags)) : ""),
                Mccs.Hex(r.Code), r.Code, false));
        }

        bool cable = MonitorShowing.CableKnown(monitor.Connector);
        rows.Add((Markup.Escape((picked is null ? MonitorText.CurrentMark : " ") + " " + (cable ? MonitorText.PcGuessRow : MonitorText.PcNotSetRow)),
            cable ? MonitorText.PcGuessFooter(monitor.Connector) : MonitorText.PcNotSetFooter(monitor.Connector), null, false));

        int cursor = Math.Max(0, rows.FindIndex(r => !r.Now && r.Code == picked));
        var page = new MenuPage(MonitorText.PcTitle(monitor.Label), rows.Select(r => r.Markup).ToList(), MonitorText.PcKeys)
        {
            Footer = (_, r) => r >= 0 && r < rows.Count ? new MenuFooter(rows[r].Footer) : null,
        };
        if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { } pick || pick.Row < 0 || pick.Row >= rows.Count)
        {
            return;
        }

        var chosen = rows[pick.Row];
        MonitorPcResult result;
        if (chosen.Now)
        {
            byte read;
            try
            {
                read = await _board.Actions.ReadInputAsync(monitor, cancellationToken).ConfigureAwait(false);
            }
            catch (MonitorException)
            {
                _pane.Error(MonitorText.PcNoRead(monitor.Label));
                return;
            }

            result = MonitorPc.Saved(monitor, words, key, read);
        }
        else if (chosen.Code is { } code)
        {
            result = MonitorPc.Saved(monitor, words, key, code, withCode: false);
        }
        else
        {
            string? guessed = guess is { } g ? words.Describe(monitor, g) : null;
            result = new MonitorPcResult([MonitorText.PcCleared(monitor.Label, guessed, monitor.Connector)], false, list => MonitorWords.SetPc(list, key, null));
        }

        if (result.Save is { } save)
        {
            _settings.Update(d => d.MonitorPcInputs = save(d.MonitorPcInputs));
        }

        foreach (string said in result.Lines)
        {
            if (result.Failed)
            {
                _pane.Error(said);
            }
            else
            {
                _pane.Notice(said);
            }
        }
    }

    // An input's name typed on the input row under the page (2026-12-11): null for Esc, "" (or blanks) for an empty line, which clears the name.
    private async Task<string?> ReadNameAsync(MenuPage page, int row, string initial, CancellationToken cancellationToken)
    {
        var result = await _pane.EditAsync(page with { Hint = MonitorText.EditKeys, Buttons = null }, row, _line, initial, allowEmpty: true, cancellationToken).ConfigureAwait(false);
        return result is InputResult.Submitted { Text: var text } ? text : null;
    }

    // A line typed on the input row under the page, the row marked; null for Esc or nothing typed.
    private async Task<string?> ReadTextAsync(MenuPage page, int row, string initial, CancellationToken cancellationToken)
    {
        var result = await _pane.EditAsync(page with { Hint = MonitorText.EditKeys, Buttons = null }, row, _line, initial, allowEmpty: false, cancellationToken).ConfigureAwait(false);
        return result is InputResult.Submitted { Text: var text } && !string.IsNullOrWhiteSpace(text) ? text : null;
    }
}

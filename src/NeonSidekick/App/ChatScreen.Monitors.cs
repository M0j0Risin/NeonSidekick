using System.Collections.Concurrent;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Monitors;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── The monitors (2026-10-23, the monitors plan) ──────────────────────────

internal sealed partial class ChatScreen
{
    /// <summary>This PC's monitors (the CCD API and dxva2 in the app on Windows, a fake in tests); null elsewhere: no 🖥️, no <c>/monitors</c>, no tools.</summary>
    private readonly MonitorBoard? _monitors;

    /// <summary><c>monitor_list</c>, <c>monitor_input</c> and <c>monitor_layout</c>, built once; empty without a monitor system.</summary>
    private readonly IReadOnlyList<AIFunction> _monitorTools;

    /// <summary>The last pane opened (the tests wait on its change through <see cref="MonitorsMenu.Running"/>).</summary>
    internal MonitorsMenu? LastMonitorsMenu { get; private set; }

    /// <summary>Set at start and on a profile switch when the profile names a monitor setup (2026-11-30): the idle loop's top applies it once.</summary>
    private bool _monitorProfileSetupDue;

    /// <summary>The profile setup's lines from its run behind the line, printed at the idle loop's top (<see cref="PrintMonitorNotices"/>).</summary>
    private readonly ConcurrentQueue<(string Text, bool Error)> _monitorNotices = new();

    /// <summary>The profile setup's run behind the line, when the tests want to wait for it; null when none ran.</summary>
    internal Task? ProfileSetupRun { get; private set; }

    /// <summary>The profile setup's reads and plan behind the line (2026-12-02), when the tests want to wait for them; null when none ran.</summary>
    internal Task? ProfileSetupRead { get; private set; }

    /// <summary>The reads' result, set on the pool and taken at the loop's top (<see cref="ApplyProfileSetupAsync"/>); null when none waits.</summary>
    private ProfileSetupReading? _profileSetupReading;

    /// <summary>Cancels the reads in flight: a profile switch (it notes its own setup) and the exit (the app's token is linked).</summary>
    private CancellationTokenSource? _profileSetupCts;

    /// <summary>What the reads found: the plan over the state they read, or the read's error, and the setups' generation they started under.</summary>
    private sealed record ProfileSetupReading(MonitorSetup Setup, MonitorState State, MonitorWords Words, MonitorSetupPlan? Plan, string? Error, int Generation);

    /// <summary>
    /// Bumped by a profile load's note and every <c>/monitors</c> edit (2026-12-03, the review's #18/#60): a reading begun before it is dropped,
    /// as its setup may have been renamed, deleted or changed meanwhile.
    /// </summary>
    private int _profileSetupGeneration;

    /// <summary>The monitor tools over <paramref name="board"/> (2026-10-23): empty without one.</summary>
    public static IReadOnlyList<AIFunction> MonitorTools(MonitorBoard? board, Func<AppSettingsData> effective, Func<string, CancellationToken, Task<bool?>>? confirm)
    {
        if (board is null)
        {
            return [];
        }

        var hooks = new MonitorToolHooks(board, effective, confirm);
        return [new MonitorListTool(hooks), new MonitorInputTool(hooks), new MonitorLayoutTool(hooks), new MonitorSetupTool(hooks)];
    }

    /// <summary>
    /// Whether the monitor tools are offered (2026-10-23, <see cref="ScreenOffered(AppSettingsData, bool, bool, bool)"/>'s shape): the setting
    /// <c>Monitor tools</c> on, a monitor system here, and the pane to ask on (never headless). Pure.
    /// </summary>
    public static bool MonitorOffered(AppSettingsData effective, bool available, bool pane) => effective.MonitorTools && available && pane;

    private bool MonitorOffered(AppSettingsData effective) => MonitorOffered(effective, _monitors is not null, _pane.Enabled);

    /// <summary>The Monitors group of <c>/tools</c>' Offered tab, <c>/usage</c> and the botchat checklist; null off Windows (the menu is left out there).</summary>
    private AdminGroupSpec? MonitorGroup(AppSettingsData effective)
    {
        if (!ToolsText.MenuHere(ToolsText.MonitorsMenuTitle))
        {
            return null;
        }

        string reason = !effective.MonitorTools ? ToolsText.SwitchOffReason(SettingsField.MonitorTools) : _monitors is null ? ToolsText.NoMonitorReason : ToolsText.NoPaneReason;
        return new AdminGroupSpec(ToolsText.MonitorsMenuTitle, _monitorTools, MonitorOffered(effective), reason, SettingsField.MonitorTools);
    }

    /// <summary>A model's monitor change's question, on the turn task: the pane and the page at once; null (never asked) with nobody to ask.</summary>
    private Task<bool?> ConfirmMonitorAsync(string question, CancellationToken turnToken) =>
        ConfirmBothAsync(question, "The monitor confirm pane failed: ", turnToken);

    /// <summary>The input names in force for <paramref name="snapshot"/>.</summary>
    private MonitorWords MonitorWordsFor(MonitorSnapshot snapshot) => MonitorsMenu.WordsFor(_effective(), snapshot);

    /// <summary>The monitors pane on monitor <paramref name="number"/>'s tab (the Layout tab for null); the list's lines without the pane.</summary>
    private async Task ShowMonitorsAsync(int? number, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (_monitors is not { } board)
        {
            sink.Error(MonitorText.NoneHere);
            return;
        }

        if (!_pane.Enabled)
        {
            await PrintMonitorListAsync(sink, cancellationToken).ConfigureAwait(false);
            return;
        }

        var menu = new MonitorsMenu(board, _menuPane, _input, _settings, _effective, ConfirmAsync, _pane.Flash, () => _pane.Profile.Width - 4);
        LastMonitorsMenu = menu;
        try
        {
            await menu.ShowAsync(number, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _menuPane.Close();
        }
    }

    /// <summary><c>/monitors list</c>: the topology and every input read, then the lines.</summary>
    private async Task PrintMonitorListAsync(INoticeSink sink, CancellationToken cancellationToken)
    {
        if (_monitors is not { } board)
        {
            sink.Error(MonitorText.NoneHere);
            return;
        }

        await board.RefreshAsync(cancellationToken).ConfigureAwait(false);
        await board.ReadInputsAsync(cancellationToken).ConfigureAwait(false);
        foreach (string line in MonitorText.ListLines(board.State, MonitorWordsFor(board.State.Topology)))
        {
            sink.Notice(line);
        }

        // The saved setups after the monitors (2026-11-30).
        foreach (string line in SetupLines(board))
        {
            sink.Notice(line);
        }
    }

    /// <summary>The Setups block over the board's state as it stands, at the screen's width.</summary>
    private IReadOnlyList<string> SetupLines(MonitorBoard board)
    {
        var effective = _effective();
        return MonitorSetups.Table(effective.MonitorSetups, board.State, MonitorWordsFor(board.State.Topology), effective.MonitorProfileSetup, Math.Max(40, _pane.Profile.Width - 1));
    }

    /// <summary>
    /// The setup verbs (2026-11-30, saved setups): <c>use [&lt;setup&gt;]</c>, <c>back</c>, <c>undo</c> (read, plan, the question when the plan leaves no
    /// screen showing this PC, then the run), <c>save</c>, <c>rename</c>, <c>delete</c> (asks first) and <c>profile</c>, the settings saved as each says.
    /// </summary>
    private async Task HandleMonitorSetupAsync(MonitorArgs line, MonitorBoard board, INoticeSink sink, CancellationToken cancellationToken)
    {
        var effective = _effective();
        if (line.Verb == MonitorVerb.Use && line.Setup is null)
        {
            await board.RefreshAsync(cancellationToken).ConfigureAwait(false);
            await board.ReadInputsAsync(cancellationToken).ConfigureAwait(false);
            foreach (string setupLine in SetupLines(board))
            {
                sink.Notice(setupLine);
            }

            return;
        }

        MonitorSetupEdit? edit = line.Verb switch
        {
            MonitorVerb.Rename => MonitorSetupRun.Rename(line.Setup!, line.NewName!, effective),
            MonitorVerb.Delete => MonitorSetupRun.Delete(line.Setup!, effective),
            MonitorVerb.Profile => MonitorSetupRun.Profile(line.Setup, effective),
            _ => null,
        };
        if (line.Verb == MonitorVerb.Save)
        {
            await board.RefreshAsync(cancellationToken).ConfigureAwait(false);
            await board.ReadInputsAsync(cancellationToken).ConfigureAwait(false);
            edit = MonitorSetupRun.Save(line.Setup!, effective, board.State, MonitorWordsFor(board.State.Topology));
        }

        if (edit is not null)
        {
            if (edit.Question is { } question && !edit.Failed && !await ConfirmAsync(question, cancellationToken).ConfigureAwait(false))
            {
                sink.Notice(MonitorText.Declined);
                return;
            }

            if (edit.Apply is { } apply)
            {
                _settings.Update(apply);
                Interlocked.Increment(ref _profileSetupGeneration);   // a reading in flight read the setups before this edit (2026-12-03)
            }

            Say(sink, edit.Line, edit.Failed);
            return;
        }

        await board.RefreshAsync(cancellationToken).ConfigureAwait(false);
        await board.ReadInputsAsync(cancellationToken).ConfigureAwait(false);
        var state = board.State;
        var words = MonitorWordsFor(state.Topology);
        var (name, plan, back, error, undo) = MonitorSetupRun.PlanFor(line, effective, board.Actions, state, words);
        if (plan is null)
        {
            sink.Error(error!);
            return;
        }

        var (said, failed, _) = await MonitorSetupRun.RunAsync(board.Actions, name, plan, state, words, recordUndo: line.Verb != MonitorVerb.Undo, back,
            back ? null : ConfirmAsync, cancellationToken, undo).ConfigureAwait(false);
        board.NoteAway();
        Say(sink, said, failed);
    }

    private static void Say(INoticeSink sink, string text, bool error)
    {
        if (error)
        {
            sink.Error(text);
        }
        else
        {
            sink.Notice(text);
        }
    }

    /// <summary>
    /// Marks the profile's monitor setup due (2026-11-30): at start and on a switch to a profile, when it names one and this PC has monitors (null off
    /// Windows, so a profile carried to a Mac never tries). A reset or a pull of the loaded profile loads none, so neither marks it.
    /// </summary>
    private void NoteMonitorProfileSetup()
    {
        // A switch while the last profile's reads run (2026-12-02): they stop, and a result they left is dropped; this profile's own comes next.
        _profileSetupCts?.Cancel();
        Interlocked.Increment(ref _profileSetupGeneration);
        Interlocked.Exchange(ref _profileSetupReading, null);
        _monitorProfileSetupDue = _monitors is not null && !string.IsNullOrWhiteSpace(_effective().MonitorProfileSetup);
    }

    /// <summary>
    /// The profile's monitor setup, once, at the idle loop's top (2026-11-30): the monitors read, the plan made, the question asked only when it would
    /// leave no screen showing this PC (a no is <see cref="MonitorText.SetupNotApplied"/>), then the switches run behind the line, their line queued
    /// for <see cref="PrintMonitorNotices"/> and flashed. A setup no longer saved says so; one already showing says nothing.
    /// <para>The reads and the plan run behind the line too since 2026-12-02 (the startup-hangs plan: the capabilities round held the loop ~5 s at
    /// the start, the XG27's list): this pass starts them on the pool with the current inputs alone (<see cref="MonitorBoard.ReadInputsAsync"/>
    /// without the capabilities, which the plan never reads), and their result is stored and the idle read woken (<see cref="WebNudge"/>); a later
    /// pass takes it here, asks when it would leave no screen, and starts the switches as before. DDC calls are one at a time
    /// (<see cref="MonitorCalls"/>), so the reads can't collide with an open <c>/monitors</c> or a tool call.</para>
    /// </summary>
    private async Task ApplyProfileSetupAsync(CancellationToken cancellationToken)
    {
        if (_monitors is not { } board)
        {
            return;
        }

        if (Interlocked.Exchange(ref _profileSetupReading, null) is { } reading)
        {
            await FinishProfileSetupAsync(board, reading, cancellationToken).ConfigureAwait(false);
        }

        if (!_monitorProfileSetupDue)
        {
            return;
        }

        _monitorProfileSetupDue = false;
        var effective = _effective();
        if (effective.MonitorProfileSetup is not { } named || named.Trim().Length == 0)
        {
            return;
        }

        if (MonitorSetups.Find(effective.MonitorSetups, named) is not { } setup)
        {
            _transcript.Notice(MonitorText.ProfileSetupMissing(named));
            return;
        }

        _profileSetupCts?.Dispose();
        int generation = Volatile.Read(ref _profileSetupGeneration);
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _profileSetupCts = cts;
        ProfileSetupRead = Task.Run(async () =>
        {
            ProfileSetupReading result;
            try
            {
                await board.RefreshAsync(cts.Token).ConfigureAwait(false);
                await board.ReadInputsAsync(cts.Token, capabilities: false).ConfigureAwait(false);
                var state = board.State;
                var words = MonitorWordsFor(state.Topology);
                result = new ProfileSetupReading(setup, state, words, MonitorSetups.Steps(setup, state, words), null, generation);
            }
            catch (MonitorException e)
            {
                result = new ProfileSetupReading(setup, board.State, MonitorWordsFor(board.State.Topology), null, e.Message, generation);
            }
            catch (OperationCanceledException)
            {
                return;   // a switch or the exit: nothing to say
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Diagnostics.DiagnosticLog.Debug("Monitors", "profile setup's reads failed: " + e.Message);
                return;
            }

            if (!cts.IsCancellationRequested)
            {
                Volatile.Write(ref _profileSetupReading, result);
                WebNudge();   // the idle read ends and the loop's top takes it
            }
        }, CancellationToken.None);
    }

    /// <summary>
    /// The reads' result at the loop's top (2026-12-02): their error, nothing to do, the question when it would leave no screen, then the switches
    /// behind the line. A reading from before a profile load or a <c>/monitors</c> edit is dropped, and so is one whose setup the profile no longer
    /// names (2026-12-03, the review's #18/#60: the settings pane, the monitors pane and a profile copy change it too); the setup is found again by
    /// name (a save rebuilds the records) and planned over the board's state now.
    /// </summary>
    private async Task FinishProfileSetupAsync(MonitorBoard board, ProfileSetupReading reading, CancellationToken cancellationToken)
    {
        if (reading.Generation != Volatile.Read(ref _profileSetupGeneration))
        {
            return;
        }

        if (reading.Error is { } error || reading.Plan is null)
        {
            _transcript.Error(reading.Error ?? "");
            return;
        }

        var effective = _effective();
        if (MonitorSetups.Find(effective.MonitorSetups, effective.MonitorProfileSetup ?? "") is not { } setup
            || !string.Equals(setup.Name, reading.Setup.Name, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var state = board.State;
        var words = MonitorWordsFor(state.Topology);
        var plan = MonitorSetups.Steps(setup, state, words);
        if (plan.Steps.Count == 0)
        {
            if (plan.Missing.Count > 0)
            {
                _transcript.Notice(MonitorText.SetupApplied(setup.Name, [], plan.Missing));
            }

            return;
        }

        if (plan.LeavesNoScreen && !await ConfirmAsync(MonitorText.SetupLeavesNoScreen(setup.Name), cancellationToken).ConfigureAwait(false))
        {
            _transcript.Notice(MonitorText.SetupNotApplied(setup.Name));
            return;
        }

        ProfileSetupRun = Task.Run(async () =>
        {
            try
            {
                var (said, failed, _) = await MonitorSetupRun.RunAsync(board.Actions, setup.Name, plan, state, words, recordUndo: true, back: false, confirm: null,
                    CancellationToken.None).ConfigureAwait(false);
                board.NoteAway();
                _monitorNotices.Enqueue((said, failed));
                _pane.Flash(said);
                WebNudge();   // the idle read ends and prints it, or a reply's wait drains it, as the MCP notices are
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Diagnostics.DiagnosticLog.Debug("Monitors", "profile setup failed: " + e.Message);
            }
        }, CancellationToken.None);
    }

    /// <summary>The profile setup's queued lines, at the idle loop's top and a reply's act drain (woken by <see cref="WebNudge"/>).</summary>
    private void PrintMonitorNotices()
    {
        while (_monitorNotices.TryDequeue(out var notice))
        {
            if (notice.Error)
            {
                _transcript.Error(notice.Text);
            }
            else
            {
                _transcript.Notice(notice.Text);
            }
        }
    }

    /// <summary>
    /// <c>/monitors …</c> (2026-10-23): bare the pane, <c>&lt;n&gt;</c> on that monitor's tab, <c>list</c> the lines, the changes with their outcome
    /// as a notice line (an error line when refused); the last screen's question and the away rows' asked first (the pane, else a typed
    /// <c>y</c>). <c>&lt;n&gt; pc …</c> (later that day) sets this PC's input, asking nothing (<see cref="MonitorPc"/>). The user's own hand: the
    /// tools' switch is not asked.
    /// </summary>
    private async Task HandleMonitorAsync(string args, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (_monitors is not { } board)
        {
            sink.Error(MonitorText.NoneHere);
            return;
        }

        if (MonitorCommand.Parse(args) is not { } line)
        {
            sink.Error(MonitorText.Usage);
            return;
        }

        switch (line.Verb)
        {
            case MonitorVerb.Pane:
                await ShowMonitorsAsync(null, sink, cancellationToken).ConfigureAwait(false);
                return;
            case MonitorVerb.List:
                await PrintMonitorListAsync(sink, cancellationToken).ConfigureAwait(false);
                return;
            case MonitorVerb.Use or MonitorVerb.Back or MonitorVerb.Save or MonitorVerb.Rename or MonitorVerb.Delete or MonitorVerb.Undo or MonitorVerb.Profile:
                await HandleMonitorSetupAsync(line, board, sink, cancellationToken).ConfigureAwait(false);
                return;
        }

        var snapshot = await board.RefreshAsync(cancellationToken).ConfigureAwait(false);
        MonitorInfo? monitor = null;
        if (line.Monitor is { } typed)
        {
            monitor = MonitorCommand.Find(snapshot, typed, out string? error);
            if (monitor is null)
            {
                sink.Error(error!);
                return;
            }
        }

        if (line.Verb == MonitorVerb.Show)
        {
            await ShowMonitorsAsync(monitor!.Number, sink, cancellationToken).ConfigureAwait(false);
            return;
        }

        var words = MonitorWordsFor(snapshot);
        if (line.Verb == MonitorVerb.Pc)
        {
            // This PC's input (later on 2026-10-23): a setting, nothing on the monitor changes, so nothing is asked.
            var pc = await MonitorPc.RunAsync(board.Actions, board.State, monitor!, words, line.Input, cancellationToken).ConfigureAwait(false);
            if (pc.Save is { } save)
            {
                _settings.Update(d => d.MonitorPcInputs = save(d.MonitorPcInputs));
            }

            foreach (string said in pc.Lines)
            {
                if (pc.Failed)
                {
                    sink.Error(said);
                }
                else
                {
                    sink.Notice(said);
                }
            }

            return;
        }

        MonitorChange change;
        if (line.Verb == MonitorVerb.Input)
        {
            var state = board.State;
            var inputs = state.InputsOf(monitor!);
            var rows = words.Rows(monitor!, inputs.Offered, inputs.Current, state.AwayOf(monitor!), all: true);
            var shown = rows.Where(r => !r.Hidden).Select(r => r.Words).ToList();
            if (line.Input is not { } input)
            {
                sink.Error(MonitorText.InputUsage(MonitorCommand.Spelled(monitor!), shown));
                return;
            }

            if (MonitorWords.Resolve(rows, input) is not { } code)
            {
                sink.Error(MonitorText.UnknownInput(monitor!.Label, input, shown));
                return;
            }

            change = state.SwitchTo(monitor!, code, words);
        }
        else
        {
            var kind = line.Verb switch
            {
                MonitorVerb.Only => MonitorLayout.Only,
                MonitorVerb.Primary => MonitorLayout.Primary,
                MonitorVerb.Duplicate => MonitorLayout.Duplicate,
                _ => MonitorLayout.Extend,
            };
            change = MonitorChange.Arrange(kind, monitor);
        }

        if (await board.Actions.WarningAsync(change, words, cancellationToken).ConfigureAwait(false) is { } warning
            && !await ConfirmAsync(warning, cancellationToken).ConfigureAwait(false))
        {
            sink.Notice(MonitorText.Declined);
            return;
        }

        var outcome = await board.Actions.ApplyAsync(change, words, cancellationToken).ConfigureAwait(false);
        board.NoteAway();
        if (outcome.Failed)
        {
            sink.Error(outcome.Text);
        }
        else
        {
            sink.Notice(outcome.Text);
        }
    }

    /// <summary><c>/monitors</c>'s completion (2026-10-23, <see cref="MonitorCommand.Complete"/>): from the board's snapshot only.</summary>
    private IReadOnlyList<CompletionItem> MonitorChoices(string argText) =>
        _monitors is { } board ? MonitorCommand.Complete(argText, board.State, MonitorWordsFor(board.State.Topology), _effective().MonitorSetups) : [];
}

using NeonSidekick.Midi;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The MIDI pane (2026-11-12, the MIDI plan): <c>/midi</c> and <c>/midi learn</c>. Two tabs over the menu pane — Bindings (each button
/// and what it runs, the skipped entries of a hand-edited file dim, then Learn a button…; Enter edits a command or picks another action, <c>l</c> learns, <c>r</c>
/// relearns the cursor's button, <c>o</c> flips <i>MIDI input</i>, Del removes after asking) and Devices (each input, which are listening,
/// which another app holds, and the last message heard, live). The board is held for the pane's life (<see cref="MidiBoard.Hold"/>), so
/// a foot on the pedal shows what it sends and never runs a binding or closes the pane mid-edit. The learn: a page that waits for the
/// first press (Esc cancels), then a picker of the actions (2026-12-26) and every command with type to filter, then a command's line with its
/// arguments on the input row, checked as a command, then saved; <i>MIDI input</i> is turned on with a notice if it was off. The page is built again as the board
/// changes (<see cref="MenuPane.PickAsync"/>'s <c>stale</c>).
/// </summary>
internal sealed class MidiMenu
{
    private const int Learn = 0;
    private const int Relearn = 1;
    private const int Switch = 2;

    private readonly MidiBoard _board;
    private readonly MenuPane _pane;
    private readonly InputLine _line;
    private readonly AppSettings _settings;
    private readonly Func<AppSettingsData> _effective;
    private readonly Func<IReadOnlyList<CompletionItem>> _commands;
    private readonly Func<string, bool> _isCommand;
    private readonly Func<string, CancellationToken, Task<bool>> _confirm;

    public MidiMenu(MidiBoard board, MenuPane pane, InputLine line, AppSettings settings, Func<AppSettingsData> effective,
        Func<IReadOnlyList<CompletionItem>> commands, Func<string, bool> isCommand, Func<string, CancellationToken, Task<bool>> confirm)
    {
        _board = board ?? throw new ArgumentNullException(nameof(board));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _line = line ?? throw new ArgumentNullException(nameof(line));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _isCommand = isCommand ?? throw new ArgumentNullException(nameof(isCommand));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
    }

    private MidiBindings File => new(_settings.ProfileDirectory);

    // One Bindings row: its markup, its footer, the binding's index (null for the skipped and the learn rows), whether it is the learn row.
    internal sealed record Row(string Markup, string? Footer, int? Index = null, bool LearnRow = false);

    /// <summary>The pane until Esc; with <paramref name="learn"/> it starts on a learn (<c>/midi learn</c>), binding <paramref name="command"/> or <paramref name="action"/> when given.</summary>
    public async Task ShowAsync(bool learn, string? command, ButtonAction? action, CancellationToken cancellationToken)
    {
        using var hold = _board.Hold();
        _board.Reload();   // a hand edit since the board last read the file is shown (2026-11-14, the review's #9); it redraws as it lands
        if (learn)
        {
            await LearnAsync(command, action, cancellationToken).ConfigureAwait(false);
            if (command is not null || action is not null)
            {
                return;
            }
        }

        int tabIndex = 0;
        int cursor = 0;
        while (true)
        {
            var set = _board.Bindings;
            var rows = BindingRows(set, NoteOf);
            var tabs = new List<MenuTab>
            {
                new(MidiText.BindingsTab, rows.Select(r => r.Markup).ToList()) { Caption = BindingsCaption(set), Hint = MidiText.BindingsKeys, Headings = RuleRows(rows) },
                new(MidiText.DevicesTab, DeviceRows()) { Caption = MidiText.HeldCaption, Hint = MidiText.DevicesKeys, Placeholder = true },
            };
            var page = MenuPage.Tabbed(MidiText.Title, tabs, Math.Clamp(tabIndex, 0, tabs.Count - 1), MidiText.BindingsKeys) with
            {
                Buttons =
                [
                    new MenuButton("learn", 'l') { Hidden = true },
                    new MenuButton("relearn", 'r') { Hidden = true },
                    new MenuButton("on/off", 'o') { Hidden = true },
                ],
                TabButtons = true,
                Removes = true,
                Footer = (tab, row) => tab == 0 && row >= 0 && row < rows.Count && rows[row].Footer is { } f ? new MenuFooter(f) : null,
            };

            if (await PickFreshAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return;
            }

            tabIndex = pick.Tab;
            cursor = Math.Max(0, pick.Row);
            if (pick.Refresh)
            {
                continue;
            }

            if (pick.Button == Switch)
            {
                bool on = !_effective().MidiInput;
                _settings.Update(d => d.MidiInput = on);
                _pane.Notice(on ? MidiText.TurnedOn : MidiText.TurnedOff);
                continue;
            }

            if (pick.Button == Learn)
            {
                await LearnAsync(null, null, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (pick.Tab != 0 || pick.Row < 0 || pick.Row >= rows.Count)
            {
                continue;
            }

            var row = rows[pick.Row];
            if (row.LearnRow)
            {
                await LearnAsync(null, null, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (row.Index is not { } index || index >= set.Bindings.Count)
            {
                continue;
            }

            var binding = set.Bindings[index];
            if (pick.Button == Relearn)
            {
                await RelearnAsync(binding, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (pick.Remove)
            {
                if (await _confirm(MidiText.RemoveQuestion(binding), cancellationToken).ConfigureAwait(false))
                {
                    Said(File.Remove(binding), MidiText.Removed(binding));
                }

                continue;
            }

            if (pick.Button < 0 && binding.Action is { } acts)
            {
                // Enter on an action (2026-12-26): no line to edit, so the picker, on the one it has.
                if (await PickRunsAsync(binding.Trigger, acts, cancellationToken).ConfigureAwait(false) is { } picked && picked != binding)
                {
                    Said(picked.Action is { } other ? File.SetAction(binding, other) : File.SetCommand(binding, picked.Command), MidiText.Bound(picked));
                }

                continue;
            }

            if (pick.Button < 0)
            {
                // Enter: the command edited on the input row, prefilled.
                if (await ArgsAsync(page with { Title = MidiText.ArgsTitle(binding.Trigger) }, pick.Row, binding.Command, cancellationToken).ConfigureAwait(false) is { } edited
                    && !string.Equals(edited, binding.Command, StringComparison.Ordinal))
                {
                    Said(File.SetCommand(binding, edited), MidiText.Bound(binding with { Command = edited }));
                }
            }
        }
    }

    /// <summary>The pane's rows for <c>/midi list</c> too: each binding numbered, the skipped entries after.</summary>
    public static IReadOnlyList<string> ListLines(MidiBindingSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var lines = new List<string>();
        for (int i = 0; i < set.Bindings.Count; i++)
        {
            lines.Add(MidiText.ListLine(i + 1, set.Bindings[i]));
        }

        lines.AddRange(set.Skipped.Select(MidiText.SkippedLine));
        return lines;
    }

    private string? BindingsCaption(MidiBindingSet set) =>
        MidiText.FileProblem(set.State) ?? (!_effective().MidiInput && set.Bindings.Count > 0 ? MidiText.OffCaption : null);

    // The bindings tab's rows (2026-11-24, the user's ask): the bindings, a rule, the skipped lines, a rule, then Learn; a rule only between two
    // groups that both have rows, as RuledRows draws them. Each trigger padded to the widest, so the commands line up (the user's pick). A
    // rule's Row has no Index and isn't LearnRow, so a pick on it falls through to the loop's continue, and its band is empty.
    // Padded to width, never cut below its own (TextCells.Cell alone cuts).
    private static string Padded(string text, int width) => TextCells.Cell(text, Math.Max(width, TextCells.Width(text)));

    // What a binding's command does (2026-12-20): its note in the / list, by the command's first word; null when the list doesn't have it.
    private string? NoteOf(string command)
    {
        static string Word(string text) => text.Trim().Split(' ', 2)[0];
        return _commands().FirstOrDefault(c => string.Equals(Word(c.Text), Word(command), StringComparison.OrdinalIgnoreCase))?.Note;
    }

    internal static List<Row> BindingRows(MidiBindingSet set, Func<string, string?>? noteOf = null)
    {
        // At most MidiText.TriggerCap (2026-11-24, review #64): a device's long name padded every row; a longer trigger prints whole, never cut,
        // since the device's name tells two bindings apart.
        int width = Math.Min(set.Bindings.Select(b => TextCells.Width(MidiText.Describe(b.Trigger))).DefaultIfEmpty(0).Max(), MidiText.TriggerCap);
        var groups = new List<List<Row>>
        {
            set.Bindings.Select((b, i) => new Row(Markup.Escape(Padded(MidiText.Describe(b.Trigger), width)) + Theme.DimMarkup("  → ") + Markup.Escape(MidiText.Runs(b)), b.Action is { } acts ? MidiText.ActionFooter(acts) : noteOf?.Invoke(b.Command), i)).ToList(),
            set.Skipped.Select(skipped => new Row(Theme.DimMarkup(MidiText.SkippedLine(skipped)), null)).ToList(),
            new List<Row> { new(Markup.Escape(MidiText.LearnRow), MidiText.LearnRowFooter, LearnRow: true) },
        };
        var rows = new List<Row>();
        foreach (var group in groups.Where(g => g.Count > 0))
        {
            if (rows.Count > 0)
            {
                rows.Add(new Row(SectionRule.Bare, null));
            }

            rows.AddRange(group);
        }

        return rows;
    }

    // The rule rows among BindingRows', for the tab's headings; null with none.
    internal static HashSet<int>? RuleRows(List<Row> rows)
    {
        var rules = Enumerable.Range(0, rows.Count).Where(i => rows[i] is { Index: null, LearnRow: false, Footer: null } r && r.Markup == SectionRule.Bare).ToHashSet();
        return rules.Count > 0 ? rules : null;
    }

    private List<string> DeviceRows()
    {
        var rows = new List<string>();
        var inputs = _board.Inputs;
        if (inputs.Count == 0)
        {
            rows.Add(Theme.DimMarkup(MidiText.NoDevices));
        }

        foreach (var input in inputs)
        {
            string tag = input.Open ? MidiText.OpenTag : input.InUse ? MidiText.InUseTag : input.Problem ?? "";
            rows.Add(Markup.Escape(MidiText.Device(input.Name, input.Occurrence)) + (tag.Length > 0 ? Theme.DimMarkup("  " + tag) : ""));
        }

        rows.Add("");
        rows.Add(Markup.Escape(_board.LastSeen is { } seen ? MidiText.LastHeard(seen) : MidiText.NothingHeard));
        return rows;
    }

    /// <summary>
    /// A relearn of <paramref name="binding"/>, the one shown: a button heard, and only its button changes. An action that can't work on what the
    /// new button sends is refused (2026-12-26). False when nothing was saved.
    /// </summary>
    private async Task<bool> RelearnAsync(MidiBinding binding, CancellationToken cancellationToken)
    {
        if (await CaptureAsync(cancellationToken).ConfigureAwait(false) is not { } trigger)
        {
            _pane.Notice(MidiText.LearnCancelled);
            return false;
        }

        if (binding.Action is { } action && !MidiBinding.Suits(action, trigger.Kind))
        {
            _pane.Error(MidiText.HoldNeedsRelease);
            return false;
        }

        var existing = _board.BindingOf(trigger) is { } bound && !bound.Trigger.SameButton(binding.Trigger) ? bound : null;
        if (existing is not null && !await _confirm(MidiText.Replace(existing), cancellationToken).ConfigureAwait(false))
        {
            _pane.Notice(MidiText.Kept);
            return false;
        }

        // By the shown binding's button, never its index (2026-11-14, the review's #9): a hand edit meanwhile can't move another.
        return Said(File.SetTrigger(binding, trigger, existing), MidiText.Bound(binding with { Trigger = trigger }));
    }

    /// <summary>
    /// The learn: a button heard, what it does picked (or <paramref name="command"/> or <paramref name="action"/> as given) and saved. False when
    /// nothing was saved.
    /// </summary>
    private async Task<bool> LearnAsync(string? command, ButtonAction? action, CancellationToken cancellationToken)
    {
        if (await CaptureAsync(cancellationToken).ConfigureAwait(false) is not { } trigger)
        {
            _pane.Notice(MidiText.LearnCancelled);
            return false;
        }

        var existing = _board.BindingOf(trigger);
        if (existing is not null && !await _confirm(MidiText.Replace(existing), cancellationToken).ConfigureAwait(false))
        {
            _pane.Notice(MidiText.Kept);
            return false;
        }

        MidiBinding? made = null;
        if (action is { } given && !MidiBinding.Suits(given, trigger.Kind))
        {
            _pane.Error(MidiText.HoldNeedsRelease);
        }
        else if (action is { } does)
        {
            made = new MidiBinding(trigger, does);
        }
        else if (command is not null && !_isCommand(command))
        {
            _pane.Error(MidiText.NotCommand(command));
        }
        else if (command is not null)
        {
            made = new MidiBinding(trigger, command);
        }

        made ??= await PickRunsAsync(trigger, null, cancellationToken).ConfigureAwait(false);
        if (made is null)
        {
            _pane.Notice(MidiText.Kept);
            return false;
        }

        // Its command or action named: the Bindings tab, which shows the entries this file can't use, was never drawn, so they stay.
        bool unseen = command is not null || action is not null;
        bool saved = Said(made.Action is { } bound ? File.Bind(trigger, bound, unseen, existing) : File.Bind(trigger, made.Command, unseen, existing), MidiText.Bound(made));
        if (saved && !_effective().MidiInput)
        {
            _settings.Update(d => d.MidiInput = true);
            _pane.Notice(MidiText.TurnedOnToo);
        }

        return saved;
    }

    /// <summary>The first press on any input, or null for Esc; the page says when there is no device or some are another app's.</summary>
    private async Task<MidiTrigger?> CaptureAsync(CancellationToken cancellationToken)
    {
        using var learnCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var learning = _board.LearnAsync(learnCts.Token);
        try
        {
            while (!learning.IsCompleted)
            {
                var inputs = _board.Inputs;
                var inUse = inputs.Where(i => i.InUse).Select(i => MidiText.Device(i.Name, i.Occurrence)).ToList();
                var page = new MenuPage(MidiText.LearnTitle, [Markup.Escape(inputs.Count == 0 ? MidiText.LearnNoDevice : MidiText.LearnWaiting)], "Esc = cancel")
                {
                    Caption = inUse.Count > 0 ? MidiText.LearnInUse(inUse) : null,
                    Placeholder = true,
                };
                if (await PickFreshAsync(page, 0, cancellationToken, learning).ConfigureAwait(false) is null)
                {
                    await learnCts.CancelAsync().ConfigureAwait(false);
                    break;
                }
            }

            return await learning.ConfigureAwait(false);
        }
        finally
        {
            await learnCts.CancelAsync().ConfigureAwait(false);
        }
    }

    /// <summary>What <paramref name="trigger"/>'s button is to run: an action, or a command with its arguments typed; null for Esc on either page.</summary>
    private async Task<MidiBinding?> PickRunsAsync(MidiTrigger trigger, ButtonAction? current, CancellationToken cancellationToken)
    {
        if (await PickAsync(trigger, current, cancellationToken).ConfigureAwait(false) is not { } picked)
        {
            return null;
        }

        if (picked.Action is { } action)
        {
            return new MidiBinding(trigger, action);
        }

        var argsPage = new MenuPage(MidiText.ArgsTitle(trigger), [Markup.Escape(picked.Word)], MidiText.EditKeys);
        return await ArgsAsync(argsPage, 0, picked.Word + " ", cancellationToken).ConfigureAwait(false) is { } line ? new MidiBinding(trigger, line) : null;
    }

    /// <summary>The actions that <paramref name="kind"/>'s button can do (2026-12-26), in the picker's order.</summary>
    internal static IReadOnlyList<ButtonAction> ActionsFor(MidiKind kind) => ButtonActions.All.Where(a => MidiBinding.Suits(a, kind)).ToList();

    /// <summary>
    /// An action, or a command from the <c>/</c> list, picked (type to filter both), or null for Esc: the actions first (2026-12-26), a rule,
    /// then the commands; the cursor starts on <paramref name="current"/>.
    /// </summary>
    private async Task<(ButtonAction? Action, string Word)?> PickAsync(MidiTrigger trigger, ButtonAction? current, CancellationToken cancellationToken)
    {
        string filter = "";
        var allActions = ActionsFor(trigger.Kind);
        int width = allActions.Max(a => TextCells.Width(MidiText.ActionName(a)));
        int item = current is { } on ? Math.Max(0, allActions.ToList().IndexOf(on)) : 0;
        while (true)
        {
            var all = _commands().Where(c => !string.Equals(c.Text, MidiCommand.Word, StringComparison.OrdinalIgnoreCase)).ToList();
            var actions = allActions.Where(a => MenuFilter.Matches(filter, MidiText.ActionName(a), MidiText.ActionNote(a) + " " + ButtonActions.Word(a))).ToList();
            var shown = all.Where(c => MenuFilter.Matches(filter, c.Text, c.Note)).ToList();
            int count = actions.Count + shown.Count;
            var ruled = count == 0
                ? RuledRows.Of([[MenuFilter.NoMatchRow(filter)]])
                : RuledRows.Of(
                [
                    actions.Select(a => ActionRow(a, width)).ToList(),
                    shown.Select(c => Markup.Escape(c.Text) + new string(' ', MentionCompleter.NoteGap) + Theme.DimMarkup(c.Note)).ToList(),
                ]);
            var page = new MenuPage(MidiText.PickTitle(trigger), ruled.Rows, MenuFilter.Hint(MidiText.PickerKeys, filter))
            {
                Filter = filter,
                Placeholder = count == 0,
                Headings = ruled.Headings,
                Caption = filter.Length > 0 ? MenuFilter.Caption(filter, count, allActions.Count + all.Count) : null,
                Footer = (_, row) => ruled.ItemOf(row) is >= 0 and var at && at < actions.Count ? new MenuFooter(MidiText.ActionFooter(actions[at])) : null,
            };
            if (await _pane.PickAsync(page, ruled.RowOf(item), cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return null;
            }

            if (pick.Filter is { } typed)
            {
                filter = typed;
                item = 0;
                continue;
            }

            if (count > 0 && ruled.ItemOf(pick.Row) is >= 0 and var chosen)
            {
                return chosen < actions.Count ? (actions[chosen], "") : (null, shown[chosen - actions.Count].Text);
            }
        }
    }

    // An action's picker row: its name, and its dim note in the actions' own column.
    internal static string ActionRow(ButtonAction action, int width) =>
        Markup.Escape(Padded(MidiText.ActionName(action), width)) + new string(' ', MentionCompleter.NoteGap) + Theme.DimMarkup(MidiText.ActionNote(action));

    /// <summary>The command line with its arguments typed on the input row, checked as a command; null for Esc or one that isn't.</summary>
    private async Task<string?> ArgsAsync(MenuPage page, int row, string initial, CancellationToken cancellationToken)
    {
        while (true)
        {
            var result = await _pane.EditAsync(page with { Hint = MidiText.EditKeys, Buttons = null }, row, _line, initial, allowEmpty: false, cancellationToken).ConfigureAwait(false);
            if (result is not InputResult.Submitted { Text: var text } || string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            string line = text.Trim();
            if (_isCommand(line))
            {
                return line;
            }

            _pane.Error(MidiText.NotCommand(line));
            initial = line;
        }
    }

    // A save's outcome on the status line, the board told; true when it saved.
    private bool Said(MidiSaveOutcome outcome, string saved)
    {
        switch (outcome)
        {
            case MidiSaveOutcome.Saved:
                _pane.Notice(saved);
                _board.Reload();
                return true;
            case MidiSaveOutcome.Newer:
                _pane.Error(MidiText.NewerFile);
                return false;
            case MidiSaveOutcome.Gone:
                _pane.Error(MidiText.ChangedOnDisk);
                _board.Reload();   // the pane shows the file as it is now
                return false;
            default:
                _pane.Error(MidiText.SaveFailed);
                return false;
        }
    }

    /// <summary>A pick on <paramref name="page"/>, shown again (a <c>Refresh</c> pick) as the board changes or <paramref name="until"/> ends.</summary>
    private async Task<MenuPick?> PickFreshAsync(MenuPage page, int cursor, CancellationToken cancellationToken, Task? until = null)
    {
        using var stale = new CancellationTokenSource();
        long drawn = _board.Version;
        void OnChanged()
        {
            if (_board.Version != drawn || until?.IsCompleted == true)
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
            return await _pane.PickAsync(page, cursor, cancellationToken, stale: stale.Token).ConfigureAwait(false);
        }
        finally
        {
            _board.Changed -= OnChanged;
        }
    }
}

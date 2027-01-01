using NeonSidekick.Bench;
using NeonSidekick.UI;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── Deleting saved bench runs (2026-11-28, Item #8 of the /usage cleanup, the user's ask) ─────────────────────────────────────────────

internal sealed partial class ChatScreen
{
    // The Bench tab's last build (its stops and what each stands for), and where its cursor comes back to after a delete's question: the
    // stop's own target (a No keeps it), else its index (the row that took a deleted one's place, clamped to the last).
    private UsageText.BenchLayoutResult? _benchLayout;
    private UsageText.BenchStop? _usageReturnKey;
    private int _usageReturnIndex = -1;

    // The run button closed the pane (2026-12-02): the visit's loop opens the run picker, not a delete.
    private bool _usageBenchRun;

    // The export button closed the pane (2026-12-29): the visit's loop asks and writes, not a delete.
    private bool _usageBenchExport;

    // The Prompt tab's edit button pressed (2026-12-12): the file's word, which the visit loop opens once the pane has closed.
    private string? _usagePromptEdit;

    // The tests opened in About the tests this visit (2026-12-02), by id.
    private readonly HashSet<string> _benchOpen = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether <c>/bench</c> is running a test now (2026-11-28, pass 6 of the gap review): the run appends to the same <c>tests.json</c>, and
    /// each caller makes its own <see cref="BenchHistory"/>, so its lock doesn't serialize a run against a delete; the Bench tab's Del, Backspace
    /// and <see cref="UsageText.BenchDeleteAllButton"/> refuse while it's set. The typed <c>/bench forget</c> needs no check: under a run it is
    /// deferred to the run's end, as every <c>/bench</c> form is. Since 2026-11-29 (the review of 48472034's #4 and #48) a count of the runs
    /// under way (<see cref="_benchRuns"/>), held from the run's start through its append.
    /// </summary>
    private bool _benchRunning => Volatile.Read(ref _benchRuns) > 0;

    private int _benchRuns;

    /// <summary>The Bench tab's content, its stops kept for the keys (the pane reads <see cref="InfoTab.Stops"/> after this build).</summary>
    private IRenderable UsageBenchTab()
    {
        int width = Math.Max(1, _pane.Profile.Width);
        var layout = UsageText.BenchLayout(BenchRuns(), BenchCurrent(), UsageBodyWidth(), r => ScreenPane.RenderLines(r, _pane, width).Count,
            _benchOpen);
        _benchLayout = layout;
        return layout.Content;
    }

    /// <summary>The test an About the tests stop stands for (2026-12-02), null for any other stop.</summary>
    private string? UsageBenchTest(int stop) =>
        _benchLayout?.Targets is { } targets && stop >= 0 && stop < targets.Count ? targets[stop].TestId : null;

    /// <summary>The Tests row a stop stands for (2027-01-01), whose runs Enter lists; null for a recent run or a test's explanation.</summary>
    private UsageText.BenchStop? UsageBenchRow(int stop) =>
        _benchLayout?.Targets is { } targets && stop >= 0 && stop < targets.Count && targets[stop] is { IsRuns: true, At: null } row ? row : null;

    /// <summary>
    /// The Bench stop's hint: a test's row opens or closes (2026-12-02), the rest delete. A biggest session's restore (2026-11-29) went with the
    /// Session database to the Sessions tab on 2026-12-04.
    /// </summary>
    private string UsageBenchStopKeys(int stop) => UsageBenchRow(stop) is not null ? UsageText.BenchGridStopKeys   // 2027-01-01
        : UsageBenchTest(stop) is null ? UsageText.BenchStopKeys
        : UsageBenchHasRuns() ? UsageText.BenchAboutExportStopKeys : UsageText.BenchAboutStopKeys;

    /// <summary>Whether runs are saved, as the tab was last built: what draws 📗 export and 🗑️ delete all, and names the export in the hints.</summary>
    private bool UsageBenchHasRuns() => _benchLayout is { } layout ? layout.Targets.Any(t => t.IsRuns) : BenchRuns().Count > 0;   // a test's row is no run (2026-12-02)

    /// <summary>
    /// <paramref name="text"/> run as typed when the visit ends (2026-12-02, from <see cref="UsageRestoreSession"/> for the run button too): pended
    /// to the idle line, or under a reply deferred to its end with the deferred notice.
    /// </summary>
    private void UsageRunAsTyped(string text)
    {
        var submitted = new SubmittedLine(text, text, [], text);
        if (_turnRunning)
        {
            Post(() => _transcript.Notice(MidTurnDeferredNotice(text)));
            if (_botChatRunning || !QueueLine(submitted))
            {
                Pend(submitted);
            }
        }
        else
        {
            Pend(submitted);
        }
    }

    /// <summary>The Bench stop the cursor starts on: the stop a question left from (its target, else its index, clamped), else the first grid row.</summary>
    private int UsageBenchInitialStop()
    {
        var targets = _benchLayout?.Targets ?? [];
        if (targets.Count == 0)
        {
            return 0;
        }

        // Used once (2026-11-29, the review of 48472034's #53): a Tab away and back after the delete starts on the first row again.
        var returnKey = _usageReturnKey;
        int returnIndex = _usageReturnIndex;
        _usageReturnKey = null;
        _usageReturnIndex = -1;
        if (returnKey is { } key && targets.ToList().IndexOf(key) is int at and >= 0)
        {
            return at;
        }

        return returnIndex >= 0 ? Math.Clamp(returnIndex, 0, targets.Count - 1) : 0;
    }

    /// <summary>
    /// A Bench stop's key: Del (or Backspace with no find typed) closes the pane for the delete's question, refused while a run goes. Enter on a Tests row
    /// (2027-01-01, the user's ask; the pane sends a double-click as Enter) closes it for the row's runs, a run going or not: that only reads.
    /// </summary>
    private Task<InfoStopResult> UsageBenchStopKeyAsync(int stop, InfoStopKey key, ReplyRun reply)
    {
        // A test in About the tests (2026-12-02): Enter or Space opens or closes its explanation, in place; Del does nothing there.
        if (UsageBenchTest(stop) is { } test)
        {
            if (key is not (InfoStopKey.Enter or InfoStopKey.Space))
            {
                return Task.FromResult(InfoStopResult.Ignored);
            }

            if (!_benchOpen.Remove(test))
            {
                _benchOpen.Add(test);
            }

            return Task.FromResult(InfoStopResult.Stay);
        }

        if (key == InfoStopKey.Enter && UsageBenchRow(stop) is not null)
        {
            return Task.FromResult(InfoStopResult.Close);
        }

        // Space, and Enter on a recent run, do nothing, so nothing is rebuilt (2026-11-29, the review of 48472034's #45).
        if (key != InfoStopKey.Delete)
        {
            return Task.FromResult(InfoStopResult.Ignored);
        }

        if (_benchRunning)
        {
            new UsageStatusSink(UsageSink(reply), _info).Notice(BenchText.NotWhileRunning);
            return Task.FromResult(InfoStopResult.Stay);
        }

        return Task.FromResult(InfoStopResult.Close);
    }

    /// <summary>
    /// The Bench tab's <see cref="UsageText.BenchRunButton"/> (2026-12-02, the user's ask): always drawn; <see cref="UsageText.BenchRunKey"/> or a
    /// click closes the pane for the run picker (<see cref="UsageBenchPickAsync"/>), the cursor's stop kept to come back to; refused while a
    /// run goes.
    /// </summary>
    private InfoButton UsageBenchRunButton(ReplyRun reply) => new(
        UsageText.BenchRunButton,
        new InfoKey(UsageText.BenchRunKey),
        () => true,
        stop =>
        {
            if (_benchRunning)
            {
                new UsageStatusSink(UsageSink(reply), _info).Notice(BenchText.NotWhileRunning);
                return InfoStopResult.Stay;
            }

            UsageBenchKeepStop(stop);
            _usageBenchRun = true;
            return InfoStopResult.Close;
        });

    /// <summary>The cursor's stop kept to come back to after a button's picker or question.</summary>
    private void UsageBenchKeepStop(int stop)
    {
        var targets = _benchLayout?.Targets ?? [];
        _usageReturnKey = stop >= 0 && stop < targets.Count ? targets[stop] : null;
        _usageReturnIndex = stop;
    }

    /// <summary>
    /// The Bench tab's <see cref="UsageText.BenchExportButton"/> (2026-12-29, the user's ask): drawn while runs are saved; <see cref="UsageText.BenchExportKey"/>
    /// or a click closes the pane for the question (<see cref="UsageBenchExportAsync"/>). Not refused while a run goes: it only reads the file.
    /// </summary>
    private InfoButton UsageBenchExportButton() => new(
        UsageText.BenchExportButton,
        new InfoKey(UsageText.BenchExportKey),
        UsageBenchHasRuns,
        stop =>
        {
            UsageBenchKeepStop(stop);
            _usageBenchExport = true;
            return InfoStopResult.Close;
        });

    /// <summary>
    /// The export the button closed the pane for (2026-12-29): the app's yes/no naming the file, cursor on No; a yes writes the runs as they are by then
    /// (<see cref="BenchExport.Write"/>) and says so on the status line. A No says nothing, as the persona button's: nothing was at risk.
    /// </summary>
    private async Task UsageBenchExportAsync(ReplyRun reply, CancellationToken cancellationToken)
    {
        var status = new UsageStatusSink(UsageSink(reply), _info);
        var history = new BenchHistory(_settings.ProfileDirectory);
        if (!history.TryRuns(out var saved, out string? unread))
        {
            status.Error(BenchText.RunsUnread(unread));
            return;
        }

        int count = saved.Count;
        if (count == 0)
        {
            status.Notice(BenchText.NoneSaved);
            return;
        }

        var (target, refusal) = BenchExport.Plan(_files, null, _time);
        if (target is null)
        {
            status.Error(refusal!);
            return;
        }

        if (!await ConfirmAsync(BenchText.ExportQuestion(count, target.Full), cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var (line, failed) = history.TryRuns(out saved, out unread) ? BenchExport.Write(target, saved, _time) : (BenchText.RunsUnread(unread), true);
        if (failed)
        {
            status.Error(line);
        }
        else
        {
            status.Notice(line);
        }
    }

    /// <summary>
    /// One of the Prompt tab's edit buttons (2026-12-12, the user's ask: <c>/sys</c> folded into <c>/usage</c>): its key or a click closes the pane, the visit
    /// loop opens <paramref name="word"/>'s file in the editor (<see cref="HandlePromptFilesAsync"/>, as <c>/usage &lt;word&gt;</c>), and the pane comes back
    /// on System › Prompt, built from the files again. A press is synchronous, so it goes the Bench run button's way. Since 2026-12-19 the reset's too
    /// (<c>persona reset</c>), drawn only while <paramref name="shown"/>.
    /// </summary>
    private InfoButton UsagePromptEditButton(string title, char key, string word, bool shown = true) => new(
        title,
        new InfoKey(key),
        () => shown,
        _ =>
        {
            _usagePromptEdit = word;
            return InfoStopResult.Close;
        });

    /// <summary>
    /// The run picker (2026-12-02): what <c>/bench</c> takes in lists (later that day, the user's ask), the groups and every test under
    /// <see cref="UsageText.BenchRunGroupsHeading"/>, each test under <see cref="UsageText.BenchRunTestsHeading"/>, <c>missing</c> under
    /// <see cref="UsageText.BenchRunModelsHeading"/> (<see cref="BenchRunRows"/>), the cursor on <c>all</c>. The word picked, or null for Esc.
    /// </summary>
    private async Task<string?> UsageBenchPickAsync(CancellationToken cancellationToken)
    {
        var choices = BenchRunChoices();
        var (rows, headings, choiceOf) = BenchRunRows(choices, BenchRunSections);
        int? picked = await _menu.ChooseAsync(new MenuPage(UsageText.BenchRunTitle, rows, SettingsMenu.PickKeys) { Headings = headings }, cancellationToken,
            choiceOf.ToList().IndexOf(0)).ConfigureAwait(false);
        return picked is int row && row >= 0 && row < choiceOf.Count && choiceOf[row] is int at and >= 0 ? choices[at].Word : null;
    }

    /// <summary>How many of <see cref="BenchRunChoices"/> are groups: <c>all</c> and each category's word; the tests follow, then <c>missing</c> (2026-12-29).</summary>
    internal static int BenchRunGroupCount => 1 + BenchCatalog.CategoryWords.Count;

    /// <summary>The run picker's headings, each with its first choice of <see cref="BenchRunChoices"/> (2026-12-29).</summary>
    internal static IReadOnlyList<(string Heading, int Start)> BenchRunSections =>
    [
        (UsageText.BenchRunGroupsHeading, 0),
        (UsageText.BenchRunTestsHeading, BenchRunGroupCount),
        (UsageText.BenchRunModelsHeading, BenchRunGroupCount + BenchCatalog.All.Count),
    ];

    /// <summary>
    /// The run picker's rows (2026-12-02, the user's ask: groups and single tests apart): each of <paramref name="sections"/>' headings over the choices
    /// from its start (a blank line before every one but the first), each choice its word padded and its note dim; the headings' rows,
    /// and each row's choice (-1 for a heading or a blank). Pure.
    /// </summary>
    internal static (IReadOnlyList<string> Rows, IReadOnlySet<int> Headings, IReadOnlyList<int> ChoiceOf) BenchRunRows(IReadOnlyList<(string Word, string Note)> choices,
        IReadOnlyList<(string Heading, int Start)> sections)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(sections);
        int width = choices.Max(c => c.Word.Length) + 2;
        var rows = new List<string>();
        var headings = new HashSet<int>();
        var choiceOf = new List<int>();
        for (int i = 0; i < choices.Count; i++)
        {
            foreach (var (heading, _) in sections.Where(s => s.Start == i))
            {
                if (rows.Count > 0)
                {
                    rows.Add("");   // the gap before a heading, as the settings tabs (2026-12-02)
                    choiceOf.Add(-1);
                }

                headings.Add(rows.Count);
                rows.Add(SectionRule.Markup(heading));
                choiceOf.Add(-1);
            }

            rows.Add(Spectre.Console.Markup.Escape(choices[i].Word.PadRight(width)) + Theme.DimMarkup(choices[i].Note));
            choiceOf.Add(i);
        }

        return (rows, headings, choiceOf);
    }

    /// <summary>The run picker's choices in order (2026-12-02): <c>all</c>, each group's word, each test's id, <c>missing</c> (last since 2026-12-29), with <c>/bench</c>'s completion notes. Pure.</summary>
    internal static IReadOnlyList<(string Word, string Note)> BenchRunChoices() =>
    [
        (BenchCatalog.AllWord, BenchText.AllNote),
        .. BenchCatalog.CategoryWords.Select(g => (g.Word, BenchText.GroupNote(g.Category))),
        .. BenchCatalog.All.Select(t => (t.Id, t.Name)),
        (BenchText.MissingWord, BenchText.MissingNote),
    ];

    /// <summary>
    /// The Bench tab's <see cref="UsageText.BenchDeleteAllButton"/> (2026-11-28): drawn while runs are saved, Shift+Del or a click closes the pane for
    /// the delete-all question; refused while a run goes. The cursor's stop is kept to come back to.
    /// </summary>
    private InfoButton UsageBenchDeleteAllButton(ReplyRun reply) => new(
        UsageText.BenchDeleteAllButton,   // the strip spaces and measures it (2026-12-16; spaced here from 2026-11-29)
        new InfoKey(null, ConsoleKey.Delete, ConsoleModifiers.Shift),
        UsageBenchHasRuns,
        stop =>
        {
            if (_benchRunning)
            {
                new UsageStatusSink(UsageSink(reply), _info).Notice(BenchText.NotWhileRunning);
                return InfoStopResult.Stay;
            }

            _usageReturnKey = null;
            _usageReturnIndex = stop;
            return InfoStopResult.Close;
        });

    /// <summary>
    /// The delete a Bench stop (or the delete-all button, <paramref name="key"/> <see cref="InfoStopKey.Button"/>) closed the pane for
    /// (2026-11-28): the app's yes/no, cursor on No, then the runs deleted on a yes and one line through the visit's sink (posted under a
    /// reply, never written into it); a failed write to the status line too, the file as it was. A grid row deletes every run of that model
    /// and level, older ones too. Since 2026-11-29 (the review of 48472034's #16, #40 and #59): only the button deletes all, a Del whose stop
    /// is gone doing nothing; a No says kept; a file changed since the tab was drawn says the runs are gone, on the status line.
    /// </summary>
    private async Task UsageBenchDeleteAsync(int stop, InfoStopKey key, ReplyRun reply, CancellationToken cancellationToken)
    {
        var lines = UsageSink(reply);
        var status = new UsageStatusSink(lines, _info);
        var targets = _benchLayout?.Targets ?? [];
        var target = stop >= 0 && stop < targets.Count ? targets[stop] : null;
        if (target is not null)
        {
            _usageReturnKey = target;
            _usageReturnIndex = stop;
        }
        else if (key != InfoStopKey.Button)
        {
            status.Notice(BenchText.AlreadyGone);
            return;
        }

        _ = await BenchDeleteAskedAsync(target, question => ConfirmAsync(question, cancellationToken), lines, status).ConfigureAwait(false);
    }

    /// <summary>
    /// The delete itself, the tab's and the runs page's (2027-01-01): <paramref name="target"/>'s runs (null for all) read again, asked through
    /// <paramref name="confirm"/> and deleted. What was done goes to <paramref name="lines"/>, what stopped it to <paramref name="status"/>.
    /// How many were deleted.
    /// </summary>
    private async Task<int> BenchDeleteAskedAsync(UsageText.BenchStop? target, Func<string, Task<bool>> confirm, INoticeSink lines, INoticeSink status)
    {
        var history = new BenchHistory(_settings.ProfileDirectory);
        if (!history.TryRuns(out var runs, out string? unread))
        {
            status.Error(BenchText.RunsUnread(unread));
            return 0;
        }

        string question;
        Func<BenchRun, bool> match;
        if (target is null)
        {
            if (runs.Count == 0)
            {
                status.Notice(BenchText.NoneSaved);
                return 0;
            }

            question = BenchText.DeleteAllQuestion(runs.Count);
            match = _ => true;
        }
        else if (target.At is not null)
        {
            if (runs.FirstOrDefault(target.Matches) is not { } run)
            {
                status.Notice(runs.Count == 0 ? BenchText.NoneSaved : BenchText.AlreadyGone);
                return 0;
            }

            question = BenchText.DeleteRunQuestion(run);
            match = target.Matches;
        }
        else
        {
            int count = runs.Count(target.Matches);
            if (count == 0)
            {
                status.Notice(runs.Count == 0 ? BenchText.NoneSaved : BenchText.AlreadyGone);
                return 0;
            }

            question = BenchText.DeleteRowQuestion(count, target.Model, target.Level);
            match = target.Matches;
        }

        if (!await confirm(question).ConfigureAwait(false))
        {
            lines.Notice(KeptNotice);
            return 0;
        }

        if (_benchRunning)
        {
            // A run began while the question was up.
            status.Notice(BenchText.NotWhileRunning);
            return 0;
        }

        int? removed = history.Remove(match, out string? error);
        if (removed is not { } n)
        {
            status.Error(BenchText.DeleteFailed(error));
            return 0;
        }

        if (n > 0)
        {
            lines.Notice(BenchText.Deleted(n, all: target is null));
        }
        else
        {
            status.Notice(BenchText.AlreadyGone);   // the file changed during the question: the typed form's NoneMatch
        }

        return n;
    }

    /// <summary>A notice to the screen's lines and the menu pane's status line (2027-01-01), as <see cref="UsageStatusSink"/> has it for the Usage pane.</summary>
    private sealed class UsagePageSink(INoticeSink lines, MenuPane pane) : INoticeSink
    {
        public void Notice(string text)
        {
            lines.Notice(text);
            pane.Notice(text);
        }

        public void Warning(string text)
        {
            lines.Warning(text);
            pane.Warning(text);
        }

        public void Error(string text)
        {
            lines.Error(text);
            pane.Error(text);
        }
    }

    /// <summary>
    /// The runs behind a Tests row (2027-01-01, the user's ask): <see cref="UsageText.BenchRunsPage"/> in the menu pane, the cursor on the newest. Esc is back
    /// on Bench at the row; Enter does nothing; Del deletes the run under the cursor, asking, and stays, the last one gone going back. On the menu
    /// pane, not a second visit of the Usage pane, which would forget its sub-tabs and its row. The file is read on opening and after a delete, never on a
    /// resize: a held one is waited for.
    /// </summary>
    private async Task UsageBenchRowRunsAsync(int stop, ReplyRun reply, CancellationToken cancellationToken)
    {
        UsageBenchKeepStop(stop);
        var lines = UsageSink(reply);
        var history = new BenchHistory(_settings.ProfileDirectory);
        if (UsageBenchRow(stop) is not { } row)
        {
            return;
        }

        var page = new UsagePageSink(lines, _menuPane);
        int cursor = 1;   // under the heading row
        int deleted = 0;
        try
        {
            while (true)
            {
                if (!history.TryRuns(out var runs, out string? unread))
                {
                    new UsageStatusSink(lines, _info).Error(BenchText.RunsUnread(unread));
                    return;
                }

                bool read = false;
                while (!read)
                {
                    var built = UsageText.BenchRunsPage(runs, row, UsageBodyWidth());
                    if (built.Rows.Count == 0)
                    {
                        // The last one just deleted is in the lines already; the tab's status line says it too, since this page's closes with it.
                        if (deleted > 0)
                        {
                            _info.Status(MenuPane.NoticeKind.Notice, BenchText.Deleted(deleted));
                        }
                        else
                        {
                            new UsageStatusSink(lines, _info).Notice(BenchText.AlreadyGone);
                        }

                        return;
                    }

                    cursor = Math.Clamp(cursor, 1, built.Runs.Count(r => r is not null));
                    var shown = new MenuPage(UsageText.BenchRunsTitle(row.Model, row.Level), built.Rows, UsageText.BenchRowRunsKeys)
                    {
                        Notes = built.Notes,
                        PinnedRows = 1,
                        Removes = true,
                        SizedRows = true,
                    };
                    if (await _menuPane.PickAsync(shown, cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
                    {
                        return;
                    }

                    cursor = pick.Row;
                    if (pick.Refresh || !pick.Remove || pick.Row < 0 || pick.Row >= built.Runs.Count || built.Runs[pick.Row] is not { } run)
                    {
                        continue;   // a resize, or Enter
                    }

                    if (_benchRunning)
                    {
                        page.Notice(BenchText.NotWhileRunning);
                        continue;
                    }

                    deleted = await BenchDeleteAskedAsync(new UsageText.BenchStop(run.Model, run.Level, run.At),
                        question => _menu.ConfirmAsync(question, cancellationToken, close: false), page, page).ConfigureAwait(false);
                    read = true;
                }
            }
        }
        finally
        {
            _menuPane.Close();
        }
    }

    /// <summary>
    /// <c>/bench forget all|last|&lt;model&gt; [&lt;level&gt;]</c> at the screen (2026-11-28, Item #8): the runs it picks (<see cref="BenchText.ForgetMatches"/>)
    /// deleted after the app's yes/no (on the page too for a command from it), then one line; a miss or nothing saved is an error and changes
    /// nothing. Bare, the forms.
    /// </summary>
    private async Task BenchForgetAsync(string words, CancellationToken cancellationToken)
    {
        if (words.Length == 0)
        {
            _transcript.Notice(BenchText.ForgetHelp);
            return;
        }

        var history = new BenchHistory(_settings.ProfileDirectory);
        if (!history.TryRuns(out var runs, out string? unread))
        {
            _transcript.Error(BenchText.RunsUnread(unread));
            return;
        }

        if (runs.Count == 0)
        {
            _transcript.Error(BenchText.NoneSaved);
            return;
        }

        var picked = BenchText.ForgetMatches(words, runs);
        if (picked.Count == 0)
        {
            _transcript.Error(BenchText.NoneMatch(words));
            return;
        }

        if (!await ConfirmAsync(BenchText.ForgetQuestion(words, picked), cancellationToken).ConfigureAwait(false))
        {
            _transcript.Notice(KeptNotice);   // 2026-11-29, the review of 48472034's #40
            return;
        }

        int? removed = history.Remove(BenchText.Picks(picked), out string? error);
        if (removed is not { } n)
        {
            _transcript.Error(BenchText.DeleteFailed(error));
            return;
        }

        if (n == 0)
        {
            _transcript.Error(BenchText.NoneMatch(words));   // the file changed during the question (#16)
            return;
        }

        _transcript.Notice(BenchText.Deleted(n, all: BenchText.IsForgetAll(words)));
    }

    /// <summary>
    /// <c>/bench</c>'s argument list after <c>forget </c> (2026-11-28, Item #8): <c>all</c>, <c>last</c> and the saved runs' models (distinct,
    /// ignoring case); after a model, its runs' levels (<see cref="BenchRun.Level"/>, <c>-</c> for none, an empty level too). Nothing past that. Since
    /// 2026-11-29 (the review of 48472034's #9 and #67) a model's name may hold spaces: the model is the longest saved one the text starts
    /// with, followed by a space; with none, the models are offered again over the whole text, so <c>forget my mo</c> completes <c>my model</c>.
    /// </summary>
    internal static IReadOnlyList<CompletionItem> BenchForgetChoices(string argText, IReadOnlyList<BenchRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        int first = argText.IndexOf(' ', StringComparison.Ordinal);
        if (first < 0)
        {
            return [];
        }

        string prefix = argText[..(first + 1)];
        string rest = argText[prefix.Length..];
        string? model = runs.Select(r => r.Model).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(m => m.Length > 0 && rest.Length > m.Length && rest[m.Length] == ' ' && rest.StartsWith(m, StringComparison.OrdinalIgnoreCase))
            .MaxBy(m => m.Length);
        if (model is null)
        {
            var items = new List<CompletionItem>
            {
                new(prefix + BenchText.ForgetAllWord, BenchText.ForgetAllNote),
                new(prefix + BenchText.ForgetLastWord, BenchText.ForgetLastNote),
            };
            items.AddRange(runs.GroupBy(r => r.Model, StringComparer.OrdinalIgnoreCase)
                .Select(g => new CompletionItem(prefix + g.Key, BenchText.SavedRunsNote(g.Count()))));
            return MentionCompleter.Matches(items, argText);
        }

        if (rest[(model.Length + 1)..].Contains(' ', StringComparison.Ordinal))
        {
            return [];
        }

        string head = prefix + rest[..(model.Length + 1)];
        var levels = runs.Where(r => r.Model.Equals(model, StringComparison.OrdinalIgnoreCase))
            .GroupBy(r => string.IsNullOrEmpty(r.Level) ? BenchText.NoLevelWord : r.Level, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CompletionItem(head + g.Key, g.Key == BenchText.NoLevelWord ? BenchText.NoLevelNote : BenchText.SavedRunsNote(g.Count())))
            .ToList();
        return MentionCompleter.Matches(levels, argText);
    }
}

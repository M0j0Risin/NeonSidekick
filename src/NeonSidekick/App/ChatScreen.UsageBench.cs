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
        var layout = UsageText.BenchLayout(BenchRuns(), BenchCurrent(), UsageBodyWidth(), r => ScreenPane.RenderLines(r, _pane, width).Count, UsageDatabaseStats(),
            UsageModelsFacts(_usageModelStats ??= _sessions.ModelStats()), _benchOpen);   // Models at the top again (2026-11-30, the user's ask)
        _benchLayout = layout;
        return layout.Content;
    }

    /// <summary>
    /// The Session database section's figures (2026-11-29, the user's ask), read when the tab is built: the unreadable sentinel while the
    /// store can't be read, so the section says so rather than vanishing.
    /// </summary>
    private Sessions.SessionDbStats UsageDatabaseStats()
    {
        var effective = _effective();
        return _sessions.DatabaseStats(_time.GetUtcNow(), effective.SessionRetentionDays, _time.LocalTimeZone) is { } stats
            ? stats with { Logging = effective.SessionLogging }
            : Sessions.SessionDbStats.Unreadable;
    }

    /// <summary>The biggest session a Bench stop stands for (2026-11-29), null for a grid row or a run.</summary>
    private long? UsageBenchSession(int stop) =>
        _benchLayout?.Targets is { } targets && stop >= 0 && stop < targets.Count ? targets[stop].SessionId : null;

    /// <summary>The test an About the tests stop stands for (2026-12-02), null for any other stop.</summary>
    private string? UsageBenchTest(int stop) =>
        _benchLayout?.Targets is { } targets && stop >= 0 && stop < targets.Count ? targets[stop].TestId : null;

    /// <summary>
    /// The Bench stop's hint (2026-11-29): a biggest session restores (the delete-all chord while runs are saved), a test's row opens or closes
    /// (2026-12-02), the rest delete.
    /// </summary>
    private string UsageBenchStopKeys(int stop) => UsageBenchTest(stop) is not null ? UsageText.BenchAboutStopKeys
        : UsageBenchSession(stop) is null ? UsageText.BenchStopKeys
        : _benchLayout?.Targets.Any(t => t.IsRuns) == true ? UsageText.BenchSessionStopKeysWithDeleteAll : UsageText.BenchSessionStopKeys;

    /// <summary>
    /// Enter on a biggest session (2026-11-29, the user's ask): the visit ends and <c>/sessions &lt;id&gt;</c> runs as typed, with its own
    /// questions: pended to the idle line, or under a reply deferred to its end with the deferred notice, as /usage's compact jump.
    /// </summary>
    private void UsageRestoreSession(long id) => UsageRunAsTyped("/sessions " + id.ToString(System.Globalization.CultureInfo.InvariantCulture));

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

    /// <summary>A Bench stop's key: Del (or Backspace with no find typed) closes the pane for the delete's question, refused while a run goes.</summary>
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

        // A biggest session (2026-11-29): Enter closes the pane to restore it, Del does nothing there.
        if (UsageBenchSession(stop) is not null)
        {
            return Task.FromResult(key == InfoStopKey.Enter ? InfoStopResult.Close : InfoStopResult.Ignored);
        }

        // Space and Enter do nothing on a Bench row, so nothing is rebuilt (2026-11-29, the review of 48472034's #45).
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

            var targets = _benchLayout?.Targets ?? [];
            _usageReturnKey = stop >= 0 && stop < targets.Count ? targets[stop] : null;
            _usageReturnIndex = stop;
            _usageBenchRun = true;
            return InfoStopResult.Close;
        });

    /// <summary>
    /// The run picker (2026-12-02): what <c>/bench</c> takes in two lists (later that day, the user's ask), the groups and every test under
    /// <see cref="UsageText.BenchRunGroupsHeading"/>, each test under <see cref="UsageText.BenchRunTestsHeading"/> (<see cref="BenchRunRows"/>), the
    /// cursor on <c>all</c>. The word picked, or null for Esc.
    /// </summary>
    private async Task<string?> UsageBenchPickAsync(CancellationToken cancellationToken)
    {
        var choices = BenchRunChoices();
        var (rows, headings, choiceOf) = BenchRunRows(choices, BenchRunGroupCount);
        int? picked = await _menu.ChooseAsync(new MenuPage(UsageText.BenchRunTitle, rows, SettingsMenu.PickKeys) { Headings = headings }, cancellationToken,
            choiceOf.ToList().IndexOf(0)).ConfigureAwait(false);
        return picked is int row && row >= 0 && row < choiceOf.Count && choiceOf[row] is int at and >= 0 ? choices[at].Word : null;
    }

    /// <summary>How many of <see cref="BenchRunChoices"/> are groups: <c>all</c> and each category's word; the tests follow.</summary>
    internal static int BenchRunGroupCount => 1 + BenchCatalog.CategoryWords.Count;

    /// <summary>
    /// The run picker's rows (2026-12-02, the user's ask: groups and single tests apart): the Groups heading over the first
    /// <paramref name="groups"/> choices, a blank line, the Tests heading over the rest, each choice its word padded and its note dim; the
    /// headings' rows, and each row's choice (-1 for a heading or the blank). Pure.
    /// </summary>
    internal static (IReadOnlyList<string> Rows, IReadOnlySet<int> Headings, IReadOnlyList<int> ChoiceOf) BenchRunRows(IReadOnlyList<(string Word, string Note)> choices, int groups)
    {
        ArgumentNullException.ThrowIfNull(choices);
        int width = choices.Max(c => c.Word.Length) + 2;
        var rows = new List<string>();
        var headings = new HashSet<int>();
        var choiceOf = new List<int>();
        void Heading(string title)
        {
            headings.Add(rows.Count);
            rows.Add(SectionRule.Markup(title));
            choiceOf.Add(-1);
        }

        Heading(UsageText.BenchRunGroupsHeading);
        for (int i = 0; i < choices.Count; i++)
        {
            if (i == groups)
            {
                rows.Add("");   // the gap before a heading, as the settings tabs (2026-12-02)
                choiceOf.Add(-1);
                Heading(UsageText.BenchRunTestsHeading);
            }

            rows.Add(Spectre.Console.Markup.Escape(choices[i].Word.PadRight(width)) + Theme.DimMarkup(Spectre.Console.Markup.Escape(choices[i].Note)));
            choiceOf.Add(i);
        }

        return (rows, headings, choiceOf);
    }

    /// <summary>The run picker's choices in order (2026-12-02): <c>all</c>, each group's word, each test's id, with <c>/bench</c>'s completion notes. Pure.</summary>
    internal static IReadOnlyList<(string Word, string Note)> BenchRunChoices() =>
    [
        (BenchCatalog.AllWord, BenchText.AllNote),
        .. BenchCatalog.CategoryWords.Select(g => (g.Word, BenchText.GroupNote(g.Category))),
        .. BenchCatalog.All.Select(t => (t.Id, t.Name)),
    ];

    /// <summary>
    /// The Bench tab's <see cref="UsageText.BenchDeleteAllButton"/> (2026-11-28): drawn while runs are saved, Shift+Del or a click closes the pane for
    /// the delete-all question; refused while a run goes. The cursor's stop is kept to come back to.
    /// </summary>
    private InfoButton UsageBenchDeleteAllButton(ReplyRun reply) => new(
        TextCells.Spaced(UsageText.BenchDeleteAllButton),   // measured and drawn alike where a selector sequence is drawn one cell (2026-11-29)
        new InfoKey(null, ConsoleKey.Delete, ConsoleModifiers.Shift),
        () => _benchLayout is { } layout ? layout.Targets.Any(t => t.IsRuns) : BenchRuns().Count > 0,   // a session row is no run (2026-11-29), nor a test's (2026-12-02)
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

        var history = new BenchHistory(_settings.ProfileDirectory);
        var runs = history.Runs();
        string question;
        Func<BenchRun, bool> match;
        if (target is null)
        {
            if (runs.Count == 0)
            {
                status.Notice(BenchText.NoneSaved);
                return;
            }

            question = BenchText.DeleteAllQuestion(runs.Count);
            match = _ => true;
        }
        else if (target.At is not null)
        {
            if (runs.FirstOrDefault(target.Matches) is not { } run)
            {
                status.Notice(runs.Count == 0 ? BenchText.NoneSaved : BenchText.AlreadyGone);
                return;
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
                return;
            }

            question = BenchText.DeleteRowQuestion(count, target.Model, target.Level);
            match = target.Matches;
        }

        if (!await ConfirmAsync(question, cancellationToken).ConfigureAwait(false))
        {
            lines.Notice(KeptNotice);
            return;
        }

        if (_benchRunning)
        {
            // A run began while the question was up.
            new UsageStatusSink(lines, _info).Notice(BenchText.NotWhileRunning);
            return;
        }

        int? removed = history.Remove(match, out string? error);
        if (removed is not { } n)
        {
            new UsageStatusSink(lines, _info).Error(BenchText.DeleteFailed(error));
            return;
        }

        if (n > 0)
        {
            lines.Notice(BenchText.Deleted(n, all: target is null));
        }
        else
        {
            status.Notice(BenchText.AlreadyGone);   // the file changed during the question: the typed form's NoneMatch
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
        var runs = history.Runs();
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
    /// ignoring case); after a model, the levels its runs were saved at (<c>-</c> for none, an empty level too). Nothing past that. Since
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
            .GroupBy(r => string.IsNullOrEmpty(r.Reasoning) ? BenchText.NoLevelWord : r.Reasoning, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CompletionItem(head + g.Key, g.Key == BenchText.NoLevelWord ? BenchText.NoLevelNote : BenchText.SavedRunsNote(g.Count())))
            .ToList();
        return MentionCompleter.Matches(levels, argText);
    }
}
